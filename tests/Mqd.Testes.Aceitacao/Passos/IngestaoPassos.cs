using System.Net;
using System.Text.Json.Nodes;
using Reqnroll;

namespace Mqd.Testes.Aceitacao.Passos;

/// <summary>
/// Passos de ingestao.feature (spec 003), com o ingestor de verdade e o log em memória. A deduplicação por
/// <c>eventId</c> e o contador de repetidos são da spec 005.
/// </summary>
[Binding]
public sealed class IngestaoPassos : IDisposable
{
    private readonly FabricaDoIngestor _fabrica = new();
    private readonly List<JsonObject> _lote = [];
    private HttpStatusCode _status;
    private HttpResponseMessage? _resposta;
    private JsonNode? _corpo;

    public void Dispose()
    {
        _resposta?.Dispose();
        _fabrica.Dispose();
    }

    [Given("um evento {string} com envelope completo")]
    public void DadoUmEventoCompleto(string tipo)
    {
        Assert.Equal("resposta.capturada", tipo);
        _lote.Add(EventosDeTeste.Resposta());
    }

    [Given("o corpo tem {string} igual a {string}")]
    public void DadoOCorpoTem(string caminho, string valor)
    {
        var partes = caminho.Split('.');
        var registro = _lote[^1]["body"]!["data"]![0]!;
        partes.SkipLast(1).Aggregate(registro, (no, nome) => no[nome]!)[partes[^1]] = valor;
    }

    [Given("um evento {string} sem o campo {string}")]
    public void DadoUmEventoSemOCampo(string tipo, string campo)
    {
        DadoUmEventoCompleto(tipo);
        _lote[^1].Remove(campo);
        _lote.Add(EventosDeTeste.Resposta());
    }

    [Given("um evento {string} com um campo {string} no envelope")]
    public void DadoUmEventoComCampoNoEnvelope(string tipo, string campo)
    {
        DadoUmEventoCompleto(tipo);
        _lote[^1][campo] = "12345678901";
    }

    [Given("que o Kafka está indisponível")]
    public void DadoQueOKafkaEstaIndisponivel() => _fabrica.Log.ForaDoAr = true;

    [When("a biblioteca envia o lote ao ingestor")]
    [When("a biblioteca envia um lote")]
    public async Task QuandoEnvia()
    {
        if (_lote.Count == 0)
        {
            _lote.Add(EventosDeTeste.Resposta());
        }

        await Enviar(comToken: true);
    }

    [When("um lote chega sem credencial")]
    public async Task QuandoChegaSemCredencial()
    {
        _lote.Add(EventosDeTeste.Resposta());
        await Enviar(comToken: false);
    }

    [When("chega um evento com {string} {string} e {string} {int}")]
    public async Task QuandoChegaUmEventoCom(string campoDoMetodo, string metodo, string campoDoStatus, int status)
    {
        var evento = EventosDeTeste.Resposta();
        evento[campoDoMetodo] = metodo;
        evento[campoDoStatus] = status;
        _lote.Add(evento);
        await Enviar(comToken: true);
    }

    [Then("o evento deve ser aceito")]
    public void EntaoOEventoEAceito()
    {
        Assert.Null(_corpo!["rejected"]);
        Assert.Single(_fabrica.Log.Gravados);
    }

    [Then("a resposta do ingestor deve ser {int}")]
    [Then("a resposta deve ser {int}")]
    public void EntaoARespostaE(int status) => Assert.Equal(status, (int)_status);

    [Then("o evento deve ser recusado com o motivo {string}")]
    public void EntaoORecusadoComOMotivo(string motivo)
    {
        Assert.Equal(HttpStatusCode.Accepted, _status);
        var recusa = Assert.Single(_corpo!["rejected"]!.AsArray());
        Assert.Equal((0, motivo), (recusa!["index"]!.GetValue<int>(), recusa["reason"]!.GetValue<string>()));
    }

    [Then("os demais eventos do lote devem ser aceitos")]
    public void EntaoOsDemaisSaoAceitos() => Assert.Equal([1], _fabrica.Log.Gravados.Select(g => g.Evento.Posicao));

    [Then("nada deve ser gravado no log")]
    [Then("nenhum evento deve ser dado como aceito")]
    public void EntaoNadaNoLog() => Assert.Empty(_fabrica.Log.Gravados);

    [Then("a resposta deve ser {int} com {string}")]
    public void EntaoARespostaComCabecalho(int status, string cabecalho)
    {
        Assert.Equal(status, (int)_status);
        Assert.True(_resposta!.Headers.Contains(cabecalho));
    }

    private const string MotivoDaDeduplicacao = "Adiado: a deduplicação por eventId no Redis e o contador de repetidos são da spec 005 (spec 003, Assumptions).";

    [Given("que o evento {string} já foi validado")]
    public static void AdiadoComValor(string eventId) => Assert.Skip($"{MotivoDaDeduplicacao} ({eventId})");

    [When("o mesmo evento chega de novo")]
    [Then("ele não deve gerar novo resultado")]
    [Then("o contador de eventos repetidos deve aumentar em {int}")]
    public static void Adiado() => Assert.Skip(MotivoDaDeduplicacao);

    private async Task Enviar(bool comToken)
    {
        using var cliente = _fabrica.Cliente(comToken);
        _resposta = await cliente.PostAsync(new Uri("/ingestao/v1/resposta.capturada", UriKind.Relative), EventosDeTeste.Lote([.. _lote]));
        _status = _resposta.StatusCode;
        var texto = await _resposta.Content.ReadAsStringAsync();
        _corpo = texto.Length > 0 ? JsonNode.Parse(texto) : null;
    }
}
