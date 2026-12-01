using System.Text.Json.Nodes;

namespace Mqd.Regua.Exemplos;

/// <summary>
/// Monta um corpo de exemplo a partir do schema OpenAPI da resposta, com os <c>example</c> dos campos
/// (research R6). Devolve nulo quando um campo exige um valor que só o <c>example</c> daria.
/// </summary>
internal static class MontadorDeExemplo
{
    private const string PrefixoDaReferencia = "#/components/schemas/";
    private const int ProfundidadeMaxima = 32;

    public static JsonNode? Montar(JsonObject? componentes, JsonNode schema, out string? motivo)
    {
        var contexto = new Contexto(componentes ?? []);
        var exemplo = contexto.Montar(schema, "", 0);
        motivo = contexto.Motivo;
        return contexto.Motivo is null ? exemplo : null;
    }

    private sealed class Contexto(JsonObject componentes)
    {
        public string? Motivo { get; private set; }

        public JsonNode? Montar(JsonNode no, string caminho, int profundidade)
        {
            if (Motivo is not null || no is not JsonObject schema)
            {
                return null;
            }

            if (profundidade > ProfundidadeMaxima)
            {
                Motivo = $"referência cíclica em {caminho}";
                return null;
            }

            if (schema["$ref"]?.GetValue<string>() is { } referencia && referencia.StartsWith(PrefixoDaReferencia, StringComparison.Ordinal))
            {
                return Montar(componentes[referencia[PrefixoDaReferencia.Length..]]!, caminho, profundidade + 1);
            }

            if (schema["example"] is { } exemplo)
            {
                return exemplo.DeepClone();
            }

            if (schema["enum"] is JsonArray valores && valores.Count > 0)
            {
                return valores[0]?.DeepClone();
            }

            if (schema["allOf"] is JsonArray partes)
            {
                var junto = new JsonObject();
                foreach (var parte in partes)
                {
                    if (Montar(parte!, caminho, profundidade + 1) is JsonObject objeto)
                    {
                        foreach (var (chave, valor) in objeto)
                        {
                            junto[chave] = valor?.DeepClone();
                        }
                    }
                }

                return junto;
            }

            var tipo = schema["type"]?.GetValue<string>() ?? (schema["properties"] is not null ? "object" : null);
            return tipo switch
            {
                "object" => Objeto(schema, caminho, profundidade),
                "array" => Lista(schema, caminho, profundidade),
                "string" => Texto(schema, caminho),
                "integer" or "number" => JsonValue.Create(schema["minimum"]?.GetValue<double>() is { } minimo ? (long)Math.Ceiling(minimo) : 1),
                "boolean" => JsonValue.Create(false),
                _ => Falhar($"tipo desconhecido em {caminho}"),
            };
        }

        private JsonObject Objeto(JsonObject schema, string caminho, int profundidade)
        {
            var objeto = new JsonObject();
            var obrigatorios = schema["required"]?.AsArray().Select(n => n?.GetValue<string>()).ToHashSet(StringComparer.Ordinal) ?? [];
            foreach (var (nome, propriedade) in schema["properties"]?.AsObject() ?? [])
            {
                var valor = Montar(propriedade!, $"{caminho}/{nome}", profundidade + 1);
                if (Motivo is not null && !obrigatorios.Contains(nome))
                {
                    // Campo opcional sem valor seguro fica de fora: o exemplo continua válido.
                    Motivo = null;
                    continue;
                }

                objeto[nome] = valor;
            }

            return objeto;
        }

        private JsonArray Lista(JsonObject schema, string caminho, int profundidade)
        {
            var quantidade = Math.Max(1, schema["minItems"]?.GetValue<int>() ?? 1);
            var lista = new JsonArray();
            for (var i = 0; i < quantidade && schema["items"] is { } itens; i++)
            {
                lista.Add(Montar(itens, $"{caminho}/{i}", profundidade + 1));
            }

            return lista;
        }

        private JsonNode? Texto(JsonObject schema, string caminho)
        {
            switch (schema["format"]?.GetValue<string>())
            {
                case "date":
                    return "2026-01-01";
                case "date-time":
                    return "2026-01-01T00:00:00Z";
            }

            if (schema["pattern"] is not null)
            {
                return Falhar($"campo com pattern e sem example em {caminho}");
            }

            var minimo = schema["minLength"]?.GetValue<int>() ?? 1;
            return new string('a', Math.Max(1, minimo));
        }

        private JsonNode? Falhar(string motivo)
        {
            Motivo ??= motivo;
            return null;
        }
    }
}
