namespace Mqd.Dominio.Validacao;

/// <summary>
/// Campo do erro como no oficial (RN22): com <c>data</c> no caminho, sem os índices de lista; em
/// <c>required</c>, com o nome do campo ausente no fim do caminho do pai.
/// </summary>
public static class CaminhoNormalizado
{
    /// <summary>Os segmentos de um ponteiro JSON, já sem os escapes <c>~1</c> e <c>~0</c>.</summary>
    public static IReadOnlyList<string> Segmentos(string ponteiro)
    {
        ArgumentNullException.ThrowIfNull(ponteiro);
        return ponteiro.Length == 0
            ? []
            : ponteiro[1..].Split('/').Select(s => s.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal)).ToList();
    }

    /// <summary>O campo normalizado de um ponteiro da instância.</summary>
    public static string De(string ponteiro, string? campoAusente = null)
    {
        var segmentos = Segmentos(ponteiro).ToList();
        if (campoAusente is not null)
        {
            segmentos.Add(campoAusente);
        }

        if (segmentos.Contains("data", StringComparer.Ordinal))
        {
            segmentos.RemoveAll(EIndice);
        }

        return string.Join('.', segmentos);
    }

    /// <summary>O ponteiro de exemplo, com o campo ausente no fim quando houver.</summary>
    public static string Exemplo(string ponteiro, string? campoAusente = null)
    {
        ArgumentNullException.ThrowIfNull(ponteiro);
        return campoAusente is null ? ponteiro : $"{ponteiro}/{campoAusente.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal)}";
    }

    private static bool EIndice(string segmento) => segmento.Length > 0 && segmento.All(char.IsAsciiDigit);
}
