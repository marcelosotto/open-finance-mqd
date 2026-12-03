using System.Net;
using System.Text.Json.Nodes;
using Mqd.Ferramentas;
using Mqd.Regua.Paridade;

namespace Mqd.Testes.Unidade.Paridade;

/// <summary>Spec 011: o corpus cego, a leitura dos relatórios do cliente oficial e a tradução das descrições.</summary>
public class CorpusEResultadoTests
{
    private static readonly BaseDoCorpus Base = new(
        "/open-banking/teste/v1/itens",
        "v1",
        JsonNode.Parse("""{"data":[{"nome":"a","valor":1,"ativo":true}],"meta":{"total":1}}""")!);

    [Fact]
    public void Corpus_comeca_pela_base_e_muta_cada_no()
    {
        var corpus = CorpusDeParidade.Gerar("r1", "c1", [Base]);

        Assert.Null(corpus.Casos[0].Mutacao);
        Assert.Equal("00001", corpus.Casos[0].Id);
        var mutacoes = corpus.Casos.Skip(1).Select(c => $"{c.Mutacao!.Operacao} {c.Mutacao.Ponteiro} {c.Mutacao.Valor?.ToJsonString()}").ToList();
        Assert.Contains("remover /data ", mutacoes);
        Assert.Contains("definir /data []", mutacoes);
        Assert.Contains("definir /data {}", mutacoes);
        Assert.Contains("definir /data/0/nome 10", mutacoes);
        Assert.Contains("definir /data/0/nome \"\"", mutacoes);
        Assert.Contains("definir /data/0/valor \"1\"", mutacoes);
        Assert.Contains("definir /data/0/valor 1.5", mutacoes);
        Assert.Contains("definir /data/0/ativo \"true\"", mutacoes);
        Assert.Contains($"definir /data/0/{CorpusDeParidade.CampoExtra} \"x\"", mutacoes);
        Assert.Contains($"definir /{CorpusDeParidade.CampoExtra} \"x\"", mutacoes);
        Assert.Equal(corpus.Casos.Count, corpus.Casos.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Corpo_aplica_a_mutacao_numa_copia()
    {
        var corpus = CorpusDeParidade.Gerar("r1", "c1", [Base]);
        var remover = corpus.Casos.First(c => c.Mutacao is { Operacao: Mutacao.Remover, Ponteiro: "/data/0/nome" });
        var trocarItem = new CasoDoCorpus("x", 0, new Mutacao(Mutacao.Definir, "/data/0", 5));

        Assert.Null(corpus.Corpo(remover)["data"]![0]!["nome"]);
        Assert.Equal(5, corpus.Corpo(trocarItem)["data"]![0]!.GetValue<int>());
        Assert.Equal("a", corpus.Bases[0].Corpo["data"]![0]!["nome"]!.GetValue<string>());
        Assert.Throws<InvalidDataException>(() => corpus.Corpo(new CasoDoCorpus("y", 0, new Mutacao(Mutacao.Definir, "", 1))));
        Assert.Throws<InvalidDataException>(() => corpus.Corpo(new CasoDoCorpus("z", 0, new Mutacao(Mutacao.Remover, "/data/0", null))));
        Assert.Equal("aaaa", corpus.Corpo(new CasoDoCorpus("w", 0, new Mutacao(Mutacao.Alongar, "/data/0/nome", 3)))["data"]![0]!["nome"]!.GetValue<string>());
        Assert.Throws<InvalidDataException>(() => corpus.Corpo(new CasoDoCorpus("v", 0, new Mutacao(Mutacao.Alongar, "/data/0/valor", 3))));
        Assert.Contains(corpus.Casos, c => c.Mutacao is { Operacao: Mutacao.Alongar, Ponteiro: "/data/0/nome" });

        var lista = CorpusDeParidade.Gerar("r", "c", [new BaseDoCorpus(Base.Endpoint, "v1", JsonNode.Parse("""{"data":["",""]}""")!)]);
        Assert.Equal(new string('A', 2), lista.Corpo(new CasoDoCorpus("u", 0, new Mutacao(Mutacao.Alongar, "/data/1", 2)))["data"]![1]!.GetValue<string>());
        Assert.Throws<InvalidDataException>(() => lista.Corpo(new CasoDoCorpus("t", 0, new Mutacao(Mutacao.Alongar, "/data", 2))));
    }

    [Fact]
    public void Corpus_gravado_e_lido_e_igual()
    {
        var corpus = CorpusDeParidade.Gerar("r1", "c1", [Base]);

        var lido = CorpusDeParidade.Ler(corpus.Escrever());

        Assert.Equal(corpus.Escrever(), lido.Escrever());
        Assert.Equal(corpus.Casos[3].FapiInteractionId, lido.Casos[3].FapiInteractionId);
        Assert.Matches("^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$", lido.Casos[3].FapiInteractionId);
        Assert.Throws<InvalidDataException>(() => CorpusDeParidade.Ler("""{"formato":2}"""));
    }

    [Fact]
    public void Relatorios_marcam_os_casos_com_erro()
    {
        var corpus = CorpusDeParidade.Gerar("r1", "c1", [Base]);
        var invalido = corpus.Casos[1];

        var resultado = ResultadoDoOficial.Consolidar(corpus, [Relatorio(corpus.Casos.Count - 1, []), Relatorio(1, [invalido.FapiInteractionId, invalido.FapiInteractionId])], "v.2.3.3", "abc");

        Assert.True(resultado.Casos[0].Valido);
        var caso = resultado.Casos[1];
        Assert.False(caso.Valido);
        Assert.Equal(new ErroDoOficial("data.nome", "Does not match pattern '^b$'"), Assert.Single(caso.Erros));
        var lido = ResultadoDoOficial.Ler(resultado.Escrever());
        Assert.Equal(resultado.Escrever(), lido.Escrever());
        Assert.Equal(("v.2.3.3", "abc", "r1"), (lido.ClienteOficial, lido.CommitDoCliente, lido.ReguaId));
    }

    [Fact]
    public void Relatorios_que_nao_fecham_com_o_corpus_sao_recusados()
    {
        var corpus = CorpusDeParidade.Gerar("r1", "c1", [Base]);

        Assert.Throws<InvalidDataException>(() => ResultadoDoOficial.Consolidar(corpus, [Relatorio(1, [])], "v", "c"));
        Assert.Throws<InvalidDataException>(() => ResultadoDoOficial.Consolidar(corpus, [Relatorio(corpus.Casos.Count, ["00000000-0000-4000-8000-000000000000"])], "v", "c"));
        Assert.Throws<InvalidDataException>(() => ResultadoDoOficial.Ler("""{"formato":9}"""));
    }

    [Theory]
    [InlineData("nome is required", "required")]
    [InlineData("Invalid type. Expected: string, given: integer", "invalid_type")]
    [InlineData("data.tipo must be one of the following: \"A\", \"B\"", "enum")]
    [InlineData("data.tipo does not match: \"A\"", "const")]
    [InlineData("Does not match pattern '^\\d{4}$'", "pattern")]
    [InlineData("Does not match format 'date-time'", "format")]
    [InlineData("String length must be greater than or equal to 1", "string_gte")]
    [InlineData("String length must be less than or equal to 80", "string_lte")]
    [InlineData("Must be greater than or equal to 0", "number_gte")]
    [InlineData("Must be greater than 0", "number_gt")]
    [InlineData("Must be less than or equal to 9", "number_lte")]
    [InlineData("Must be less than 9", "number_lt")]
    [InlineData("Must be a multiple of 2", "multiple_of")]
    [InlineData("Array must have at least 1 items", "array_min_items")]
    [InlineData("Array must have at most 3 items", "array_max_items")]
    [InlineData("array items[0,1] must be unique", "unique")]
    [InlineData("Must have at least 1 properties", "array_min_properties")]
    [InlineData("Must have at most 1 properties", "array_max_properties")]
    [InlineData("Additional property extra is not allowed", "additional_property_not_allowed")]
    [InlineData("Must validate at least one schema (anyOf)", "number_any_of")]
    [InlineData("Must validate one and only one schema (oneOf)", "number_one_of")]
    [InlineData("Must validate all the schemas (allOf)", "number_all_of")]
    [InlineData("Must not validate the schema (not)", "number_not")]
    [InlineData("Must validate \"then\" as \"if\" was valid", "condition_then")]
    [InlineData("Must validate \"else\" as \"if\" was not valid", "condition_else")]
    [InlineData("Has a dependency on outro", "missing_dependency")]
    [InlineData("No additional items allowed on array", "array_no_additional_items")]
    [InlineData("At least one of the items must match", "contains")]
    [InlineData("Property \"a\" does not match pattern x", "invalid_property_pattern")]
    [InlineData("Property name of \"a\" does not match", "invalid_property_name")]
    [InlineData("False always fails validation", "false")]
    [InlineData("algo novo", "desconhecido: algo novo")]
    public void Descricao_do_oficial_vira_o_tipo(string descricao, string tipo) => Assert.Equal(tipo, TraducaoDoOficial.Tipo(descricao));

    [Fact]
    public async Task Comando_oficial_envia_os_casos_e_grava_o_resultado()
    {
        using var pasta = new PastaTemporaria();
        var corpus = CorpusDeParidade.Gerar("r1", "c1", [Base]);
        pasta.Arquivo("corpus.json", corpus.Escrever());
        pasta.Arquivo("relatorios/report-001.json", Relatorio(corpus.Casos.Count, [corpus.Casos[2].FapiInteractionId]));
        using var oficial = new ClienteOficialFalso(HttpStatusCode.OK);
        var saida = new StringWriter();

        var codigo = await Roteador.Executar(
            ["paridade", "oficial", "--url", "http://oficial:8080", "--relatorios", Path.Combine(pasta.Caminho, "relatorios"), "--corpus", Path.Combine(pasta.Caminho, "corpus.json"), "--saida", Path.Combine(pasta.Caminho, "resultado.json"), "--commit-do-cliente", "abc"],
            saida,
            oficial);

        Assert.Equal(0, codigo);
        Assert.Equal(corpus.Casos.Count, oficial.Pedidos.Count);
        Assert.All(oficial.Pedidos, p => Assert.Equal(("/ValidateResponse", Base.Endpoint), (p.Caminho, p.Endpoint)));
        var resultado = ResultadoDoOficial.Ler(File.ReadAllText(Path.Combine(pasta.Caminho, "resultado.json")));
        Assert.Equal(corpus.Casos.Count - 1, resultado.Casos.Count(c => c.Valido));
        Assert.Equal("abc", resultado.CommitDoCliente);
    }

    [Fact]
    public async Task Comando_oficial_para_quando_o_cliente_recusa_ou_os_relatorios_nao_chegam()
    {
        using var pasta = new PastaTemporaria();
        var corpus = CorpusDeParidade.Gerar("r1", "c1", [Base]);
        pasta.Arquivo("corpus.json", corpus.Escrever());
        pasta.Arquivo("relatorios/vazio.txt", "");
        string[] argumentos = ["paridade", "oficial", "--url", "http://oficial:8080", "--relatorios", Path.Combine(pasta.Caminho, "relatorios"), "--corpus", Path.Combine(pasta.Caminho, "corpus.json"), "--espera", "0"];
        using var recusa = new ClienteOficialFalso(HttpStatusCode.BadRequest);
        using var aceita = new ClienteOficialFalso(HttpStatusCode.OK);
        var saida = new StringWriter();

        Assert.Equal(1, await Roteador.Executar(argumentos, saida, recusa));
        Assert.Contains("FALHA caso 00001: o cliente oficial respondeu 400", saida.ToString(), StringComparison.Ordinal);
        Assert.Equal(1, await Roteador.Executar(argumentos, saida, aceita));
        Assert.Contains("FALHA Os relatórios somam 0 respostas", saida.ToString(), StringComparison.Ordinal);
        Assert.Equal(1, await Roteador.Executar(["paridade", "oficial"], saida));
    }

    private static string Relatorio(int total, string[] fapis) => new JsonObject
    {
        ["ServerSummary"] = new JsonArray(new JsonObject
        {
            ["EndpointSummary"] = new JsonArray(new JsonObject
            {
                ["TotalRequests"] = total,
                ["Detail"] = new JsonArray(new JsonObject
                {
                    ["Field"] = "data.nome",
                    ["Details"] = new JsonArray(new JsonObject
                    {
                        ["ErrorType"] = "Does not match pattern '^b$'",
                        ["XFapiList"] = new JsonArray([.. fapis.Select(f => (JsonNode)f)]),
                    }),
                }),
            }),
        }),
    }.ToJsonString();

    private sealed class ClienteOficialFalso(HttpStatusCode status) : HttpMessageHandler
    {
        public List<(string Caminho, string Endpoint)> Pedidos { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Pedidos.Add((request.RequestUri!.AbsolutePath, request.Headers.GetValues("endpointName").Single()));
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent("Message enqueued for processing!") });
        }
    }
}
