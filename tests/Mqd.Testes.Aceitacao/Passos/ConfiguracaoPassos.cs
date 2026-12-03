using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Mqd.Dominio.Validacao;
using Mqd.Regua.Geracao;
using Mqd.Servico.Configuracao;
using Reqnroll;

namespace Mqd.Testes.Aceitacao.Passos;

/// <summary>
/// Passos da configuração (spec 007): a configuração de reprocessamento.feature, a máscara de mascaramento.feature e a
/// ativação de regua.feature, pela API do MQD em memória, com o worker de verdade.
/// </summary>
[Binding]
public sealed class ConfiguracaoPassos : IDisposable
{
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly DateTimeOffset Agora = new(2026, 12, 10, 14, 5, 0, TimeSpan.Zero);

    private readonly ApiEmMemoria _api = new(
        Agora,
        Reguas.Com(FormatoDaRegua.Embutida(), "a1b2c3d4"),
        Reguas.Com(FormatoDaRegua.Embutida(), "e5f6a7b8"));

    private HttpStatusCode _ultima;
    private JsonNode? _resposta;
    private string _ontem = "";

    public void Dispose() => _api.Dispose();

    private async Task Trocar(string secao, Action<JsonObject> mudar)
    {
        var (_, atual, lida) = await _api.Pedir(HttpMethod.Get, $"/api/v1/configuracao/{secao}");
        var nova = atual!.AsObject();
        mudar(nova);
        (_ultima, _resposta, _) = await _api.Pedir(
            HttpMethod.Put, $"/api/v1/configuracao/{secao}", nova, new Dictionary<string, string> { ["If-Match"] = lida.Headers.ETag!.Tag, ["X-Motivo"] = "ajuste" });
    }

    private async Task Ativar(string reguaId)
    {
        var (_, lista, _) = await _api.Pedir(HttpMethod.Get, "/api/v1/reguas");
        var versao = lista!["itens"]![0]!["versao"]!.GetValue<string>();
        (_ultima, _resposta, _) = await _api.Pedir(HttpMethod.Post, $"/api/v1/reguas/{reguaId}/ativacao", null, new Dictionary<string, string> { ["If-Match"] = versao, ["X-Motivo"] = "régua nova" });
        Assert.Equal(HttpStatusCode.OK, _ultima);
    }

    private static double Percentual(string texto) => double.Parse(texto.TrimEnd('%'), Pt) / 100;

    [When(@"^Tiago muda o limite do verde de (\d+)% para (\d+)%$")]
    public async Task QuandoMudaOVerde(string antes, string depois)
    {
        Assert.Equal(Percentual(antes), _api.Vigente.Atual.Semaforo.Verde);
        await Trocar("semaforo", s => s["verde"] = Percentual(depois));
        Assert.Equal(HttpStatusCode.OK, _ultima);
    }

    [Then("o novo valor deve valer em até 1 minuto")]
    public async Task EntaoValeEmAteUmMinuto()
    {
        // Outro processo (o avaliador, o worker) sobre o mesmo banco relê no intervalo, sem reiniciar (RN80).
        Assert.True(_api.Avaliacao.Opcoes.Configuracao.Intervalo <= TimeSpan.FromMinutes(1));
        var outro = new ConfiguracaoVigente(_api.Avaliacao.Opcoes, _api.Catalogo, _api.Configuracao);
        Assert.Equal(0.99, outro.Atual.Semaforo.Verde);
        using var releitura = new ReleituraDaConfiguracao(outro, _api.Avaliacao.Opcoes, _api.Tempo, NullLogger<ReleituraDaConfiguracao>.Instance);
        await releitura.StartAsync(CancellationToken.None);
        for (var i = 0; i < 100 && outro.Atual.Semaforo.Verde != 0.98; i++)
        {
            _api.Tempo.Advance(TimeSpan.FromSeconds(30));
            await Task.Delay(20);
        }

        await releitura.StopAsync(CancellationToken.None);
        Assert.Equal(0.98, outro.Atual.Semaforo.Verde);
        Assert.Equal(0.98, _api.Vigente.Atual.Limiares().Verde);
    }

    [Then("o histórico deve ter o autor, o antes e o depois")]
    public async Task EntaoHistoricoComAutor()
    {
        var (_, historico, _) = await _api.Pedir(HttpMethod.Get, "/api/v1/configuracao/historico?secao=semaforo");
        var item = Assert.Single(historico!["itens"]!.AsArray())!;
        Assert.Equal(("tiago", 0.99, 0.98), (item["usuario"]!.GetValue<string>(), item["antes"]!["verde"]!.GetValue<double>(), item["depois"]!["verde"]!.GetValue<double>()));
    }

    [When(@"^Tiago tenta pôr o amarelo em (\d+)%$")]
    public Task QuandoAmareloAbaixo(string valor) => Trocar("semaforo", s => s["amarelo"] = Percentual(valor));

    [When("Tiago tenta tirar {string} da lista de máscara")]
    public Task QuandoTiraDaMascara(string atributo) =>
        Trocar("mascara", m => m["atributos"] = new JsonArray([.. ConfiguracaoDaMascara.Padrao.Atributos.Where(a => a != atributo).Select(a => (JsonNode)a)]));

    [Then("a mudança deve ser recusada")]
    public void EntaoAMudancaERecusada()
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, _ultima);
        Assert.NotEmpty(_resposta!["errors"]!.AsArray());
        Assert.Equal((0.95, true), (_api.Vigente.Atual.Semaforo.Amarelo, _api.Vigente.Atual.Mascara.Contains(ConfiguracaoDaMascara.CompanyCnpj)));
    }

    [Given("resultados de ontem com a régua {string}")]
    public async Task DadoResultadosDeOntem(string reguaId)
    {
        await Ativar(reguaId);
        var evento = EventosDeTeste.Resposta();
        _ontem = evento["fapiInteractionId"]!.GetValue<string>();
        await _api.Gravar(Agora.AddDays(-1), evento);
    }

    [When("Tiago ativa a régua {string}")]
    public Task QuandoAtiva(string reguaId) => Ativar(reguaId);

    [Then("os resultados de ontem devem continuar com {string}")]
    public async Task EntaoOntemContinua(string reguaId)
    {
        var (_, validacao, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/validacoes/{_ontem}");
        Assert.Equal(reguaId, validacao!["regua"]!["reguaId"]!.GetValue<string>());
        Assert.Single(_api.Gravador.Linhas("validacoes"));
    }

    [Then("os novos resultados devem gravar {string}")]
    public async Task EntaoNovosGravam(string reguaId)
    {
        var evento = EventosDeTeste.Resposta();
        await _api.Gravar(Agora, evento);
        var (_, validacao, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/validacoes/{evento["fapiInteractionId"]}");
        Assert.Equal(reguaId, validacao!["regua"]!["reguaId"]!.GetValue<string>());
    }
}

/// <summary>Réguas de teste: a embutida com outro id, como sairia de outro commit.</summary>
internal static class Reguas
{
    public static Mqd.Dominio.Regua.Regua Com(Mqd.Dominio.Regua.Regua regua, string id) =>
        new(id, regua.Repositorio, regua.CommitDasSpecs, regua.VersaoClienteOficial, regua.Avisos, regua.Schemas);

    /// <summary>A embutida com o <c>amount</c> aceitando uma casa decimal, como uma régua de outro commit mais permissiva.</summary>
    public static Mqd.Dominio.Regua.Regua Relaxada(string id) =>
        Com(FormatoDaRegua.Ler(FormatoDaRegua.Escrever(FormatoDaRegua.Embutida()).Replace(@"\\.\\d{2,4}$", @"\\.\\d{1,4}$", StringComparison.Ordinal)), id);
}
