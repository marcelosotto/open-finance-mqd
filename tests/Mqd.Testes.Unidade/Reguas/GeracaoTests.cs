using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using Mqd.Dominio.Regua;
using Mqd.Regua.Exemplos;
using Mqd.Regua.Geracao;
using Mqd.Regua.Leitura;
using Mqd.Regua.Travamento;

namespace Mqd.Testes.Unidade.Reguas;

/// <summary>US1 e US4: a régua das specs travadas e a busca (RN01, RN05 a RN07, RN16).</summary>
public sealed class GeracaoTests
{
    private const string Yaml = """
        openapi: 3.0.0
        info: {title: Contas, version: VERSAO}
        servers:
          - url: https://api.banco.com.br/open-banking/accounts/v2
        paths:
          /accounts:
            get:
              responses:
                '200': {$ref: '#/components/responses/Ok'}
                '400': {description: erro}
          /accounts/{accountId}:
            get:
              responses:
                '201':
                  description: ok
                  content:
                    application/json:
                      schema: {type: object, properties: {id: {type: string, example: x}}}
            post:
              responses:
                '201': {description: ok}
          /sem-json:
            get:
              responses:
                '200':
                  description: ok
                  content:
                    application/jwt:
                      schema: {type: string}
          /so-erro:
            get:
              responses:
                '404': {description: nada}
          /sem-get:
            delete:
              responses:
                '204': {description: ok}
        components:
          responses:
            Ok:
              description: ok
              content:
                application/json:
                  schema: {$ref: '#/components/schemas/Lista'}
          schemas:
            Lista:
              type: object
              required: [data]
              properties:
                data:
                  type: array
                  items: {type: string, maxLength: 3, example: abc}
        """;

    private static readonly EscopoOficial Escopo = new("teste", "2026-12-01", ["accounts"], [new ForaDoEscopo("/open-banking/accounts/v2/accounts/{accountId}", "v2", "teste")]);

    private static TravaDasSpecs Trava(params (string Id, string Caminho)[] contratos) =>
        new("dono/specs", new string('a', 40), TravaDasSpecs.CatalogoPadrao, contratos.Select(c => new ContratoTravado(c.Id, c.Caminho, new string('0', 64))).ToList());

    [Fact]
    public void Le_so_os_GET_2xx_json_com_template_e_versoes()
    {
        var operacoes = LeitorDeSpecs.Ler("accounts", "contas.yaml", Yaml.Replace("VERSAO", "2.5.1", StringComparison.Ordinal));

        Assert.Equal(["/open-banking/accounts/v2/accounts", "/open-banking/accounts/v2/accounts/{accountId}"], operacoes.Select(o => o.Endpoint));
        Assert.All(operacoes, o => Assert.Equal(("accounts", "v2", "2.5.1"), (o.Api, o.VersaoApi, o.VersaoSpec)));
        Assert.Equal("#/components/schemas/Lista", (string?)operacoes[0].SchemaDaResposta["$ref"]);
    }

    [Theory]
    [InlineData("servers:\n  - url: https://api.banco.com.br/open-banking/accounts/v2\n", "", "sem servers")]
    [InlineData("https://api.banco.com.br/open-banking/accounts/v2", "https://api.banco.com.br/outra/coisa", "fora do padrão")]
    public void Spec_sem_servidor_valido_e_recusada(string trecho, string troca, string mensagem)
    {
        var erro = Assert.Throws<Mqd.Regua.Conversao.ConversaoInvalidaException>(() =>
            LeitorDeSpecs.Ler("accounts", "contas.yaml", Yaml.Replace("VERSAO", "1.0.0", StringComparison.Ordinal).Replace(trecho, troca, StringComparison.Ordinal)));
        Assert.Contains(mensagem, erro.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Pattern_e_julgado_pelo_motor_de_validacao()
    {
        Assert.Null(LeitorDeSpecs.ErroDoPattern("^\\d{3}$"));
        Assert.NotNull(LeitorDeSpecs.ErroDoPattern("(?<x"));
    }

    [Fact]
    public void Versao_mais_recente_vence_dentro_da_versao_maior()
    {
        var arquivos = new Dictionary<string, string>
        {
            ["antiga.yaml"] = Yaml.Replace("VERSAO", "2.4.2", StringComparison.Ordinal),
            ["nova.yaml"] = Yaml.Replace("VERSAO", "2.5.1", StringComparison.Ordinal),
        };
        var regua = GeradorDeRegua.Gerar(Trava(("accounts", "nova.yaml"), ("accounts-antiga", "antiga.yaml")), c => arquivos[c], Escopo);

        var contas = regua.Buscar(new EndpointTemplate("/open-banking/accounts/v2/accounts"), "v2");
        Assert.NotNull(contas);
        Assert.Equal("2.5.1", contas.VersaoSpec);
        Assert.Equal(2, regua.Schemas.Count);
        Assert.Matches("^[0-9a-f]{8}$", contas.SchemaHash);
        Assert.True(contas.NoEscopoOficial);
        Assert.False(regua.Buscar(new EndpointTemplate("/open-banking/accounts/v2/accounts/{accountId}"), "v2")!.NoEscopoOficial);
        Assert.Null(regua.Buscar(new EndpointTemplate("/open-banking/accounts/v2/sem-json"), "v2"));
        Assert.Equal(GeradorDeRegua.VersaoClienteOficial, regua.VersaoClienteOficial);
    }

    [Fact]
    public void Escopo_por_familia()
    {
        Assert.False(Escopo.NoEscopo("payments", "/open-banking/payments/v4/x", "v4"));
        Assert.True(Escopo.NoEscopo("accounts", "/open-banking/accounts/v2/accounts", "v2"));
        var lido = EscopoOficial.Ler("""{"fonte": "f", "capturadoEm": "2026-12-01", "familias": ["accounts"], "foraDoEscopo": []}""");
        Assert.Equal(["accounts"], lido.Familias);
    }

    [Fact]
    public void Formato_do_arquivo_ida_e_volta()
    {
        var arquivos = new Dictionary<string, string> { ["c.yaml"] = Yaml.Replace("VERSAO", "2.5.1", StringComparison.Ordinal) };
        var regua = GeradorDeRegua.Gerar(Trava(("accounts", "c.yaml")), c => arquivos[c], Escopo);
        var texto = FormatoDaRegua.Escrever(regua);

        Assert.EndsWith("}\n", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", texto, StringComparison.Ordinal);
        Assert.Equal(texto, FormatoDaRegua.Escrever(FormatoDaRegua.Ler(texto)));
        var contrato = JsonSchema.FromText(File.ReadAllText(Repositorio.Caminho("specs", "001-fundacao-e-regua", "contracts", "regua.schema.json")));
        Assert.True(contrato.Evaluate(JsonDocument.Parse(texto).RootElement).IsValid);
    }

    [Fact]
    public void Gerar_duas_vezes_da_os_mesmos_bytes_no_commit_fixado()
    {
        var primeira = GerarDoRepositorio();
        var segunda = GerarDoRepositorio();

        Assert.Equal(FormatoDaRegua.Escrever(primeira), FormatoDaRegua.Escrever(segunda));
    }

    [Fact]
    public void Toda_operacao_GET_2xx_json_tem_schema_com_hash_e_versao()
    {
        var regua = GerarDoRepositorio();

        Assert.Equal(72, regua.Schemas.Count);
        Assert.All(regua.Schemas, s =>
        {
            Assert.Matches("^[0-9a-f]{8}$", s.SchemaHash);
            Assert.False(string.IsNullOrEmpty(s.VersaoSpec));
            Assert.True(s.NoEscopoOficial);
        });
    }

    [Fact]
    public void A_regua_embutida_e_a_gerada_das_specs_fixadas()
    {
        var embutida = FormatoDaRegua.Embutida();
        Assert.Equal(FormatoDaRegua.Escrever(GerarDoRepositorio()), FormatoDaRegua.Escrever(embutida));
    }

    [Fact]
    public void O_exemplo_de_cada_endpoint_e_valido_salvo_as_excecoes()
    {
        var regua = FormatoDaRegua.Embutida();
        var excecoes = ListasDaRegua.ExcecoesDeExemplo(File.ReadAllText(Repositorio.Caminho("config", "excecoes-de-exemplo.json")))
            .ToDictionary(e => (e.Endpoint, e.VersaoApi), e => e.Motivo);
        var trava = TravaDasSpecs.Ler(Repositorio.Caminho("specs.lock.json"));
        var pasta = Repositorio.PastaDasSpecs();

        var problemas = new List<string>();
        foreach (var contrato in trava.Contratos)
        {
            foreach (var operacao in LeitorDeSpecs.Ler(contrato.Id, contrato.CaminhoLocal, File.ReadAllText(Path.Combine(pasta, contrato.CaminhoLocal))))
            {
                var schema = regua.Buscar(new EndpointTemplate(operacao.Endpoint), operacao.VersaoApi)!;
                var exemplo = MontadorDeExemplo.Montar(operacao.SchemasDosComponentes, operacao.SchemaDaResposta, out var motivo);
                var avaliacao = exemplo is null ? null : JsonSchema.FromText(schema.Schema.GetRawText())
                    .Evaluate(JsonDocument.Parse(exemplo.ToJsonString()).RootElement, new EvaluationOptions { RequireFormatValidation = true, OutputFormat = OutputFormat.List });
                var valido = avaliacao?.IsValid == true;
                motivo ??= avaliacao?.Details?.Where(d => d.Errors is not null).Select(d => $"{d.InstanceLocation} {string.Join(",", d.Errors!.Values)}").FirstOrDefault();
                var excecao = excecoes.ContainsKey((operacao.Endpoint, operacao.VersaoApi));
                if (valido == excecao)
                {
                    problemas.Add(valido
                        ? $"{operacao.Endpoint} {operacao.VersaoApi}: exceção que passou a valer"
                        : $"{operacao.Endpoint} {operacao.VersaoApi}: exemplo inválido ({motivo ?? "não passa no schema"})");
                }
            }
        }

        Assert.True(problemas.Count == 0, string.Join(" || ", problemas));
        Assert.True(excecoes.Count * 10 < regua.Schemas.Count, $"exceções demais: {excecoes.Count}");
    }

    [Fact]
    public void Montador_cobre_tipos_composicoes_e_ciclos()
    {
        var componentes = JsonNode.Parse("""{"No": {"type": "object", "required": ["f"], "properties": {"f": {"$ref": "#/components/schemas/No"}}}}""")!.AsObject();
        Assert.Null(MontadorDeExemplo.Montar(componentes, JsonNode.Parse("""{"$ref": "#/components/schemas/No"}""")!, out var ciclo));
        Assert.Contains("cíclica", ciclo, StringComparison.Ordinal);

        var exemplo = MontadorDeExemplo.Montar(null, JsonNode.Parse("""
            {"properties": {"b": {"type": "boolean"}, "n": {"type": "number", "minimum": 2.5}, "i": {"type": "integer"},
             "e": {"type": "string", "enum": ["X"]}, "d": {"type": "string", "format": "date"}, "t": {"type": "string", "format": "date-time"},
             "s": {"type": "string", "minLength": 3}, "l": {"type": "array", "minItems": 2, "items": {"type": "string"}},
             "a": {"allOf": [{"type": "object", "properties": {"x": {"type": "string", "example": "1"}}}, {"type": "string", "example": "nao-objeto"}]}}}
            """)!, out var motivo);
        Assert.Null(motivo);
        Assert.Equal("""{"b":false,"n":3,"i":1,"e":"X","d":"2026-01-01","t":"2026-01-01T00:00:00Z","s":"aaa","l":["a","a"],"a":{"x":"1"}}""", exemplo!.ToJsonString());

        Assert.Null(MontadorDeExemplo.Montar(null, JsonNode.Parse("""{"type": "string", "pattern": "^x$"}""")!, out var semExemplo));
        Assert.Contains("pattern", semExemplo, StringComparison.Ordinal);
        Assert.Null(MontadorDeExemplo.Montar(null, JsonNode.Parse("""{"type": "file"}""")!, out var desconhecido));
        Assert.Contains("desconhecido", desconhecido, StringComparison.Ordinal);
        Assert.Null(MontadorDeExemplo.Montar(null, JsonNode.Parse("1")!, out _));
    }

    private static Mqd.Dominio.Regua.Regua GerarDoRepositorio() =>
        GeradorDeRegua.Gerar(Repositorio.Caminho("specs.lock.json"), Repositorio.PastaDasSpecs(), Repositorio.Caminho("config", "escopo-oficial.json"));
}
