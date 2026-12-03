using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using Mqd.Dominio.Regua;
using Mqd.Dominio.Validacao;
using Mqd.Regua.Conversao;

namespace Mqd.Validacao;

/// <summary>Valida o corpo contra o JSON Schema da régua e devolve as falhas, antes do agrupamento.</summary>
public interface IValidadorDeSchema
{
    IReadOnlyList<FalhaDeSchema> Validar(JsonElement corpo, SchemaDeEndpoint schema);
}

/// <summary>
/// Validação com JsonSchema.Net (research R1 a R4 da spec 002): avaliação rápida primeiro, a saída
/// hierárquica só no corpo inválido, percorrida pelos nós inválidos. Erros de <c>if</c>, <c>then</c> e
/// <c>else</c> são descartados (RN21); <c>anyOf</c> e <c>oneOf</c> viram um erro só. O que a régua pede e
/// os campos ausentes de <c>required</c> saem do próprio schema, nunca das mensagens.
/// </summary>
public sealed class ValidadorDeSchema : IValidadorDeSchema
{
    private static readonly EvaluationOptions Rapida = new() { OutputFormat = OutputFormat.Flag, RequireFormatValidation = true };
    private static readonly EvaluationOptions Detalhada = new() { OutputFormat = OutputFormat.Hierarchical, RequireFormatValidation = true };

    /// <summary>Palavras-chave que só resumem os filhos e não viram erro próprio.</summary>
    private static readonly FrozenSet<string> Resumos = new[]
    {
        "properties", "patternProperties", "additionalProperties", "items", "prefixItems", "allOf", "$ref", "if", "then", "else",
        "dependentSchemas", "unevaluatedProperties", "unevaluatedItems", "contains", "propertyNames",
    }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenSet<string> Condicionais = new[] { "if", "then", "else" }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenSet<string> Composicoes = new[] { "anyOf", "oneOf" }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly JsonSerializerOptions Compacto = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly ConcurrentDictionary<string, JsonSchema> _compilados = new(StringComparer.Ordinal);

    public IReadOnlyList<FalhaDeSchema> Validar(JsonElement corpo, SchemaDeEndpoint schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var compilado = _compilados.GetOrAdd($"{schema.Endpoint.Valor}|{schema.VersaoApi}|{schema.SchemaHash}", _ => JsonSchema.FromText(schema.Schema.GetRawText()));
        if (compilado.Evaluate(corpo, Rapida).IsValid)
        {
            return [];
        }

        var falhas = new List<FalhaDeSchema>();
        new Percurso(schema.Schema, corpo, falhas).Visitar(compilado.Evaluate(corpo, Detalhada), schema.Schema, []);
        return falhas;
    }

    private sealed class Percurso(JsonElement raizDoSchema, JsonElement corpo, List<FalhaDeSchema> falhas)
    {
        public void Visitar(EvaluationResults no, JsonElement? noDoSchema, IReadOnlyList<string> caminho)
        {
            if (caminho.Any(Condicionais.Contains))
            {
                return;
            }

            var instancia = no.InstanceLocation.ToString();
            var erros = no.Errors ?? new Dictionary<string, string>();
            // Como no oficial, o tipo errado encerra a avaliação do nó: enum, pattern e os demais não contam (spec 011).
            foreach (var palavra in erros.ContainsKey("type") ? ["type"] : (IEnumerable<string>)erros.Keys)
            {
                Registrar(palavra, caminho, noDoSchema, instancia);
            }

            foreach (var filho in no.Details ?? [])
            {
                if (filho.IsValid)
                {
                    continue;
                }

                var caminhoDoFilho = CaminhoNormalizado.Segmentos(filho.EvaluationPath.ToString());
                var relativo = caminhoDoFilho.Skip(caminho.Count).ToList();
                if (relativo.Count > 0 && Composicoes.Contains(relativo[0]))
                {
                    continue;
                }

                Visitar(filho, Seguir(noDoSchema, relativo), caminhoDoFilho);
            }
        }

        private void Registrar(string palavra, IReadOnlyList<string> caminho, JsonElement? noDoSchema, string instancia)
        {
            if (palavra.Length == 0)
            {
                // Schema falso: no JSON Schema da régua, só aparece em additionalProperties: false.
                palavra = caminho.Count > 0 ? caminho[^1] : "false";
                if (palavra == "additionalProperties")
                {
                    Adicionar(palavra, instancia, null, "sem campos além dos declarados");
                    return;
                }
            }
            else if (Resumos.Contains(palavra))
            {
                return;
            }

            if (palavra == "required")
            {
                foreach (var ausente in Ausentes(noDoSchema, instancia))
                {
                    Adicionar(palavra, instancia, ausente, "campo obrigatório");
                }

                return;
            }

            Adicionar(palavra, instancia, null, Esperado(palavra, noDoSchema));
        }

        private void Adicionar(string palavra, string instancia, string? ausente, string esperado) =>
            falhas.Add(new FalhaDeSchema(
                palavra,
                EquivalenciaDeTipos.Tabela.TryGetValue(palavra, out var tipo) ? tipo : palavra,
                instancia,
                ausente,
                ausente is null ? Resolver(corpo, instancia) : null,
                esperado));

        private IEnumerable<string> Ausentes(JsonElement? noDoSchema, string instancia)
        {
            var objeto = Resolver(corpo, instancia);
            if (noDoSchema is not { ValueKind: JsonValueKind.Object } schema
                || !schema.TryGetProperty("required", out var obrigatorios)
                || objeto is not { ValueKind: JsonValueKind.Object } valor)
            {
                return [];
            }

            return obrigatorios.EnumerateArray().Select(o => o.GetString()!).Where(nome => !valor.TryGetProperty(nome, out _));
        }

        private static string Esperado(string palavra, JsonElement? noDoSchema)
        {
            if (Composicoes.Contains(palavra))
            {
                return "um dos schemas";
            }

            if (noDoSchema is not { ValueKind: JsonValueKind.Object } schema || !schema.TryGetProperty(palavra, out var valor))
            {
                return "";
            }

            return valor.ValueKind == JsonValueKind.String ? valor.GetString()! : JsonNode.Parse(valor.GetRawText())!.ToJsonString(Compacto);
        }

        /// <summary>Segue o caminho relativo da avaliação no schema, resolvendo <c>$ref</c> em <c>$defs</c>.</summary>
        private JsonElement? Seguir(JsonElement? atual, List<string> relativo)
        {
            for (var i = 0; i < relativo.Count && atual is { ValueKind: JsonValueKind.Object } no; i++)
            {
                var segmento = relativo[i];
                if (segmento == "$ref")
                {
                    atual = no.TryGetProperty("$ref", out var referencia) ? Resolver(raizDoSchema, referencia.GetString()!.TrimStart('#')) : null;
                }
                else if (segmento is "properties" or "patternProperties" or "$defs" or "allOf" or "prefixItems" && i + 1 < relativo.Count)
                {
                    atual = Filho(Filho(no, segmento), relativo[++i]);
                }
                else
                {
                    atual = Filho(no, segmento);
                    if (segmento == "items" && i + 1 < relativo.Count && relativo[i + 1] == "items")
                    {
                        // O JsonSchema.Net 9 repete o segmento items no caminho do filho (research R1).
                        i++;
                    }
                }
            }

            return atual;
        }

        private static JsonElement? Filho(JsonElement? no, string nome) => no switch
        {
            { ValueKind: JsonValueKind.Object } objeto when objeto.TryGetProperty(nome, out var filho) => filho,
            { ValueKind: JsonValueKind.Array } lista when int.TryParse(nome, out var i) && i < lista.GetArrayLength() => lista[i],
            _ => null,
        };

        private static JsonElement? Resolver(JsonElement raiz, string ponteiro)
        {
            JsonElement? atual = raiz;
            foreach (var segmento in CaminhoNormalizado.Segmentos(ponteiro))
            {
                atual = Filho(atual, segmento);
            }

            return atual;
        }
    }
}
