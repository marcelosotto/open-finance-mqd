using System.Text.Json.Nodes;
using Mqd.Dominio.Regua;

namespace Mqd.Regua.Conversao;

/// <summary>Spec que a conversão não aceita: referência fora de <c>#/components/schemas</c> ou schema ausente.</summary>
public sealed class ConversaoInvalidaException : Exception
{
    public ConversaoInvalidaException()
    {
    }

    public ConversaoInvalidaException(string message)
        : base(message)
    {
    }

    public ConversaoInvalidaException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Resultado da conversão de uma resposta: o JSON Schema 2020-12 e os avisos.</summary>
public sealed record SchemaConvertido(JsonObject Schema, IReadOnlyList<AvisoDeConversao> Avisos);

/// <summary>
/// Converte o schema OpenAPI 3.0 de uma resposta em JSON Schema 2020-12 (RN02, RN03, RN04).
/// Trabalha sobre a árvore JSON da spec; não lê arquivo nem rede.
/// </summary>
public sealed class ConversorDeSchema
{
    public const string Dialeto = "https://json-schema.org/draft/2020-12/schema";

    private const string PrefixoDaReferencia = "#/components/schemas/";

    private static readonly HashSet<string> FormatosMantidos = new(StringComparer.Ordinal) { "date", "date-time" };

    private static readonly string[] Simples =
        ["type", "required", "enum", "minLength", "maxLength", "minimum", "maximum", "minItems", "maxItems"];

    private static readonly string[] Composicoes = ["allOf", "oneOf", "anyOf"];

    private readonly Func<string, string?> _erroDoPattern;

    /// <param name="erroDoPattern">Devolve o motivo quando o motor de validação não compila o pattern; nulo quando compila.</param>
    public ConversorDeSchema(Func<string, string?> erroDoPattern)
    {
        _erroDoPattern = erroDoPattern;
    }

    /// <summary>Converte o schema de uma resposta, levando só os <c>$defs</c> alcançados a partir dela.</summary>
    /// <param name="schemasDosComponentes"><c>components.schemas</c> da spec.</param>
    /// <param name="schemaDaResposta">Schema de <c>content.application/json</c> da resposta.</param>
    /// <param name="api">Identificador da spec, para os avisos.</param>
    /// <param name="endpoint">Template do endpoint, para os avisos.</param>
    public SchemaConvertido Converter(JsonObject? schemasDosComponentes, JsonNode schemaDaResposta, string api, string endpoint)
    {
        ArgumentNullException.ThrowIfNull(schemaDaResposta);
        var contexto = new Contexto(schemasDosComponentes ?? [], api, endpoint, _erroDoPattern);
        var raiz = contexto.Converter(schemaDaResposta, string.Empty);
        var defs = new JsonObject();
        while (contexto.Pendentes.TryDequeue(out var nome))
        {
            defs[nome] = contexto.Converter(contexto.Componente(nome), $"/$defs/{nome}");
        }

        var schema = new JsonObject { ["$schema"] = Dialeto };
        foreach (var (chave, valor) in raiz)
        {
            schema[chave] = valor!.DeepClone();
        }

        if (defs.Count > 0)
        {
            schema["$defs"] = defs;
        }

        return new SchemaConvertido(schema, contexto.Avisos);
    }

    private sealed class Contexto(JsonObject componentes, string api, string endpoint, Func<string, string?> erroDoPattern)
    {
        private readonly HashSet<string> _vistos = new(StringComparer.Ordinal);

        public Queue<string> Pendentes { get; } = new();

        public List<AvisoDeConversao> Avisos { get; } = [];

        public JsonNode Componente(string nome) =>
            componentes[nome] ?? throw new ConversaoInvalidaException($"{endpoint}: schema '{nome}' não existe em components.schemas.");

        public JsonObject Converter(JsonNode no, string caminho)
        {
            if (no is not JsonObject origem)
            {
                throw new ConversaoInvalidaException($"{endpoint}: schema inválido em '{caminho}'.");
            }

            if (origem["$ref"] is JsonValue referencia)
            {
                return new JsonObject { ["$ref"] = Referencia(referencia.GetValue<string>()) };
            }

            var destino = new JsonObject();
            foreach (var chave in Simples)
            {
                if (origem[chave] is { } valor)
                {
                    destino[chave] = valor.DeepClone();
                }
            }

            if (origem["nullable"] is JsonValue anulavel && anulavel.GetValue<bool>())
            {
                AceitarNulo(destino);
            }

            if (origem["format"] is JsonValue formato && FormatosMantidos.Contains(formato.GetValue<string>()))
            {
                destino["format"] = formato.GetValue<string>();
            }

            if (origem["pattern"] is JsonValue padrao)
            {
                var texto = padrao.GetValue<string>();
                var erro = erroDoPattern(texto);
                if (erro is null)
                {
                    destino["pattern"] = texto;
                }
                else
                {
                    Avisos.Add(new AvisoDeConversao(api, endpoint, caminho.Length == 0 ? "/" : caminho, "pattern", erro));
                }
            }

            if (origem["properties"] is JsonObject propriedades)
            {
                var convertidas = new JsonObject();
                foreach (var (nome, valor) in propriedades)
                {
                    convertidas[nome] = Converter(valor!, $"{caminho}/properties/{nome}");
                }

                destino["properties"] = convertidas;
            }

            if (origem["items"] is { } itens)
            {
                destino["items"] = Converter(itens, $"{caminho}/items");
            }

            switch (origem["additionalProperties"])
            {
                case JsonValue permitido:
                    destino["additionalProperties"] = permitido.GetValue<bool>();
                    break;
                case JsonObject schemaAdicional:
                    destino["additionalProperties"] = Converter(schemaAdicional, $"{caminho}/additionalProperties");
                    break;
            }

            foreach (var composicao in Composicoes)
            {
                if (origem[composicao] is JsonArray partes)
                {
                    var convertidas = new JsonArray();
                    for (var i = 0; i < partes.Count; i++)
                    {
                        convertidas.Add(Converter(partes[i]!, $"{caminho}/{composicao}/{i}"));
                    }

                    destino[composicao] = convertidas;
                }
            }

            return destino;
        }

        private string Referencia(string referencia)
        {
            if (!referencia.StartsWith(PrefixoDaReferencia, StringComparison.Ordinal))
            {
                throw new ConversaoInvalidaException($"{endpoint}: referência não suportada '{referencia}'.");
            }

            var nome = referencia[PrefixoDaReferencia.Length..];
            if (_vistos.Add(nome))
            {
                Pendentes.Enqueue(nome);
            }

            return $"#/$defs/{nome}";
        }

        private static void AceitarNulo(JsonObject destino)
        {
            if (destino["type"] is JsonValue tipo)
            {
                destino["type"] = new JsonArray(tipo.GetValue<string>(), "null");
            }

            if (destino["enum"] is JsonArray valores && !valores.Any(v => v is null))
            {
                valores.Add(null);
            }
        }
    }
}
