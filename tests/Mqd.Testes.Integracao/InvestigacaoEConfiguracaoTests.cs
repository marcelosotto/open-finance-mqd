using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Mqd.Dominio.Configuracao;
using Mqd.Servico;
using Mqd.Servico.Configuracao;
using Mqd.Servico.Estado;

namespace Mqd.Testes.Integracao;

/// <summary>Spec 007 de ponta a ponta: configuração e régua ativa no MongoDB, corpo lido do Kafka e investigação no ClickHouse.</summary>
public sealed class InvestigacaoEConfiguracaoTests(Infraestrutura infra)
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 2, 14, 5, 0, TimeSpan.Zero);

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Configuracao_e_regua_ativa_no_mongo_com_versao_e_historico_por_secao()
    {
        var banco = $"mqd_config_{Guid.NewGuid():N}";
        var opcoes = new OpcoesDoMqd { Mongo = new OpcoesDoMongo { Banco = banco } };
        var cliente = new MongoClient(infra.Mongo.GetConnectionString());
        var (primeiro, segundo) = (new ConfiguracaoNoMongo(cliente, opcoes), new ConfiguracaoNoMongo(cliente, opcoes));

        var escritas = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => (i % 2 == 0 ? primeiro : segundo).Gravar(new SecaoGuardada(Secoes.Semaforo, $"{{\"i\":{i}}}", 1, Agora), Cancelamento)));
        Assert.Equal(1, escritas.Count(e => e));
        Assert.True(await segundo.Gravar(new SecaoGuardada(Secoes.Semaforo, "{}", 2, Agora), Cancelamento));
        Assert.False(await primeiro.Gravar(new SecaoGuardada(Secoes.Semaforo, "{}", 2, Agora), Cancelamento));
        var secao = (await primeiro.Secoes(Cancelamento))[Secoes.Semaforo];
        Assert.Equal((2L, "{}", Agora), (secao.Versao, secao.Valor, secao.Em));

        Assert.Null(await primeiro.ReguaAtiva(Cancelamento));
        Assert.True(await primeiro.Ativar(new AtivacaoDaRegua("e5f6a7b8", 1, Agora), Cancelamento));
        Assert.False(await segundo.Ativar(new AtivacaoDaRegua("a1b2c3d4", 1, Agora), Cancelamento));
        Assert.Equal("e5f6a7b8", (await segundo.ReguaAtiva(Cancelamento))!.ReguaId);
        Assert.DoesNotContain(ConfiguracaoNoMongo.IdDaReguaAtiva, (await segundo.Secoes(Cancelamento)).Keys);

        var estado = new RepositorioNoMongo(cliente, opcoes);
        await estado.Registrar(new EntradaDoHistorico(Agora, "configuracao", "semaforo", "alterada", "{}", "{}", "ana", "configuracao", "ajuste", "c-1", "semaforo", "bruno", "p-1"), Cancelamento);
        await estado.Registrar(new EntradaDoHistorico(Agora.AddMinutes(1), "regua", "e5f6a7b8", "ativada", null, "{}", "ana", "configuracao", "régua", "c-2"), Cancelamento);
        await estado.Registrar(new EntradaDoHistorico(Agora.AddMinutes(2), "alerta", "a-1", "aberto", null, "{}", "avaliador", "sistema", "aberto", "c-3"), Cancelamento);
        var historico = await estado.Historico(["configuracao", "regua"], null, 10, 0, Cancelamento);
        Assert.Equal(["e5f6a7b8", "semaforo"], historico.Select(h => h.EntidadeId));
        var porSecao = Assert.Single(await estado.Historico(["configuracao", "regua"], "semaforo", 10, 0, Cancelamento));
        Assert.Equal(("bruno", "p-1", "semaforo"), (porSecao.Aprovador, porSecao.PropostaId, porSecao.Secao));
        Assert.Null(historico[0].Aprovador);
    }

    [Fact]
    public async Task Do_erro_ao_corpo_lido_do_kafka_com_a_configuracao_pela_api()
    {
        await using var fabrica = new FabricaCompleta(infra, "mqd_investigacao");
        using var cliente = fabrica.Cliente();
        var invalida = EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido(), role: "SERVER");
        var valida = EventosDeTeste.Resposta(role: "SERVER");
        foreach (var evento in new[] { invalida, valida })
        {
            evento["source"] = "trafego";
            evento["environment"] = "local";
        }

        var nome = valida["body"]!["data"]![0]!["transactionName"]!.GetValue<string>();
        using var envio = await cliente.PostAsync(new Uri("/ingestao/v1/resposta.capturada", UriKind.Relative), EventosDeTeste.Lote(invalida, valida), Cancelamento);
        Assert.Equal(HttpStatusCode.Accepted, envio.StatusCode);
        await Esperar(cliente, $"/api/v1/validacoes/{valida["fapiInteractionId"]}", r => r.StatusCode == HttpStatusCode.OK);
        await Esperar(cliente, $"/api/v1/validacoes/{invalida["fapiInteractionId"]}", r => r.StatusCode == HttpStatusCode.OK);

        var doLog = await Esperar(cliente, $"/api/v1/respostas/{valida["fapiInteractionId"]}/corpo", r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal("log", doLog["origem"]!.GetValue<string>());
        Assert.NotEqual(nome, doLog["corpo"]!["data"]![0]!["transactionName"]!.GetValue<string>());
        var daAmostra = await Esperar(cliente, $"/api/v1/respostas/{invalida["fapiInteractionId"]}/corpo", r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(("amostra", "/data/0/transactionAmount/amount"), (daAmostra["origem"]!.GetValue<string>(), daAmostra["destaques"]![0]!.GetValue<string>()));

        var erros = await Esperar(cliente, "/api/v1/erros?role=SERVER", r => r.StatusCode == HttpStatusCode.OK);
        var chave = erros["itens"]!.AsArray().Single(e => e!["tipoOficial"]!.GetValue<string>() == "pattern")!["chave"]!.GetValue<string>();
        var erro = await Esperar(cliente, $"/api/v1/erros/{chave}", r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(invalida["fapiInteractionId"]!.GetValue<string>(), erro["primeiraEvidencia"]!.GetValue<string>());
        Assert.Equal([EventosDeTeste.Receptora], erro["instituicoesAfetadas"]!.AsArray().Select(a => a!.GetValue<string>()));
        Assert.Equal(invalida["fapiInteractionId"]!.GetValue<string>(), erro["interacoesPorHora"]![0]!["fapiInteractionIds"]![0]!.GetValue<string>());

        var de = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(-1).ToString("O"));
        var ate = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(1).ToString("O"));
        var evidencia = await Esperar(cliente, $"/api/v1/evidencias?family=accounts&de={de}&ate={ate}", r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(evidencia["erros"]!.AsArray(), e => e!["tipoOficial"]!.GetValue<string>() == "pattern");

        using var lida = await cliente.GetAsync(new Uri("/api/v1/configuracao/semaforo", UriKind.Relative), Cancelamento);
        using var pedido = new HttpRequestMessage(HttpMethod.Put, new Uri("/api/v1/configuracao/semaforo", UriKind.Relative))
        {
            Content = new StringContent("""{"verde":0.98,"amarelo":0.95,"coberturaMinima":0.8,"validadasMinimas":30}""", Encoding.UTF8, "application/json"),
        };
        pedido.Headers.TryAddWithoutValidation("If-Match", lida.Headers.ETag!.Tag);
        pedido.Headers.Add("X-Motivo", "ajuste");
        using var troca = await cliente.SendAsync(pedido, Cancelamento);
        Assert.Equal(HttpStatusCode.OK, troca.StatusCode);
        Assert.Equal(0.98, fabrica.Services.GetRequiredService<ConfiguracaoVigente>().Atual.Semaforo.Verde);
        var historico = await Esperar(cliente, "/api/v1/configuracao/historico", r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal("paula", Assert.Single(historico["itens"]!.AsArray())!["usuario"]!.GetValue<string>());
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
