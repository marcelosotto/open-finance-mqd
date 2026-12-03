namespace Mqd.Regua.Paridade;

/// <summary>
/// Traduz a descrição que o cliente oficial relata no <c>ErrorType</c> para o tipo de erro oficial (RN24). O
/// cliente grava o texto do gojsonschema v1.2.0 no idioma padrão; a tabela segue os modelos de texto da biblioteca
/// (F16, research R4 da spec 011). A ordem importa: os modelos mais longos vêm antes dos que são prefixo deles.
/// </summary>
public static class TraducaoDoOficial
{
    /// <summary>Prefixo do tipo quando a descrição não bate com nenhum modelo conhecido.</summary>
    public const string Desconhecido = "desconhecido";

    private static readonly (Func<string, bool> Bate, string Tipo)[] Modelos =
    [
        (d => d.EndsWith(" is required", StringComparison.Ordinal), "required"),
        (d => d.StartsWith("Invalid type. Expected: ", StringComparison.Ordinal), "invalid_type"),
        (d => d.Contains(" must be one of the following: ", StringComparison.Ordinal), "enum"),
        (d => d.Contains(" does not match: ", StringComparison.Ordinal), "const"),
        (d => d.StartsWith("Does not match pattern '", StringComparison.Ordinal), "pattern"),
        (d => d.StartsWith("Does not match format '", StringComparison.Ordinal), "format"),
        (d => d.StartsWith("String length must be greater than or equal to ", StringComparison.Ordinal), "string_gte"),
        (d => d.StartsWith("String length must be less than or equal to ", StringComparison.Ordinal), "string_lte"),
        (d => d.StartsWith("Must be greater than or equal to ", StringComparison.Ordinal), "number_gte"),
        (d => d.StartsWith("Must be greater than ", StringComparison.Ordinal), "number_gt"),
        (d => d.StartsWith("Must be less than or equal to ", StringComparison.Ordinal), "number_lte"),
        (d => d.StartsWith("Must be less than ", StringComparison.Ordinal), "number_lt"),
        (d => d.StartsWith("Must be a multiple of ", StringComparison.Ordinal), "multiple_of"),
        (d => d.StartsWith("Array must have at least ", StringComparison.Ordinal), "array_min_items"),
        (d => d.StartsWith("Array must have at most ", StringComparison.Ordinal), "array_max_items"),
        (d => d.Contains(" must be unique", StringComparison.Ordinal), "unique"),
        (d => d.StartsWith("Must have at least ", StringComparison.Ordinal), "array_min_properties"),
        (d => d.StartsWith("Must have at most ", StringComparison.Ordinal), "array_max_properties"),
        (d => d.StartsWith("Additional property ", StringComparison.Ordinal), "additional_property_not_allowed"),
        (d => d == "Must validate at least one schema (anyOf)", "number_any_of"),
        (d => d == "Must validate one and only one schema (oneOf)", "number_one_of"),
        (d => d == "Must validate all the schemas (allOf)", "number_all_of"),
        (d => d == "Must not validate the schema (not)", "number_not"),
        (d => d.StartsWith("Must validate \"then\"", StringComparison.Ordinal), "condition_then"),
        (d => d.StartsWith("Must validate \"else\"", StringComparison.Ordinal), "condition_else"),
        (d => d.StartsWith("Has a dependency on ", StringComparison.Ordinal), "missing_dependency"),
        (d => d == "No additional items allowed on array", "array_no_additional_items"),
        (d => d == "At least one of the items must match", "contains"),
        (d => d.StartsWith("Property \"", StringComparison.Ordinal), "invalid_property_pattern"),
        (d => d.StartsWith("Property name of ", StringComparison.Ordinal), "invalid_property_name"),
        (d => d == "False always fails validation", "false"),
    ];

    /// <summary>O tipo de erro oficial da descrição, ou <c>desconhecido: descrição</c>.</summary>
    public static string Tipo(string descricao)
    {
        ArgumentNullException.ThrowIfNull(descricao);
        foreach (var (bate, tipo) in Modelos)
        {
            if (bate(descricao))
            {
                return tipo;
            }
        }

        return $"{Desconhecido}: {descricao}";
    }
}
