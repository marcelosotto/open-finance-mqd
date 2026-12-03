using System.Text.Json;
using Mqd.Dominio.Regua;
using Mqd.Dominio.Validacao;
using Mqd.Validacao;

namespace Mqd.Testes.Unidade.Validacao;

public sealed class ValidadorDeSchemaTests
{
    private const string Sintetico = """
    {
      "$schema": "https://json-schema.org/draft/2020-12/schema",
      "$defs": {
        "Item": {
          "type": "object",
          "required": ["a", "b"],
          "additionalProperties": false,
          "properties": {
            "a": {"type": "string", "pattern": "^[0-9]+[.][0-9]{2}$"},
            "b": {"type": "string", "enum": ["X", "Y"]},
            "n": {"type": "string"},
            "c": {"anyOf": [{"type": "string"}, {"type": "integer"}]},
            "d": {"allOf": [{"type": "string", "maxLength": 2}]},
            "e": {"type": "string", "format": "date"},
            "m": {"type": "array", "items": {"type": "array", "items": {"type": "integer"}}},
            "o": {"oneOf": [{"type": "string"}, {"type": "integer"}]},
            "k": {"type": "integer", "multipleOf": 2}
          },
          "if": {"properties": {"b": {"const": "X"}}},
          "then": {"required": ["n"]}
        }
      },
      "type": "object",
      "required": ["data"],
      "properties": {
        "data": {"type": "array", "items": {"$ref": "#/$defs/Item"}},
        "meta": {"type": "object", "properties": {"lista": {"type": "array", "items": {"type": "integer"}}}}
      }
    }
    """;

    private static SchemaDeEndpoint Schema(string texto, string hash = "00000001") =>
        new("teste", "teste", new EndpointTemplate("/open-banking/teste/v1/itens"), "v1", "1.0.0", hash, true, JsonDocument.Parse(texto).RootElement);

    private static List<FalhaDeSchema> Validar(string corpo, string schema = Sintetico) =>
        new ValidadorDeSchema().Validar(JsonDocument.Parse(corpo).RootElement, Schema(schema)).ToList();

    [Fact]
    public void Tipo_errado_encerra_o_no_como_no_oficial()
    {
        var falha = Assert.Single(Validar("""{"data":[{"a":10,"b":7}]}"""), f => f.CaminhoDaInstancia == "/data/0/b");

        Assert.Equal("invalid_type", falha.TipoOficial);
        Assert.DoesNotContain(Validar("""{"data":[{"a":10,"b":7}]}"""), f => f.TipoOficial is "enum" or "pattern");
    }

    [Fact]
    public void Corpo_valido_nao_tem_falha() =>
        Assert.Empty(Validar("""{"data":[{"a":"10.00","b":"Y","c":1,"d":"ab","e":"2026-01-01","m":[[1]]}]}"""));

    [Fact]
    public void Cada_palavra_chave_vira_falha_com_tipo_campo_valor_e_esperado()
    {
        var falhas = Validar("""{"data":[{"a":"1500.5","b":"Z","c":true,"d":"abc","e":"2026-13-40","m":[[1,"x"]],"o":false,"k":3,"extra":1},{"b":"Y"}],"meta":{"lista":[1,"x"]}}""");

        Contem(new FalhaDeSchema("pattern", "pattern", "/data/0/a", null, Valor("\"1500.5\""), "^[0-9]+[.][0-9]{2}$"), falhas);
        Contem(new FalhaDeSchema("enum", "enum", "/data/0/b", null, Valor("\"Z\""), """["X","Y"]"""), falhas);
        Contem(new FalhaDeSchema("anyOf", "number_any_of", "/data/0/c", null, Valor("true"), "um dos schemas"), falhas);
        Contem(new FalhaDeSchema("oneOf", "number_one_of", "/data/0/o", null, Valor("false"), "um dos schemas"), falhas);
        Contem(new FalhaDeSchema("maxLength", "string_lte", "/data/0/d", null, Valor("\"abc\""), "2"), falhas);
        Contem(new FalhaDeSchema("format", "format", "/data/0/e", null, Valor("\"2026-13-40\""), "date"), falhas);
        Contem(new FalhaDeSchema("type", "invalid_type", "/data/0/m/0/1", null, Valor("\"x\""), "integer"), falhas);
        Contem(new FalhaDeSchema("multipleOf", "multipleOf", "/data/0/k", null, Valor("3"), "2"), falhas);
        Contem(new FalhaDeSchema("additionalProperties", "additional_property_not_allowed", "/data/0/extra", null, Valor("1"), "sem campos além dos declarados"), falhas);
        Contem(new FalhaDeSchema("required", "required", "/data/1", "a", null, "campo obrigatório"), falhas);
        Contem(new FalhaDeSchema("type", "invalid_type", "/meta/lista/1", null, Valor("\"x\""), "integer"), falhas);
        Assert.DoesNotContain(falhas, f => f.PalavraChave is "properties" or "items" or "allOf" or "then" or "if" or "const");
        Assert.DoesNotContain(falhas, f => f.CaminhoDaInstancia == "/data/0/c" && f.PalavraChave == "type");
    }

    [Fact]
    public void Erro_so_no_ramo_then_e_descartado()
    {
        // b = "X" exige n pelo then: o erro é condicional e some (RN21).
        Assert.Empty(Validar("""{"data":[{"a":"10.00","b":"X"}]}"""));
    }

    [Fact]
    public void Campo_obrigatorio_na_raiz()
    {
        var falha = Assert.Single(Validar("{}"));
        Assert.Equal(("required", "", "data"), (falha.PalavraChave, falha.CaminhoDaInstancia, falha.CampoAusente));
    }

    [Fact]
    public void Schema_sem_o_no_esperado_nao_quebra()
    {
        // Referência que não resolve e schema falso na raiz: as falhas saem sem esperado, sem exceção.
        const string quebrado = """{"$defs":{"X":{"type":"string"}},"properties":{"a":{"$ref":"#/$defs/X"},"b":false,"c":{"items":{"type":"string"}}}}""";
        var falhas = Validar("""{"a":1,"b":1,"c":[1]}""", quebrado);
        Assert.Contains(falhas, f => f.PalavraChave == "type" && f.CaminhoDaInstancia == "/a" && f.Esperado == "string");
        Assert.Contains(falhas, f => f.PalavraChave == "b" && f.CaminhoDaInstancia == "/b");
        Assert.Contains(falhas, f => f.PalavraChave == "type" && f.CaminhoDaInstancia == "/c/0");

        var raizFalsa = Validar("1", "false");
        Assert.Equal("false", Assert.Single(raizFalsa).PalavraChave);
    }

    [Fact]
    public void Required_sem_objeto_nao_inventa_campo() =>
        Assert.Contains(Validar("""{"data":[1]}"""), f => f.PalavraChave == "type" && f.CaminhoDaInstancia == "/data/0");

    [Fact]
    public void Schema_compilado_e_reaproveitado()
    {
        var validador = new ValidadorDeSchema();
        var schema = Schema(Sintetico, "00000009");
        var corpo = JsonDocument.Parse("{}").RootElement;
        Assert.Single(validador.Validar(corpo, schema));
        Assert.Single(validador.Validar(corpo, schema));
    }

    [Fact]
    public void Campo_extra_num_schema_real_que_proibe()
    {
        var regua = Mqd.Regua.Geracao.FormatoDaRegua.Embutida();
        var schema = regua.Buscar(new EndpointTemplate("/open-banking/funds/v1/investments/{investmentId}/transactions"), "v1")!;
        var corpo = ExemplosDaRegua.De(schema.Endpoint.Valor, "v1");
        corpo["data"]![0]!["extra"] = 1;

        var falhas = new ValidadorDeSchema().Validar(JsonDocument.Parse(corpo.ToJsonString()).RootElement, schema);

        var falha = Assert.Single(falhas);
        Assert.Equal(("additional_property_not_allowed", "/data/0/extra"), (falha.TipoOficial, falha.CaminhoDaInstancia));
    }

    private static void Contem(FalhaDeSchema esperada, List<FalhaDeSchema> falhas) =>
        Assert.True(falhas.Contains(esperada, Comparador.Instancia), $"Falta {esperada.PalavraChave} em {esperada.CaminhoDaInstancia}. Veio: "
            + string.Join("; ", falhas.Select(f => $"{f.PalavraChave}|{f.TipoOficial}|{f.CaminhoDaInstancia}|{f.CampoAusente}|{f.Valor?.GetRawText()}|{f.Esperado}")));

    private static JsonElement Valor(string json) => JsonDocument.Parse(json).RootElement;

    private sealed class Comparador : IEqualityComparer<FalhaDeSchema>
    {
        public static readonly Comparador Instancia = new();

        public bool Equals(FalhaDeSchema? x, FalhaDeSchema? y) =>
            x is not null && y is not null
            && (x.PalavraChave, x.TipoOficial, x.CaminhoDaInstancia, x.CampoAusente, x.Esperado) == (y.PalavraChave, y.TipoOficial, y.CaminhoDaInstancia, y.CampoAusente, y.Esperado)
            && x.Valor?.GetRawText() == y.Valor?.GetRawText();

        public int GetHashCode(FalhaDeSchema obj) => obj.CaminhoDaInstancia.GetHashCode(StringComparison.Ordinal);
    }
}
