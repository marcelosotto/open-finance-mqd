using System.Net;
using System.Text.Json.Nodes;
using Mqd.Dominio.Ciclo;
using Mqd.Dominio.Reprocessamento;
using Mqd.Regua.Geracao;
using Mqd.Servico.Configuracao;
using Reqnroll;

namespace Mqd.Testes.Aceitacao.Passos;

/// <summary>
/// Passos do reprocessamento (spec 008): reprocessamento.feature e o "Reprocessar não gera alerta" de alertas.feature,
/// pela API em memória, com o worker e o executor de verdade sobre o log em memória.
/// </summary>
[Binding]
public sealed class ReprocessamentoPassos : IDisposable
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset DezDeNovembro = new(2026, 11, 10, 0, 0, 0, TimeSpan.Zero);

    private readonly ApiEmMemoria _api = new(Agora, Reguas.Com(FormatoDaRegua.Embutida(), "a1b2c3d4"), Reguas.Relaxada("e5f6a7b8"));
    private readonly List<string> _ids = [];
    private HttpStatusCode _status;
    private JsonNode? _resposta;
    private string _antiga = "";

    public void Dispose() => _api.Dispose();

    private async Task Ativar(string reguaId)
    {
        var versao = _api.Vigente.Ativacao?.Versao ?? 0;
        Assert.True(await _api.Configuracao.Ativar(new AtivacaoDaRegua(reguaId, versao + 1, Agora), CancellationToken.None));
        await _api.Vigente.Atualizar(CancellationToken.None);
    }

    private async Task Pedir(DateTimeOffset de, DateTimeOffset ate, string reguaId) =>
        (_status, _resposta, _) = await _api.Pedir(
            HttpMethod.Post, "/api/v1/reprocessamentos", new JsonObject { ["de"] = de.ToString("O"), ["ate"] = ate.ToString("O"), ["reguaId"] = reguaId }, new Dictionary<string, string> { ["X-Motivo"] = "régua nova" });

    private async Task<JsonNode> DezDeNovembroPorDia()
    {
        var (_, serie, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/indicadores/conformidade?granularidade=dia&de={Uri.EscapeDataString(DezDeNovembro.ToString("O"))}&ate={Uri.EscapeDataString(DezDeNovembro.AddDays(1).ToString("O"))}");
        return Assert.Single(serie!["itens"]!.AsArray())!;
    }

    [Given(@"^resultados de 10/11 com a régua ""(.*)""$")]
    public async Task DadoResultadosDe10De11(string reguaId)
    {
        _antiga = reguaId;
        await Ativar(reguaId);
        var invalida = EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido());
        _ids.Add(invalida["fapiInteractionId"]!.GetValue<string>());
        var valida = EventosDeTeste.Resposta();
        _ids.Add(valida["fapiInteractionId"]!.GetValue<string>());
        await _api.Gravar(DezDeNovembro.AddHours(10), invalida, valida);
        await _api.Gravar(DezDeNovembro.AddDays(1).AddHours(10), EventosDeTeste.Resposta());
        Assert.Equal(0.5, (await DezDeNovembroPorDia())["ic"]!.GetValue<double>());
    }

    [When(@"^Tiago reprocessa 10/11 com a régua ""(.*)""$")]
    public async Task QuandoReprocessa(string reguaId)
    {
        await Pedir(DezDeNovembro, DezDeNovembro.AddDays(1), reguaId);
        Assert.Equal(HttpStatusCode.Accepted, _status);
        var pedido = await _api.Executor.ExecutarUm(CancellationToken.None);
        Assert.Equal(EstadoDoReprocessamento.Concluido, pedido!.Estado);
        Assert.Null(await _api.Executor.ExecutarUm(CancellationToken.None));
    }

    [Then(@"^os resultados novos devem gravar ""(.*)""$")]
    public async Task EntaoOsNovosGravam(string reguaId)
    {
        foreach (var id in _ids)
        {
            var (_, validacao, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/validacoes/{id}");
            Assert.Equal(reguaId, validacao!["regua"]!["reguaId"]!.GetValue<string>());
        }
    }

    [Then("os antigos devem ficar marcados como substituídos")]
    public void EntaoOsAntigosFicamSubstituidos()
    {
        var substituidas = _api.Gravador.Linhas("resultados_substituidos").Where(l => l["tabela"]!.GetValue<string>() == "validacoes").ToList();
        Assert.Equal(_ids.Order(StringComparer.Ordinal), substituidas.Select(l => l["trace_id"]!.GetValue<string>()).Order(StringComparer.Ordinal));
        Assert.All(substituidas, l => Assert.Equal((_antiga, _resposta!["id"]!.GetValue<string>()), (l["regua_antiga"]!.GetValue<string>(), l["reprocessamento_id"]!.GetValue<string>())));
        Assert.Contains(_api.Gravador.Linhas("resultados_substituidos"), l => l["tabela"]!.GetValue<string>() == "erros_validacao");
    }

    [Then(@"^o IC de 10/11 deve usar ""(.*)""$")]
    public async Task EntaoOIcUsa(string reguaId)
    {
        Assert.Equal("e5f6a7b8", reguaId);
        var dia = await DezDeNovembroPorDia();
        Assert.Equal((2, 1.0), (dia["validadas"]!.GetValue<int>(), dia["ic"]!.GetValue<double>()));
        var (_, pedido, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/reprocessamentos/{_resposta!["id"]}");
        Assert.Equal(("concluido", 2), (pedido!["estado"]!.GetValue<string>(), pedido["gravadas"]!.GetValue<int>()));
        Assert.Equal((0.5, 1.0), (pedido["icAntes"]![EventosDeTeste.Transacoes]!.GetValue<double>(), pedido["icDepois"]![EventosDeTeste.Transacoes]!.GetValue<double>()));
    }

    [Given("a retenção do log de {int} dias")]
    public void DadoARetencao(int dias) => Assert.Equal(dias, _api.Vigente.Atual.Retencao.CorpoNoLogDias);

    [When("Tiago pede para reprocessar um dia de {int} dias atrás")]
    public Task QuandoPedeDiaAntigo(int dias) => Pedir(Agora.AddDays(-dias), Agora.AddDays(-dias + 1), "e5f6a7b8");

    [Then("o pedido deve ser recusado")]
    public void EntaoRecusado()
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, _status);
        Assert.Equal("de", Assert.Single(_resposta!["errors"]!.AsArray())!["campo"]!.GetValue<string>());
        Assert.Null(_api.Reprocessamentos.Tomar(Agora, CancellationToken.None).Result);
    }

    [When("um período é reprocessado e mostra erros novos")]
    public async Task QuandoReprocessadoComErrosNovos()
    {
        // Com a régua relaxada, o amount de uma casa passa; a régua embutida, no reprocessamento, acusa o erro.
        await Ativar("e5f6a7b8");
        var evento = EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido(), role: "SERVER");
        await _api.Gravar(Agora.AddMinutes(-2), evento);
        await _api.Avaliador.AvaliarRitmoCurto(CancellationToken.None);
        Assert.Empty(_api.Gravador.Linhas("erros_validacao"));

        await Pedir(Agora.AddMinutes(-10), Agora.AddMinutes(-1), FormatoDaRegua.Embutida().ReguaId);
        Assert.Equal(EstadoDoReprocessamento.Concluido, (await _api.Executor.ExecutarUm(CancellationToken.None))!.Estado);
        Assert.NotEmpty(_api.Gravador.Linhas("erros_validacao"));
    }

    [Then("nenhum alerta deve abrir")]
    public async Task EntaoNenhumAlerta()
    {
        await _api.Avaliador.AvaliarRitmoCurto(CancellationToken.None);
        await _api.Avaliador.AvaliarRitmoLongo(CancellationToken.None);
        Assert.Empty(await _api.Avaliacao.Alertas());
        Assert.All((await _api.Estado.Erros(CancellationToken.None)).Values, e => Assert.Equal(EstadoDoErro.Ativo, e.Estado));
        Assert.Empty(_api.Avaliacao.Notificador.Enviados);
    }
}
