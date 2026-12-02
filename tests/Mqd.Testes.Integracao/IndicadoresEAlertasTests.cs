using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Mqd.Dominio.Alertas;
using Mqd.Dominio.Ciclo;
using Mqd.Dominio.Validacao;
using Mqd.Servico;
using Mqd.Servico.Avaliacao;
using Mqd.Servico.Estado;

namespace Mqd.Testes.Integracao;

/// <summary>Spec 006 de ponta a ponta: o defeito vira A2, reconhecido pela API, com o MongoDB e o ClickHouse de verdade.</summary>
public sealed class IndicadoresEAlertasTests(Infraestrutura infra)
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 2, 14, 5, 0, TimeSpan.Zero);

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    private RepositorioNoMongo Repositorio(string banco) =>
        new(new MongoClient(infra.Mongo.GetConnectionString()), new OpcoesDoMqd { Mongo = new OpcoesDoMongo { Banco = banco } });

    [Fact]
    public async Task Um_aberto_por_chave_no_mongo_entre_instancias_com_versao_e_historico()
    {
        var banco = $"mqd_estado_{Guid.NewGuid():N}";
        var (primeiro, segundo) = (Repositorio(banco), Repositorio(banco));
        var disparo = new Disparo(Gatilho.A1, Role.Server, "", "/bills", Nivel.Amarelo, false, new JsonObject { ["ic"] = 0.93, ["lista"] = new JsonArray("a", "b") });
        var alertas = Enumerable.Range(0, 6).Select(i => CicloDoAlerta.Aplicar(null, disparo, Agora, () => $"al-{i}").Alerta!).ToList();

        var gravados = await Task.WhenAll(alertas.Select((a, i) => (i % 2 == 0 ? primeiro : segundo).Salvar(a, Cancelamento)));
        Assert.Equal(1, gravados.Count(g => g));
        var aberto = Assert.Single(await segundo.AlertasEmAberto(Cancelamento));
        Assert.Equal((0.93, "b"), (aberto.Evidencia["ic"]!.GetValue<double>(), aberto.Evidencia["lista"]![1]!.GetValue<string>()));
        Assert.Equal((aberto.Id, aberto.Versao, aberto.Destinos.Count), await primeiro.Alerta(aberto.Id, Cancelamento) is { } lido ? (lido.Id, lido.Versao, lido.Destinos.Count) : default);
        Assert.Null(await primeiro.Alerta("nenhum", Cancelamento));

        var (reconhecido, _) = CicloDoAlerta.Reconhecer(aberto, aberto.Versao, Agora);
        Assert.True(await primeiro.Salvar(reconhecido, Cancelamento));
        Assert.False(await segundo.Salvar(reconhecido, Cancelamento));
        var (normal, _) = CicloDoAlerta.Aplicar(reconhecido, null, Agora, () => "x");
        var (encerrado, _) = CicloDoAlerta.Aplicar(normal, null, Agora, () => "x");
        Assert.True(await primeiro.Salvar(normal!, Cancelamento));
        Assert.True(await primeiro.Salvar(encerrado!, Cancelamento));
        Assert.Empty(await primeiro.AlertasEmAberto(Cancelamento));

        // Encerrado, a chave fica livre para um alerta novo.
        Assert.True(await segundo.Salvar(CicloDoAlerta.Aplicar(null, disparo, Agora.AddHours(1), () => "al-novo").Alerta!, Cancelamento));
        Assert.Single(await primeiro.Alertas(EstadoDoAlerta.Encerrado, Nivel.Amarelo, 10, 0, Cancelamento));
        Assert.Equal(["al-novo", aberto.Id], (await primeiro.Alertas(null, null, 10, 0, Cancelamento)).Select(a => a.Id));
        Assert.Empty(await primeiro.Alertas(null, Nivel.Vermelho, 10, 0, Cancelamento));

        await primeiro.Registrar(new EntradaDoHistorico(Agora, "alerta", aberto.Id, "reconhecido", null, "{}", "renato", "engenharia", "corrigindo", "c-1"), Cancelamento);
        var entrada = Assert.Single(await segundo.Historico(aberto.Id, Cancelamento));
        Assert.Equal(("renato", null, "{}"), (entrada.Usuario, entrada.Antes, entrada.Depois));

        var erro = new SituacaoDoErro("k", EstadoDoErro.Resolvido, Agora.AddDays(-2), Agora.AddDays(-1), "p1", Agora);
        await primeiro.SalvarErros([erro, erro with { Chave = "k2", ResolvidoEm = null, Estado = EstadoDoErro.Ativo }], Cancelamento);
        await primeiro.SalvarErros([], Cancelamento);
        var erros = await segundo.Erros(Cancelamento);
        Assert.Equal((erro, EstadoDoErro.Ativo), (erros["k"], erros["k2"].Estado));
    }

    [Fact]
    public async Task Defeito_de_schema_no_server_vira_a2_reconhecido_pela_api_e_indicadores_no_clickhouse()
    {
        await using var fabrica = new FabricaCompleta(infra, "mqd_alertas");
        using var cliente = fabrica.Cliente();
        var invalida = EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido(), role: "SERVER");
        invalida["source"] = "trafego";
        var cliente2 = EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido());
        var id = invalida["fapiInteractionId"]!.GetValue<string>();
        using var envio = await cliente.PostAsync(new Uri("/ingestao/v1/resposta.capturada", UriKind.Relative), EventosDeTeste.Lote(invalida, cliente2), Cancelamento);
        Assert.Equal(HttpStatusCode.Accepted, envio.StatusCode);
        await Esperar(cliente, $"/api/v1/validacoes/{id}?role=SERVER", r => r.StatusCode == HttpStatusCode.OK);

        var avaliador = fabrica.Services.GetRequiredService<Avaliador>();
        await avaliador.AvaliarRitmoCurto(Cancelamento);
        await avaliador.AvaliarRitmoLongo(Cancelamento);

        var lista = await Esperar(cliente, "/api/v1/alertas?estado=aberto", r => r.StatusCode == HttpStatusCode.OK);
        var a2 = lista["itens"]!.AsArray().Single(a => a!["gatilho"]!.GetValue<string>() == "A2")!;
        Assert.Equal(("amarelo", EventosDeTeste.Transacoes), (a2["nivel"]!.GetValue<string>(), a2["endpoint"]!.GetValue<string>()));
        Assert.Equal(id, a2["evidencia"]!["erros"]![0]!["fapiInteractionIds"]![0]!.GetValue<string>());

        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/v1/alertas/{a2["alertaId"]!.GetValue<string>()}/reconhecimento", UriKind.Relative));
        pedido.Headers.TryAddWithoutValidation("If-Match", a2["versao"]!.GetValue<string>());
        pedido.Headers.Add("X-Motivo", "corrigindo o deploy");
        using var reconhecimento = await cliente.SendAsync(pedido, Cancelamento);
        Assert.Equal(HttpStatusCode.OK, reconhecimento.StatusCode);

        var erros = await Esperar(cliente, "/api/v1/erros?role=SERVER&estado=novo", r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(erros["itens"]!.AsArray());
        var ontem = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(-1).ToString("O"));
        var conformidade = await Esperar(cliente, $"/api/v1/indicadores/conformidade?role=SERVER&endpoint={Uri.EscapeDataString(EventosDeTeste.Transacoes)}&de={ontem}", r => r.StatusCode == HttpStatusCode.OK);
        var hora = Assert.Single(conformidade["itens"]!.AsArray());
        Assert.Equal((1, 1, 0.0), (hora!["validadas"]!.GetValue<int>(), hora["invalidasSchema"]!.GetValue<int>(), hora["ic"]!.GetValue<double>()));
        var porDia = await Esperar(cliente, $"/api/v1/indicadores/conformidade?granularidade=dia&de={ontem}", r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(porDia["itens"]!.AsArray());
        var mes = DateTimeOffset.UtcNow.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        var previa = await Esperar(cliente, $"/api/v1/indicadores/previa-iqd?mes={mes}", r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(("accounts", 0.25), (previa["familias"]![0]!["family"]!.GetValue<string>(), previa["iqd"]!.GetValue<double>()));
        var instituicoes = await Esperar(cliente, $"/api/v1/instituicoes?role=CLIENT&mes={mes}", r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(EventosDeTeste.BancoBeta, Assert.Single(instituicoes["itens"]!.AsArray())!["contraparte"]!.GetValue<string>());
        var saude = await Esperar(cliente, "/api/v1/indicadores/saude", r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(1.0, saude["cobertura"]!.GetValue<double>());
        Assert.NotNull(saude["atrasoDeIngestaoSegundos"]);
        Assert.Equal(0, saude["lagDoLog"]!.GetValue<int>());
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
