using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Time.Testing;
using Mqd.Dominio.Regras;
using Mqd.Dominio.Regua;
using Mqd.Dominio.Validacao;
using Mqd.Regua.Geracao;
using Mqd.Servico.Ingestao;
using Mqd.Validacao;
using Reqnroll;

namespace Mqd.Testes.Aceitacao.Passos;

/// <summary>Passos de regras-alem-do-mqd.feature e regras-entre-paginas.feature (spec 004).</summary>
[Binding]
public sealed class RegrasPassos
{
    private const string Transacoes = "/open-banking/accounts/v2/accounts/{accountId}/transactions";

    private string _enviado = "0b0a9c1e-1111-4111-8111-000000000003";
    private string _recebido = "0b0a9c1e-1111-4111-8111-000000000003";
    private string _query = "";
    private readonly JsonNode _corpo = ExemplosDaRegua.De(Transacoes);
    private ResultadoDaValidacao? _resultado;

    private readonly List<PaginaResumida> _paginas = [];
    private string _primeiroTrace = "p1";
    private IReadOnlyList<ErroDeQualidade> _errosEntrePaginas = [];
    private LinhasDoLote? _linhas;

    [Given("que a Instituição A enviou {string} igual a {string}")]
    public void DadoQueEnviou(string cabecalho, string valor)
    {
        Assert.Equal(RegraInteractionId.Campo, cabecalho);
        _enviado = valor;
    }

    [When("o {string} responde com {string}")]
    public void QuandoORespondeCom(string banco, string valor)
    {
        Assert.NotEmpty(banco);
        _recebido = valor;
    }

    [Given("a consulta com {string} e {string}")]
    public void DadoAConsultaComDois(string de, string ate) => _query = $"{de}&{ate}";

    [Given("a consulta com {string}")]
    public void DadoAConsultaCom(string filtro) => _query = filtro;

    [When("um registro tem {string} igual a {string}")]
    public void QuandoUmRegistroTem(string campo, string valor) => _corpo["data"]![0]![campo] = valor;

    [Given("uma resposta sem erro de schema e com erro de cabeçalho")]
    public void DadoSoComErroDeCabecalho() => _recebido = "";

    [Then("deve haver um erro de origem {string}")]
    public void EntaoErroDeOrigem(string origem) => Assert.Contains(Resultado().Erros, e => Codigos.De(e.Origem) == origem);

    [Then("deve haver um erro de origem {string} em {string}")]
    public void EntaoErroDeOrigemNoCampo(string origem, string campo) =>
        Assert.Contains(Resultado().Erros, e => Codigos.De(e.Origem) == origem && e.Campo == campo);

    [Then("o registro deve estar dentro da janela, porque em Brasília ainda é dia {int}")]
    public void EntaoDentroDaJanela(int dia)
    {
        Assert.DoesNotContain(Resultado().Erros, e => e.Origem == OrigemDaRegra.Business);
        Assert.Equal(dia, RegraJanelaDeDatas.DiaEmBrasilia(_corpo["data"]![0]!["transactionDateTime"]!.GetValue<string>())!.Value.Day);
    }

    [Then("ela deve contar como sem erro no IC")]
    public void EntaoSemErroNoIc() => Assert.False(Resultado().TemErroDeSchema());

    [Then("como com erro na conformidade ampliada")]
    public void EntaoComErroNaAmpliada()
    {
        Assert.Equal(Mqd.Dominio.Validacao.Resultado.Invalid, Resultado().Resultado);
        Assert.Contains(Resultado().Erros, e => e.Origem == OrigemDaRegra.Header);
    }

    [Given(@"^uma paginação de (\d+) páginas com (.*) registros$")]
    public void DadoUmaPaginacao(int quantidade, string registros)
    {
        var contagens = registros.Replace(" e ", ",", StringComparison.Ordinal).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();
        Assert.Equal(quantidade, contagens.Count);
        _paginas.AddRange(contagens.Select((n, i) => new PaginaResumida(i + 1, $"p{i + 1}", n, null, quantidade, Enumerable.Range(0, n).Select(j => $"T{i + 1}-{j}").ToList())));
    }

    [Given("{string} igual a {int}")]
    public void DadoTotalDeclarado(string campo, int total)
    {
        Assert.Equal("meta.totalRecords", campo);
        for (var i = 0; i < _paginas.Count; i++)
        {
            _paginas[i] = _paginas[i] with { TotalRecordsDeclared = total };
        }
    }

    [Given("que o {string} {string} aparece nas páginas {int} e {int}")]
    public void DadoIdRepetido(string campo, string id, int uma, int outra)
    {
        Assert.Equal("transactionId", campo);
        _paginas.AddRange(Enumerable.Range(1, Math.Max(uma, outra)).Select(n => new PaginaResumida(n, $"p{n}", 2, null, null, n == uma || n == outra ? [id, $"X{n}"] : [$"X{n}"])));
    }

    [Given("uma paginação cuja primeira página tem o trace {string}")]
    public void DadoOTraceDaPrimeira(string trace) => _primeiroTrace = trace;

    [Given("uma paginação com totalRecords igual ao total entregue e ids distintos")]
    public void DadoPaginacaoCoerente()
    {
        _paginas.Add(new PaginaResumida(1, "p1", 2, 3, 2, ["T1", "T2"]));
        _paginas.Add(new PaginaResumida(2, "p2", 1, 3, 2, ["T3"]));
    }

    [When("chega {string}")]
    public void QuandoChega(string tipo)
    {
        Assert.Equal("paginacao.concluida", tipo);
        _errosEntrePaginas = RegrasEntrePaginas.Avaliar(Paginacao());
    }

    [When("há erro entre páginas")]
    public async Task QuandoHaErroEntrePaginas()
    {
        _paginas.Add(new PaginaResumida(1, _primeiroTrace, 1, 2, 1, ["T1"]));
        var evento = new JsonObject
        {
            ["correlationId"] = "c-1",
            ["serverOrgId"] = EventosDeTeste.BancoBeta,
            ["endpoint"] = Transacoes,
            ["apiVersion"] = "v2",
            ["family"] = "accounts",
            ["firstFapiInteractionId"] = _primeiroTrace,
            ["pages"] = new JsonArray(_paginas.Select(p => (JsonNode)new JsonObject
            {
                ["page"] = p.Page,
                ["fapiInteractionId"] = p.FapiInteractionId,
                ["records"] = p.Records,
                ["totalRecordsDeclared"] = p.TotalRecordsDeclared,
                ["totalPagesDeclared"] = p.TotalPagesDeclared,
                ["recordIds"] = new JsonArray(p.RecordIds.Select(i => (JsonNode)i).ToArray()),
            }).ToArray()),
        };
        var processador = new ProcessadorDePaginacoes(FormatoDaRegua.Embutida(), new SemPrimeiraPagina(), new FakeTimeProvider());
        _linhas = await processador.Processar([new MensagemDoLog("mqd.paginacao.concluida", 0, 0, Encoding.UTF8.GetBytes(evento.ToJsonString()))], CancellationToken.None);
    }

    [Then("deve haver um erro {string} em {string} com esperado {int}")]
    public void EntaoErroComEsperado(string origem, string campo, int esperado) =>
        Assert.Contains(_errosEntrePaginas, e => Codigos.De(e.Origem) == origem && e.Campo == campo && e.Esperado == esperado.ToString(System.Globalization.CultureInfo.InvariantCulture));

    [Then(@"^deve haver um erro ""(.*)"" em ""(.*)"" com (\d+) ocorrência$")]
    public void EntaoErroComOcorrencias(string origem, string campo, int ocorrencias) =>
        Assert.Contains(_errosEntrePaginas, e => Codigos.De(e.Origem) == origem && e.Campo == campo && e.Ocorrencias == ocorrencias);

    [Then("o erro deve ser gravado no trace {string}")]
    public void EntaoGravadoNoTrace(string trace)
    {
        Assert.NotEmpty(_linhas!.Erros);
        Assert.All(_linhas.Erros, e => Assert.Equal(trace, e["trace_id"]!.GetValue<string>()));
    }

    [Then("nenhum erro deve ser gravado")]
    public void EntaoNenhumErro() => Assert.Empty(_errosEntrePaginas);

    private PaginacaoConcluida Paginacao() => new("c-1", EventosDeTeste.BancoBeta, Transacoes, "v2", "accounts", _primeiroTrace, _paginas);

    private ResultadoDaValidacao Resultado()
    {
        if (_resultado is not null)
        {
            return _resultado;
        }

        var bytes = Encoding.UTF8.GetBytes(_corpo.ToJsonString());
        _resultado = new ValidadorDeResposta(FormatoDaRegua.Embutida(), ConfiguracaoDaValidacao.Padrao, TimeProvider.System).Validar(new RespostaCapturada
        {
            Role = Role.Client,
            Endpoint = new EndpointTemplate(Transacoes),
            ApiVersion = "v2",
            FapiInteractionId = _enviado,
            ReceivedFapiInteractionId = _recebido,
            Query = _query,
            Body = bytes,
            BodyBytes = bytes.Length,
        });
        return _resultado;
    }

    private sealed class SemPrimeiraPagina : ILeituraDaPrimeiraPagina
    {
        public Task<JsonObject?> Ler(string traceId, CancellationToken cancelamento) => Task.FromResult<JsonObject?>(null);
    }
}
