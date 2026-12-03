using System.Net;
using System.Text.Json.Nodes;
using Mqd.Dominio.Ciclo;
using Mqd.Dominio.Validacao;
using Mqd.Servico.Api;
using Reqnroll;

namespace Mqd.Testes.Aceitacao.Passos;

/// <summary>Passos de investigacao.feature (spec 007), pela API do MQD em memória e com o worker de verdade.</summary>
[Binding]
public sealed class InvestigacaoPassos : IDisposable
{
    private const string Faturas = "/open-banking/credit-cards-accounts/v2/accounts/{creditCardAccountId}/bills";
    private static readonly DateTimeOffset Agora = new(2026, 12, 10, 14, 5, 0, TimeSpan.Zero);
    private readonly ApiEmMemoria _api = new(Agora);

    private JsonObject? _evento;
    private JsonNode? _aberto;
    private HttpStatusCode _status;
    private string _texto = "";

    public void Dispose() => _api.Dispose();

    private static string Instituicao(string nome) =>
        nome == "Banco Beta" ? EventosDeTeste.BancoBeta : throw new ArgumentException($"Instituição sem id de teste: {nome}", nameof(nome));

    private async Task<JsonNode> Pedir(string caminho)
    {
        var (status, corpo, _) = await _api.Pedir(HttpMethod.Get, caminho);
        _status = status;
        return corpo!;
    }

    [Given("o erro {string} em {string} do {string}")]
    public async Task DadoOErro(string tipo, string campo, string instituicao)
    {
        Assert.Equal(("pattern", "data.transactionAmount.amount"), (tipo, campo));
        _evento = EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido());
        _evento["serverOrgId"] = Instituicao(instituicao);
        await _api.Gravar(Agora.AddHours(-5), _evento);
        await _api.Gravar(Agora.AddHours(-1), EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido()));
    }

    [When("Paula abre o erro")]
    public async Task QuandoAbreOErro()
    {
        var lista = await Pedir($"/api/v1/erros?contraparte={_evento!["serverOrgId"]}");
        var chave = lista["itens"]!.AsArray().Single(e => e!["tipoOficial"]!.GetValue<string>() == "pattern" && e["campo"]!.GetValue<string>() == "data.transactionAmount.amount")!["chave"]!.GetValue<string>();
        _aberto = await Pedir($"/api/v1/erros/{chave}");
        Assert.Equal(HttpStatusCode.OK, _status);
    }

    [Then("ela deve ver o esperado, o valor mascarado, a primeira e a última vez")]
    public void EntaoVeOEsperado()
    {
        Assert.NotEmpty(_aberto!["esperado"]!.GetValue<string>());
        Assert.Equal("1500.5", _aberto["valorMascarado"]!.GetValue<string>());
        Assert.Equal(("2026-12-10T09:05:00.000Z", "2026-12-10T13:05:00.000Z"), (_aberto["primeiraVez"]!.GetValue<string>(), _aberto["ultimaVez"]!.GetValue<string>()));
    }

    [Then("o {string} da primeira ocorrência")]
    public void EntaoAPrimeiraOcorrencia(string cabecalho)
    {
        Assert.Equal("x-fapi-interaction-id", cabecalho);
        Assert.Equal(_evento!["fapiInteractionId"]!.GetValue<string>(), _aberto!["primeiraEvidencia"]!.GetValue<string>());
    }

    [Given("uma resposta inválida com amostra guardada")]
    public async Task DadoInvalidaComAmostra()
    {
        _evento = EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido());
        await _api.Gravar(Agora.AddHours(-1), _evento);
        Assert.Single(_api.Gravador.Linhas("amostras"));
    }

    [When("Paula abre a resposta pelo {string}")]
    public async Task QuandoAbreAResposta(string cabecalho)
    {
        Assert.Equal("x-fapi-interaction-id", cabecalho);
        _aberto = await Pedir($"/api/v1/respostas/{_evento!["fapiInteractionId"]}/corpo");
    }

    [Then("ela deve ver o payload mascarado com o valor inválido destacado")]
    public void EntaoVeOPayloadDestacado()
    {
        Assert.Equal((HttpStatusCode.OK, "amostra", true), (_status, _aberto!["origem"]!.GetValue<string>(), _aberto["mascarado"]!.GetValue<bool>()));
        var destaque = Assert.Single(_aberto["destaques"]!.AsArray())!.GetValue<string>();
        Assert.Equal("/data/0/transactionAmount/amount", destaque);
        Assert.Equal("1500.5", _aberto["corpo"]!["data"]![0]!["transactionAmount"]!["amount"]!.GetValue<string>());
        var nome = _evento!["body"]!["data"]![0]!["transactionName"]!.GetValue<string>();
        Assert.NotEqual(nome, _aberto["corpo"]!["data"]![0]!["transactionName"]!.GetValue<string>());
    }

    [Given("uma resposta inválida de {int} dias atrás")]
    public async Task DadoInvalidaAntiga(int dias)
    {
        _evento = EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido());
        await _api.Gravar(Agora.AddDays(-dias), _evento);
    }

    [When("Paula abre a resposta")]
    public async Task QuandoAbreARespostaAntiga()
    {
        _aberto = await Pedir($"/api/v1/validacoes/{_evento!["fapiInteractionId"]}");
        Assert.Equal(HttpStatusCode.OK, _status);
    }

    [Then("ela deve ver os erros e o aviso {string}")]
    public async Task EntaoVeOsErrosEOAviso(string aviso)
    {
        Assert.Contains(_aberto!["erros"]!.AsArray(), e => e!["tipoOficial"]!.GetValue<string>() == "pattern");
        Assert.Equal([aviso], _aberto["avisos"]!.AsArray().Select(a => a!.GetValue<string>()));
        await Pedir($"/api/v1/respostas/{_evento!["fapiInteractionId"]}/corpo");
        Assert.Equal(HttpStatusCode.Gone, _status);
    }

    [When("Sílvia exporta a evidência de cartões em outubro")]
    public async Task QuandoExporta()
    {
        // Uma fatura com o valor mínimo fora do pattern e um CPF no corpo, que nunca sai sem máscara (RN40), e o erro já corrigido.
        var corpo = ExemplosDaRegua.De(Faturas);
        var dados = corpo["data"] is JsonArray lista ? lista[0]!.AsObject() : corpo["data"]!.AsObject();
        dados["billMinimumAmount"]!["amount"] = "1500.5";
        dados["cpfNumber"] = "98765432100";
        _evento = EventosDeTeste.Resposta(corpo, role: "SERVER", endpoint: Faturas);
        _evento["source"] = "trafego";
        _evento["environment"] = "producao";
        await _api.Gravar(new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero), _evento);
        await _api.Gravar(new DateTimeOffset(2026, 10, 16, 12, 0, 0, TimeSpan.Zero), EventosDeTeste.Resposta(ExemplosDaRegua.De(Faturas), role: "SERVER", endpoint: Faturas).Trafego());
        var erro = (await _api.Investigacao.ErrosDaFamilia(Codigos.De(Role.Server), "credit-cards-accounts", DateTimeOffset.MinValue, Agora, CancellationToken.None))[0];
        await _api.Estado.SalvarErros([new SituacaoDoErro(erro.Erro.Chave, EstadoDoErro.Resolvido, erro.Erro.PrimeiraVez, erro.Erro.UltimaVez, erro.Erro.PrimeiraEvidencia, new DateTimeOffset(2026, 10, 20, 0, 0, 0, TimeSpan.Zero))], CancellationToken.None);

        var de = Uri.EscapeDataString("2026-10-01T00:00:00Z");
        var ate = Uri.EscapeDataString("2026-11-01T00:00:00Z");
        var (status, evidencia, resposta) = await _api.Pedir(HttpMethod.Get, $"/api/v1/evidencias?family=credit-cards-accounts&de={de}&ate={ate}");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.StartsWith("attachment", resposta.Content.Headers.ContentDisposition!.ToString(), StringComparison.Ordinal);
        _aberto = evidencia;
        _texto = evidencia!.ToJsonString();
    }

    [Then("o arquivo deve ter a série do IC, os erros, a primeira evidência, a data da correção e os tickets ligados")]
    public void EntaoOArquivoTemAEvidencia()
    {
        Assert.Equal(2, _aberto!["serieDoIc"]!.AsArray().Count);
        var erro = _aberto["erros"]!.AsArray().Single(e => e!["campo"]!.GetValue<string>().EndsWith("billMinimumAmount.amount", StringComparison.Ordinal))!;
        Assert.Equal(_evento!["fapiInteractionId"]!.GetValue<string>(), erro["primeiraEvidencia"]!.GetValue<string>());
        Assert.Equal("2026-10-20T00:00:00.000Z", erro["corrigidoEm"]!.GetValue<string>());
        Assert.NotNull(_aberto["tickets"]);
        Assert.Contains(RotasDaInvestigacao.AvisoDosTickets, _aberto["avisos"]!.AsArray().Select(a => a!.GetValue<string>()));
    }

    [Then("nenhum dado pessoal sem máscara")]
    public void EntaoNenhumDadoPessoal()
    {
        Assert.DoesNotContain("98765432100", _texto, StringComparison.Ordinal);
        foreach (var valor in Pessoais(_evento!["body"]!))
        {
            Assert.DoesNotContain(valor, _texto, StringComparison.Ordinal);
        }
    }

    /// <summary>Os valores dos atributos da lista de máscara (RN40) no corpo.</summary>
    private static IEnumerable<string> Pessoais(JsonNode no) => no switch
    {
        JsonObject objeto => objeto.SelectMany(p => ConfiguracaoDaMascara.Padrao.Atributos.Contains(p.Key) && p.Value is JsonValue v && v.TryGetValue<string>(out var texto) && texto.Length > 2 ? [texto] : p.Value is null ? [] : Pessoais(p.Value)),
        JsonArray lista => lista.OfType<JsonNode>().SelectMany(Pessoais),
        _ => [],
    };
}

/// <summary>O recorte da prévia num evento de teste (RN15).</summary>
internal static class EventoDeTrafego
{
    public static JsonObject Trafego(this JsonObject evento)
    {
        evento["source"] = "trafego";
        evento["environment"] = "producao";
        return evento;
    }
}
