using System.Text.Json.Nodes;
using Mqd.Regua.Conversao;

namespace Mqd.Testes.Unidade.Reguas;

/// <summary>RN02, RN03 e RN04 sobre trechos sintéticos (research R1: o commit atual não usa nullable nem composições).</summary>
public sealed class ConversorDeSchemaTests
{
    private const string Endpoint = "/open-banking/accounts/v2/accounts";

    private static readonly ConversorDeSchema Conversor = new(p => p.Contains("(?<", StringComparison.Ordinal) ? "não compila" : null);

    private static JsonObject Converter(string componentes, string resposta) =>
        Conversor.Converter(JsonNode.Parse(componentes)!.AsObject(), JsonNode.Parse(resposta)!, "accounts", Endpoint).Schema;

    [Fact]
    public void Ref_vira_defs_so_com_os_alcancados()
    {
        var schema = Converter(
            """{"A": {"type": "object", "properties": {"b": {"$ref": "#/components/schemas/B"}}}, "B": {"type": "string"}, "C": {"type": "string"}}""",
            """{"$ref": "#/components/schemas/A"}""");

        Assert.Equal(ConversorDeSchema.Dialeto, (string?)schema["$schema"]);
        Assert.Equal("#/$defs/A", (string?)schema["$ref"]);
        Assert.Equal("#/$defs/B", (string?)schema["$defs"]!["A"]!["properties"]!["b"]!["$ref"]);
        Assert.NotNull(schema["$defs"]!["B"]);
        Assert.Null(schema["$defs"]!["C"]);
    }

    [Fact]
    public void Ciclo_termina()
    {
        var schema = Converter(
            """{"No": {"type": "object", "properties": {"filho": {"$ref": "#/components/schemas/No"}}}}""",
            """{"$ref": "#/components/schemas/No"}""");

        Assert.Equal("#/$defs/No", (string?)schema["$defs"]!["No"]!["properties"]!["filho"]!["$ref"]);
    }

    [Fact]
    public void Schema_sem_referencia_nao_tem_defs()
    {
        var schema = Converter("{}", """{"type": "string"}""");
        Assert.Null(schema["$defs"]);
        Assert.Equal("string", (string?)schema["type"]);
    }

    [Fact]
    public void Nullable_aceita_null_no_tipo_e_no_enum()
    {
        var schema = Converter("{}", """{"type": "string", "nullable": true, "enum": ["A", "B"]}""");
        Assert.Equal("""["string","null"]""", schema["type"]!.ToJsonString());
        Assert.Equal("""["A","B",null]""", schema["enum"]!.ToJsonString());
    }

    [Fact]
    public void Nullable_falso_ou_sem_tipo_nao_muda_nada()
    {
        Assert.Equal("\"string\"", Converter("{}", """{"type": "string", "nullable": false}""")["type"]!.ToJsonString());
        Assert.Equal("""["integer","null"]""", Converter("{}", """{"type": "integer", "nullable": true}""")["type"]!.ToJsonString());
        var semTipo = Converter("{}", """{"nullable": true, "enum": ["A", null]}""");
        Assert.Null(semTipo["type"]);
        Assert.Equal("""["A",null]""", semTipo["enum"]!.ToJsonString());
    }

    [Fact]
    public void AdditionalProperties_so_quando_declarado()
    {
        var schema = Converter("{}", """
            {"type": "object", "properties": {
              "livre": {"type": "object"},
              "fechado": {"type": "object", "additionalProperties": false},
              "mapa": {"type": "object", "additionalProperties": {"type": "string", "example": "x"}}}}
            """);
        var propriedades = schema["properties"]!;
        Assert.Null(propriedades["livre"]!["additionalProperties"]);
        Assert.False((bool)propriedades["fechado"]!["additionalProperties"]!);
        Assert.Equal("""{"type":"string"}""", propriedades["mapa"]!["additionalProperties"]!.ToJsonString());
    }

    [Theory]
    [InlineData("date", true)]
    [InlineData("date-time", true)]
    [InlineData("double", false)]
    [InlineData("integer", false)]
    [InlineData("url", false)]
    public void Format_so_para_date_e_date_time(string formato, bool mantido)
    {
        var schema = Converter("{}", $$"""{"type": "string", "format": "{{formato}}"}""");
        Assert.Equal(mantido, schema["format"] is not null);
    }

    [Fact]
    public void Descarta_o_que_nao_e_regra_e_mantem_as_palavras_da_RN02()
    {
        var schema = Converter("{}", """
            {"type": "object", "required": ["a"], "description": "d", "example": {}, "discriminator": {"propertyName": "a"},
             "readOnly": true, "x-regra": 1, "deprecated": true,
             "properties": {"a": {"type": "string", "minLength": 1, "maxLength": 3, "pattern": "^a+$", "enum": ["a"]},
                            "n": {"type": "number", "minimum": 0, "maximum": 9},
                            "l": {"type": "array", "minItems": 1, "maxItems": 2, "items": {"type": "integer"}}}}
            """);

        Assert.Equal(["$schema", "type", "required", "properties"], schema.Select(p => p.Key));
        Assert.Equal(["type", "enum", "minLength", "maxLength", "pattern"], schema["properties"]!["a"]!.AsObject().Select(p => p.Key));
        Assert.Equal("^a+$", (string?)schema["properties"]!["a"]!["pattern"]);
        Assert.Equal("""{"type":"number","minimum":0,"maximum":9}""", schema["properties"]!["n"]!.ToJsonString());
        Assert.Equal("""{"type":"array","minItems":1,"maxItems":2,"items":{"type":"integer"}}""", schema["properties"]!["l"]!.ToJsonString());
    }

    [Fact]
    public void Composicoes_sao_convertidas()
    {
        var schema = Converter(
            """{"A": {"type": "string"}}""",
            """{"allOf": [{"$ref": "#/components/schemas/A"}], "oneOf": [{"type": "string"}], "anyOf": [{"type": "integer", "description": "x"}]}""");
        Assert.Equal("""[{"$ref":"#/$defs/A"}]""", schema["allOf"]!.ToJsonString());
        Assert.Equal("""[{"type":"string"}]""", schema["oneOf"]!.ToJsonString());
        Assert.Equal("""[{"type":"integer"}]""", schema["anyOf"]!.ToJsonString());
    }

    [Fact]
    public void Ref_ignora_as_palavras_irmas()
    {
        var schema = Converter("""{"A": {"type": "string"}}""", """{"$ref": "#/components/schemas/A", "description": "x", "maxLength": 2}""");
        Assert.Null(schema["maxLength"]);
    }

    [Fact]
    public void Pattern_que_nao_compila_vira_aviso_e_sai_do_schema()
    {
        var convertido = Conversor.Converter(
            JsonNode.Parse("""{"A": {"type": "object", "properties": {"n": {"type": "string", "pattern": "(?<x"}}}}""")!.AsObject(),
            JsonNode.Parse("""{"$ref": "#/components/schemas/A"}""")!,
            "accounts",
            Endpoint);

        Assert.Null(convertido.Schema["$defs"]!["A"]!["properties"]!["n"]!["pattern"]);
        var aviso = Assert.Single(convertido.Avisos);
        Assert.Equal(("accounts", Endpoint, "/$defs/A/properties/n", "pattern", "não compila"), (aviso.Api, aviso.Endpoint, aviso.Campo, aviso.PalavraChave, aviso.Motivo));
    }

    [Fact]
    public void Pattern_na_raiz_tem_campo_barra()
    {
        var convertido = Conversor.Converter(null, JsonNode.Parse("""{"type": "string", "pattern": "(?<x"}""")!, "accounts", Endpoint);
        Assert.Equal("/", Assert.Single(convertido.Avisos).Campo);
    }

    [Theory]
    [InlineData("""{"$ref": "#/components/responses/X"}""", "referência não suportada")]
    [InlineData("""{"$ref": "#/components/schemas/Faltando"}""", "não existe")]
    [InlineData("""{"type": "object", "properties": {"a": 1}}""", "schema inválido")]
    public void Spec_invalida_e_recusada(string resposta, string trecho)
    {
        var erro = Assert.Throws<ConversaoInvalidaException>(() => Converter("{}", resposta));
        Assert.Contains(trecho, erro.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Resposta_nula_e_recusada() =>
        Assert.Throws<ArgumentNullException>(() => Conversor.Converter(null, null!, "a", Endpoint));

    [Fact]
    public void Excecao_tem_os_construtores_padrao()
    {
        Assert.NotNull(new ConversaoInvalidaException().Message);
        var interna = new InvalidOperationException("x");
        Assert.Same(interna, new ConversaoInvalidaException("y", interna).InnerException);
    }
}
