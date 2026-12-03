using System.Net;
using System.Text.Json.Nodes;
using Reqnroll;

namespace Mqd.Testes.Aceitacao.Passos;

/// <summary>
/// Passos de ingestao.feature (specs 003 e 005), com o ingestor de verdade e o log em memória. A deduplicação por
/// <c>eventId</c> usa a gravação do lote do worker, com o estado em memória no lugar do Redis.
/// </summary>
[Binding]
public sealed class IngestaoPassos(ContextoDoCenario contexto) : IDisposable
{
    private readonly FabricaDoIngestor _fabrica = new();
    private readonly List<JsonObject> _lote = [];
    private HttpStatusCode _status;
    private HttpResponseMessage? _resposta;
    private JsonNode? _corpo;

    public void Dispose()
    {
        _metricas.Dispose();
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

    [Given("um evento com {string} de uma versão MINOR mais nova e um campo opcional desconhecido")]
    public void DadoUmEventoDeMinorMaisNova(string campo)
    {
        Assert.Equal("schemaVersion", campo);
        DadoUmEventoCompleto("resposta.capturada");
        _lote[^1]["schemaVersion"] = "0.9.0";
        _lote[^1]["campoDoFuturo"] = new JsonObject { ["qualquer"] = 1 };
    }

    [When("ele chega ao ingestor")]
    public Task QuandoChegaAoIngestor() => Enviar(comToken: true);

    [Then("o campo deve ser ignorado")]
    public async Task EntaoOCampoEIgnorado()
    {
        var (topico, evento) = Assert.Single(_fabrica.Log.Gravados);
        var resumo = await Worker().Gravar([new Mqd.Servico.Ingestao.MensagemDoLog(topico, 0, 1, evento.Valor)], CancellationToken.None);
        Assert.Equal((1, 0), (resumo.Respostas, resumo.Malformados));
        Assert.DoesNotContain(_gravador.Linhas("validacoes")[0], c => c.Key.Contains("futuro", StringComparison.OrdinalIgnoreCase));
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

    private readonly Mqd.Servico.Estado.EstadoEmMemoria _estado = new();
    private readonly GravadorEmMemoria _gravador = new();
    private readonly Mqd.Servico.Ingestao.MetricasDoWorker _metricas = new();
    private JsonObject? _repetido;
    private long _repetidosAntes;

    [Given("que o evento {string} já foi validado")]
    public async Task DadoQueOEventoJaFoiValidado(string eventId)
    {
        _repetido = EventosDeTeste.Resposta();
        _repetido["eventId"] = eventId;
        await Worker().Gravar([InstanciaDoWorker.Mensagem(_repetido)], CancellationToken.None);
        Assert.Single(_gravador.Linhas("validacoes"));
        _repetidosAntes = _metricas.Repetidos;
    }

    [When("o mesmo evento chega de novo")]
    public async Task QuandoOMesmoEventoChegaDeNovo() =>
        await Worker().Gravar([InstanciaDoWorker.Mensagem(_repetido!)], CancellationToken.None);

    [Then("ele não deve gerar novo resultado")]
    public void EntaoNaoGeraNovoResultado() => Assert.Single(_gravador.Linhas("validacoes"));

    [Then("o contador de eventos repetidos deve aumentar em {int}")]
    public void EntaoOContadorAumenta(int quantidade) => Assert.Equal(_repetidosAntes + quantidade, _metricas.Repetidos);

    private Mqd.Servico.Ingestao.GravacaoDoLote Worker() => InstanciaDoWorker.Criar(_estado, _gravador, _metricas);

    private async Task Enviar(bool comToken)
    {
        using var cliente = _fabrica.Cliente(comToken);
        _resposta = await cliente.PostAsync(new Uri("/ingestao/v1/resposta.capturada", UriKind.Relative), EventosDeTeste.Lote([.. _lote]));
        _status = _resposta.StatusCode;
        contexto.Status = (int)_status;
        var texto = await _resposta.Content.ReadAsStringAsync();
        _corpo = texto.Length > 0 ? JsonNode.Parse(texto) : null;
    }
}
