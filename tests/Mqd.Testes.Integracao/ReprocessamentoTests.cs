using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Mqd.Dominio.Reprocessamento;
using Mqd.Regua.Geracao;
using Mqd.Servico;
using Mqd.Servico.Armazenamento;
using Mqd.Servico.Reprocessamento;

namespace Mqd.Testes.Integracao;

/// <summary>Spec 008 de ponta a ponta: o período relido do Kafka, os resultados trocados no ClickHouse e o pedido no MongoDB.</summary>
public sealed class ReprocessamentoTests(Infraestrutura infra)
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 2, 14, 5, 0, TimeSpan.Zero);

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Pedidos_no_mongo_com_tomada_atomica_e_indices()
    {
        var opcoes = new OpcoesDoMqd { Mongo = new OpcoesDoMongo { Banco = $"mqd_reproc_{Guid.NewGuid():N}" } };
        var cliente = new MongoClient(infra.Mongo.GetConnectionString());
        var (primeiro, segundo) = (new ReprocessamentosNoMongo(cliente, opcoes), new ReprocessamentosNoMongo(cliente, opcoes));
        await primeiro.Criar(new PedidoGuardado("b", Agora.AddDays(-1), Agora, "r", EstadoDoReprocessamento.Pendente, Agora.AddMinutes(1), "tiago"), Cancelamento);
        await primeiro.Criar(new PedidoGuardado("a", Agora.AddDays(-1), Agora, "r", EstadoDoReprocessamento.Pendente, Agora, "tiago"), Cancelamento);

        var tomados = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => (i % 2 == 0 ? primeiro : segundo).Tomar(Agora, Cancelamento)));
        Assert.Equal(["a", "b"], tomados.OfType<PedidoGuardado>().Select(p => p.Id).Order(StringComparer.Ordinal));
        var tomado = tomados.OfType<PedidoGuardado>().Single(p => p.Id == "a");
        Assert.Equal((EstadoDoReprocessamento.EmAndamento, Agora), (tomado.Estado, tomado.IniciadoEm!.Value));

        var concluido = tomado with
        {
            Estado = EstadoDoReprocessamento.Concluido,
            ConcluidoEm = Agora.AddMinutes(2),
            Lidas = 10,
            Gravadas = 7,
            Antes = new Dictionary<string, double?> { ["/x"] = 0.5, ["/y"] = null },
            Depois = new Dictionary<string, double?> { ["/x"] = 1.0 },
        };
        await segundo.Atualizar(concluido, Cancelamento);
        var lido = (await primeiro.Obter("a", Cancelamento))!;
        Assert.Equal((10L, 7L, 0.5, (double?)null, 1.0), (lido.Lidas, lido.Gravadas, lido.Antes!["/x"]!.Value, lido.Antes["/y"], lido.Depois!["/x"]!.Value));
        Assert.Null(await primeiro.Obter("nenhum", Cancelamento));
        Assert.Null((await primeiro.Obter("b", Cancelamento))!.Antes);
    }

    [Fact]
    public async Task Reprocessa_o_periodo_do_kafka_e_guarda_os_antigos_sem_contar_em_dobro()
    {
        const string banco = "mqd_reprocessamento";
        await using var fabrica = new FabricaCompleta(infra, banco);
        using var cliente = fabrica.Cliente();
        var inicio = DateTimeOffset.UtcNow.AddMinutes(-5);
        var invalida = EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido());
        var valida = EventosDeTeste.Resposta();
        using var envio = await cliente.PostAsync(new Uri("/ingestao/v1/resposta.capturada", UriKind.Relative), EventosDeTeste.Lote(invalida, valida), Cancelamento);
        Assert.Equal(HttpStatusCode.Accepted, envio.StatusCode);
        await Esperar(cliente, $"/api/v1/validacoes/{invalida["fapiInteractionId"]}", r => r.StatusCode == HttpStatusCode.OK);
        await Esperar(cliente, $"/api/v1/validacoes/{valida["fapiInteractionId"]}", r => r.StatusCode == HttpStatusCode.OK);

        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/v1/reprocessamentos", UriKind.Relative))
        {
            Content = new StringContent(
                new JsonObject { ["de"] = inicio.ToString("O"), ["ate"] = DateTimeOffset.UtcNow.ToString("O"), ["reguaId"] = FormatoDaRegua.Embutida().ReguaId }.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        pedido.Headers.Add("X-Motivo", "conferir a régua");
        using var aceito = await cliente.SendAsync(pedido, Cancelamento);
        Assert.Equal(HttpStatusCode.Accepted, aceito.StatusCode);
        var id = JsonNode.Parse(await aceito.Content.ReadAsStringAsync(Cancelamento))!["id"]!.GetValue<string>();
        var concluido = await Esperar(cliente, $"/api/v1/reprocessamentos/{id}", r => r.StatusCode == HttpStatusCode.OK);
        for (var i = 0; i < 120 && concluido["estado"]!.GetValue<string>() is "pendente" or "em_andamento"; i++)
        {
            await Task.Delay(500, Cancelamento);
            concluido = await Esperar(cliente, $"/api/v1/reprocessamentos/{id}", r => r.StatusCode == HttpStatusCode.OK);
        }

        Assert.Equal("concluido", concluido["estado"]!.GetValue<string>());
        Assert.Equal(2, concluido["gravadas"]!.GetValue<int>());
        Assert.Equal(0.5, concluido["icDepois"]![EventosDeTeste.Transacoes]!.GetValue<double>());

        var clickHouse = fabrica.Services.GetRequiredService<ClienteClickHouse>();
        var contagem = await clickHouse.Consultar(
            $"SELECT countIf(tabela = 'validacoes') AS validacoes, countIf(tabela = 'erros_validacao') AS erros FROM {banco}.resultados_substituidos WHERE reprocessamento_id = {{id:String}}",
            new Dictionary<string, string> { ["id"] = id },
            Cancelamento);
        Assert.Equal(2L, ClienteClickHouse.Inteiro(contagem[0]["validacoes"]));
        var atuais = await clickHouse.Consultar(
            $"SELECT count() AS total, countIf(reprocessamento_id = {{id:String}}) AS novos FROM {banco}.erros_validacao FINAL",
            new Dictionary<string, string> { ["id"] = id },
            Cancelamento);
        var total = ClienteClickHouse.Inteiro(atuais[0]["total"]);
        Assert.True(total > 0);
        Assert.Equal((total, total), (ClienteClickHouse.Inteiro(atuais[0]["novos"]), ClienteClickHouse.Inteiro(contagem[0]["erros"])));
        var dia = Uri.EscapeDataString(inicio.AddHours(-1).ToString("O"));
        var conformidade = await Esperar(cliente, $"/api/v1/indicadores/conformidade?granularidade=dia&de={dia}", r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(2, conformidade["itens"]!.AsArray().Sum(i => i!["validadas"]!.GetValue<int>()));
    }

    private static async Task<JsonNode> Esperar(HttpClient cliente, string caminho, Func<HttpResponseMessage, bool> pronto)
    {
        var limite = DateTime.UtcNow.AddSeconds(90);
        while (true)
        {
            using var resposta = await cliente.GetAsync(new Uri(caminho, UriKind.Relative), Cancelamento);
            if (pronto(resposta))
            {
                return JsonNode.Parse(await resposta.Content.ReadAsStringAsync(Cancelamento))!;
            }

            Assert.True(DateTime.UtcNow < limite, $"{caminho} não ficou pronto: {(int)resposta.StatusCode}");
            await Task.Delay(500, Cancelamento);
        }
    }
}
