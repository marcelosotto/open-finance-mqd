using System.Collections.Frozen;

namespace Mqd.Regua.Conversao;

/// <summary>
/// Palavra-chave do JSON Schema → tipo de erro do cliente oficial (RN24, F16), com os nomes da
/// biblioteca de JSON Schema usada por ele.
/// </summary>
public static class EquivalenciaDeTipos
{
    /// <summary>Palavras-chave que só organizam o schema e não geram erro próprio.</summary>
    public static readonly FrozenSet<string> Estruturais =
        new[] { "$schema", "$ref", "$defs", "properties", "items" }.ToFrozenSet(StringComparer.Ordinal);

    public static readonly FrozenDictionary<string, string> Tabela = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["required"] = "required",
        ["type"] = "invalid_type",
        ["enum"] = "enum",
        ["pattern"] = "pattern",
        ["format"] = "format",
        ["minLength"] = "string_gte",
        ["maxLength"] = "string_lte",
        ["minimum"] = "number_gte",
        ["maximum"] = "number_lte",
        ["minItems"] = "array_min_items",
        ["maxItems"] = "array_max_items",
        ["additionalProperties"] = "additional_property_not_allowed",
        ["allOf"] = "number_all_of",
        ["anyOf"] = "number_any_of",
        ["oneOf"] = "number_one_of",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>O tipo oficial da palavra-chave.</summary>
    /// <exception cref="ArgumentException">Palavra-chave sem tipo oficial.</exception>
    public static string TipoOficial(string palavraChave) =>
        Tabela.TryGetValue(palavraChave, out var tipo)
            ? tipo
            : throw new ArgumentException($"Palavra-chave sem tipo oficial: '{palavraChave}'.", nameof(palavraChave));
}
