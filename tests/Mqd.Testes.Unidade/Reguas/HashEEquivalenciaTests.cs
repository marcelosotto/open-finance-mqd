using System.Text.Json;
using System.Text.Json.Nodes;
using Mqd.Dominio.Regua;
using Mqd.Regua.Conversao;

namespace Mqd.Testes.Unidade.Reguas;

public sealed class HashEEquivalenciaTests
{
    [Fact]
    public void Hash_tem_8_hexadecimais_e_ignora_a_ordem_das_chaves()
    {
        var a = JsonNode.Parse("""{"type": "object", "properties": {"b": {"type": "string"}, "a": {"enum": [2, 1]}}}""")!;
        var b = JsonNode.Parse("""{"properties": {"a": {"enum": [2, 1]}, "b": {"type": "string"}}, "type": "object"}""")!;

        Assert.Matches("^[0-9a-f]{8}$", HashDoSchema.Calcular(a));
        Assert.Equal(HashDoSchema.Calcular(a), HashDoSchema.Calcular(b));
        Assert.NotEqual(HashDoSchema.Calcular(a), HashDoSchema.Calcular(JsonNode.Parse("""{"type": "object"}""")!));
        Assert.Equal("""{"properties":{"a":{"enum":[2,1]},"b":{"type":"string"}},"type":"object"}""", HashDoSchema.Canonico(b));
        Assert.Null(HashDoSchema.Ordenar(null));
        Assert.Equal("""[1,null]""", HashDoSchema.Ordenar(JsonNode.Parse("[1, null]"))!.ToJsonString());
    }

    [Fact]
    public void Id_da_regua_nao_depende_da_ordem_dos_schemas()
    {
        var vazio = JsonDocument.Parse("{}").RootElement;
        SchemaDeEndpoint S(string e, string h) => new("a", "a", new EndpointTemplate(e), "v1", "1.0.0", h, true, vazio);
        var lista = new[] { S("/open-banking/a/v1/x", "11111111"), S("/open-banking/a/v1/y", "22222222") };

        Assert.Equal(HashDoSchema.IdDaRegua(lista), HashDoSchema.IdDaRegua(lista.Reverse()));
        Assert.NotEqual(HashDoSchema.IdDaRegua(lista), HashDoSchema.IdDaRegua([lista[0]]));
    }

    [Theory]
    [InlineData("required", "required")]
    [InlineData("type", "invalid_type")]
    [InlineData("enum", "enum")]
    [InlineData("pattern", "pattern")]
    [InlineData("format", "format")]
    [InlineData("minLength", "string_gte")]
    [InlineData("maxLength", "string_lte")]
    [InlineData("minimum", "number_gte")]
    [InlineData("maximum", "number_lte")]
    [InlineData("minItems", "array_min_items")]
    [InlineData("maxItems", "array_max_items")]
    [InlineData("additionalProperties", "additional_property_not_allowed")]
    public void Tipo_oficial_de_cada_palavra_chave(string palavraChave, string tipo) =>
        Assert.Equal(tipo, EquivalenciaDeTipos.TipoOficial(palavraChave));

    [Fact]
    public void Palavra_chave_sem_tipo_e_erro() =>
        Assert.Throws<ArgumentException>(() => EquivalenciaDeTipos.TipoOficial("const"));

    [Fact]
    public void Toda_palavra_chave_mantida_pela_conversao_tem_tipo_ou_e_estrutural()
    {
        var conversor = new ConversorDeSchema(_ => null);
        var tudo = JsonNode.Parse("""
            {"type": "object", "required": ["a"], "additionalProperties": false, "minItems": 1, "maxItems": 1,
             "allOf": [{"type": "object"}], "oneOf": [{"type": "object"}], "anyOf": [{"type": "object"}],
             "items": {"type": "string"}, "enum": [1], "nullable": true,
             "properties": {"a": {"$ref": "#/components/schemas/A"},
                            "s": {"type": "string", "minLength": 1, "maxLength": 2, "pattern": "a", "format": "date", "minimum": 0, "maximum": 1}}}
            """)!;
        var schema = conversor.Converter(JsonNode.Parse("""{"A": {"type": "string"}}""")!.AsObject(), tudo, "a", "/open-banking/a/v1/x").Schema;

        var palavras = new HashSet<string>(StringComparer.Ordinal);
        Coletar(schema, palavras);
        var semTipo = palavras.Where(p => !EquivalenciaDeTipos.Tabela.ContainsKey(p) && !EquivalenciaDeTipos.Estruturais.Contains(p)).ToList();
        Assert.Empty(semTipo);
    }

    private static void Coletar(JsonNode? no, HashSet<string> palavras)
    {
        if (no is not JsonObject objeto)
        {
            return;
        }

        foreach (var (chave, valor) in objeto)
        {
            if (chave is "properties" or "$defs")
            {
                palavras.Add(chave);
                foreach (var (_, filho) in valor!.AsObject())
                {
                    Coletar(filho, palavras);
                }

                continue;
            }

            palavras.Add(chave);
            switch (valor)
            {
                case JsonObject:
                    Coletar(valor, palavras);
                    break;
                case JsonArray lista when chave is "allOf" or "oneOf" or "anyOf":
                    foreach (var item in lista)
                    {
                        Coletar(item, palavras);
                    }

                    break;
            }
        }
    }

    [Fact]
    public void Avisos_novos_e_sumidos_sao_apontados()
    {
        var a = new AvisoDeConversao("a", "/open-banking/a/v1/x", "/p", "pattern", "m");
        var b = new AvisoDeConversao("a", "/open-banking/a/v1/y", "/p", "pattern", "m");

        Assert.Empty(ConferenciaDeAvisos.Conferir([a], [a with { Motivo = "outro" }]));
        var falhas = ConferenciaDeAvisos.Conferir([a], [b]);
        Assert.Equal(2, falhas.Count);
        Assert.StartsWith("aviso novo: /open-banking/a/v1/x", falhas[0], StringComparison.Ordinal);
        Assert.StartsWith("aviso aceito que não aparece mais: /open-banking/a/v1/y", falhas[1], StringComparison.Ordinal);
    }
}
