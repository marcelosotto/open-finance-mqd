using System.Text.Json;
using Json.Schema;
using Mqd.Dominio.Regua;
using Mqd.Regua.Conversao;
using Mqd.Regua.Exemplos;
using Mqd.Regua.Geracao;
using Mqd.Regua.Leitura;
using Mqd.Regua.Travamento;
using Reqnroll;

namespace Mqd.Testes.Aceitacao.Passos;

/// <summary>Passos de regua.feature (spec 001). A ativação fica para a spec 007, e o resultado da validação, para a 002.</summary>
[Binding]
public sealed class ReguaPassos
{
    private Mqd.Dominio.Regua.Regua? _regua;
    private Mqd.Dominio.Regua.Regua? _segunda;
    private TravaDasSpecs? _trava;
    private Dictionary<string, string> _arquivos = [];
    private readonly List<string> _invalidos = [];
    private IReadOnlyList<string> _falhasDaAtivacao = [];
    private AvisoDeConversao? _avisoNovo;
    private SchemaDeEndpoint? _escolhido;

    private static EscopoOficial Escopo => EscopoOficial.Ler(File.ReadAllText(Repositorio.Caminho("config", "escopo-oficial.json")));

    private static Mqd.Dominio.Regua.Regua GerarDoRepositorio() =>
        GeradorDeRegua.Gerar(Repositorio.Caminho("specs.lock.json"), Repositorio.PastaDasSpecs(), Repositorio.Caminho("config", "escopo-oficial.json"));

    [Given("o commit fixado das specs oficiais")]
    [Given("o mesmo commit das specs")]
    public void DadoOCommitFixado() => _trava = TravaDasSpecs.Ler(Repositorio.Caminho("specs.lock.json"));

    [Given("a régua gerada")]
    public void DadoAReguaGerada() => _regua = GerarDoRepositorio();

    [When("a régua é gerada")]
    public void QuandoAReguaEGerada() => _regua = GerarDoRepositorio();

    [When("a régua é gerada duas vezes")]
    public void QuandoAReguaEGeradaDuasVezes()
    {
        _regua = GerarDoRepositorio();
        _segunda = GerarDoRepositorio();
    }

    [Then("todo endpoint GET com resposta 2xx deve ter um schema")]
    public void EntaoTodoEndpointTemSchema()
    {
        var pasta = Repositorio.PastaDasSpecs();
        var operacoes = _trava!.Contratos.SelectMany(c => LeitorDeSpecs.Ler(c.Id, c.CaminhoLocal, File.ReadAllText(Path.Combine(pasta, c.CaminhoLocal)))).ToList();
        Assert.NotEmpty(operacoes);
        Assert.All(operacoes, o => Assert.NotNull(_regua!.Buscar(new EndpointTemplate(o.Endpoint), o.VersaoApi)));
        Assert.Equal(operacoes.Count, _regua!.Schemas.Count);
    }

    [Then("cada schema deve ter {string} e versão da spec")]
    public void EntaoCadaSchemaTemHashEVersao(string campo)
    {
        Assert.Equal("schema_hash", campo);
        Assert.All(_regua!.Schemas, s =>
        {
            Assert.Matches("^[0-9a-f]{8}$", s.SchemaHash);
            Assert.Matches(@"^\d+\.\d+\.\d+$", s.VersaoSpec);
        });
    }

    [When("o exemplo de resposta de cada endpoint é validado")]
    public void QuandoOExemploEValidado()
    {
        var pasta = Repositorio.PastaDasSpecs();
        foreach (var contrato in TravaDasSpecs.Ler(Repositorio.Caminho("specs.lock.json")).Contratos)
        {
            foreach (var o in LeitorDeSpecs.Ler(contrato.Id, contrato.CaminhoLocal, File.ReadAllText(Path.Combine(pasta, contrato.CaminhoLocal))))
            {
                var schema = _regua!.Buscar(new EndpointTemplate(o.Endpoint), o.VersaoApi)!;
                var exemplo = MontadorDeExemplo.Montar(o.SchemasDosComponentes, o.SchemaDaResposta, out _);
                var valido = exemplo is not null && JsonSchema.FromText(schema.Schema.GetRawText())
                    .Evaluate(JsonDocument.Parse(exemplo.ToJsonString()).RootElement, new EvaluationOptions { RequireFormatValidation = true }).IsValid;
                if (!valido)
                {
                    _invalidos.Add($"{o.Endpoint}|{o.VersaoApi}");
                }
            }
        }
    }

    [Then("todos devem ser {string}, exceto os da lista de exceções conhecidas")]
    public void EntaoTodosValidosMenosExcecoes(string resultado)
    {
        Assert.Equal("valid", resultado);
        var excecoes = ListasDaRegua.ExcecoesDeExemplo(File.ReadAllText(Repositorio.Caminho("config", "excecoes-de-exemplo.json")))
            .Select(e => $"{e.Endpoint}|{e.VersaoApi}").Order(StringComparer.Ordinal);
        Assert.Equal(excecoes, _invalidos.Order(StringComparer.Ordinal));
    }

    [Given("que a régua nova traz um pattern que não compila e não está na lista aceita")]
    public void DadoUmPatternQueNaoCompila()
    {
        var conversor = new ConversorDeSchema(LeitorDeSpecs.ErroDoPattern);
        var convertido = conversor.Converter(
            null,
            System.Text.Json.Nodes.JsonNode.Parse("""{"type": "object", "properties": {"number": {"type": "string", "pattern": "(?<x"}}}""")!,
            "accounts",
            "/open-banking/accounts/v2/accounts");
        _avisoNovo = Assert.Single(convertido.Avisos);
    }

    [When("Tiago tenta ativar a régua")]
    public void QuandoTiagoTentaAtivar() =>
        _falhasDaAtivacao = ConferenciaDeAvisos.Conferir([_avisoNovo!], ListasDaRegua.AvisosAceitos(File.ReadAllText(Repositorio.Caminho("config", "avisos-aceitos.json"))));

    [Then("a ativação deve ser recusada com o endpoint e o campo do aviso")]
    public void EntaoAAtivacaoERecusada()
    {
        var falha = Assert.Single(_falhasDaAtivacao);
        Assert.Contains("/open-banking/accounts/v2/accounts", falha, StringComparison.Ordinal);
        Assert.Contains("/properties/number", falha, StringComparison.Ordinal);
    }

    [Then("os hashes devem ser iguais")]
    public void EntaoOsHashesSaoIguais()
    {
        Assert.Equal(_regua!.ReguaId, _segunda!.ReguaId);
        Assert.Equal(_regua.Schemas.Select(s => s.SchemaHash), _segunda.Schemas.Select(s => s.SchemaHash));
    }

    [Given("que o commit traz as versões {string} e {string} da API de contas")]
    public void DadoDuasVersoesDeContas(string antiga, string nova)
    {
        var trava = TravaDasSpecs.Ler(Repositorio.Caminho("specs.lock.json"));
        var contas = trava.Contratos.Single(c => c.Id == "accounts");
        var texto = File.ReadAllText(Path.Combine(Repositorio.PastaDasSpecs(), contas.CaminhoLocal));
        var atual = System.Text.RegularExpressions.Regex.Match(texto, @"version: '?(\d+\.\d+\.\d+)'?").Groups[1].Value;
        _arquivos = new()
        {
            ["antiga.yaml"] = texto.Replace($"version: {atual}", $"version: {antiga}", StringComparison.Ordinal).Replace($"version: '{atual}'", $"version: '{antiga}'", StringComparison.Ordinal),
            ["nova.yaml"] = texto.Replace($"version: {atual}", $"version: {nova}", StringComparison.Ordinal).Replace($"version: '{atual}'", $"version: '{nova}'", StringComparison.Ordinal),
        };
        _trava = trava with
        {
            Contratos = [new ContratoTravado("accounts", "antiga.yaml", contas.Sha256), new ContratoTravado("accounts-nova", "nova.yaml", contas.Sha256)],
        };
    }

    [When("chega uma resposta de {string}")]
    public void QuandoChegaUmaResposta(string endpoint)
    {
        var regua = GeradorDeRegua.Gerar(_trava!, c => _arquivos[c], Escopo);
        _escolhido = regua.Buscar(new EndpointTemplate(endpoint), "v2");
    }

    [Then("ela deve ser validada com a versão {string}")]
    public void EntaoValidadaComAVersao(string versao) => Assert.Equal(versao, _escolhido!.VersaoSpec);

    private const string MotivoDoAdiamento = "Adiado: a ativação é da spec 007 e o resultado da validação é da spec 002 (spec 001, Assumptions).";

    [Given("resultados de ontem com a régua {string}")]
    [When("Tiago ativa a régua {string}")]
    [Then("os resultados de ontem devem continuar com {string}")]
    [Then("os novos resultados devem gravar {string}")]
    [Then("o resultado deve ser marcado {string}")]
    public static void AdiadoComValor(string valor) => Assert.Skip($"{MotivoDoAdiamento} ({valor})");

    [Given("um endpoint que não está na tabela de endpoints validados pelo MQD")]
    [When("uma resposta dele é validada")]
    [Then("não deve entrar na prévia do IQD")]
    public static void Adiado() => Assert.Skip(MotivoDoAdiamento);
}
