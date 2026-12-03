namespace Mqd.Dominio.Validacao;

/// <summary>
/// Campo do erro como no oficial (RN22, conferido pelo corpus de paridade da spec 011): com <c>data</c> no caminho,
/// sem os índices de lista; em <c>required</c> e em <c>additionalProperties</c>, o caminho do objeto pai, sem o nome
/// do campo ausente ou a mais; na raiz, <c>(root)</c>.
/// </summary>
public static class CaminhoNormalizado
{
    /// <summary>O campo que o cliente oficial dá a um erro na raiz do corpo.</summary>
    public const string Raiz = "(root)";

    /// <summary>Os segmentos de um ponteiro JSON, já sem os escapes <c>~1</c> e <c>~0</c>.</summary>
    public static IReadOnlyList<string> Segmentos(string ponteiro)
    {
        ArgumentNullException.ThrowIfNull(ponteiro);
        return ponteiro.Length == 0
            ? []
            : ponteiro[1..].Split('/').Select(s => s.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal)).ToList();
    }

    /// <summary>O campo normalizado de um ponteiro da instância.</summary>
    public static string De(string ponteiro)
    {
        var segmentos = Segmentos(ponteiro).ToList();
        if (segmentos.Count == 0)
        {
            return Raiz;
        }

        if (segmentos.Contains("data", StringComparer.Ordinal))
        {
            segmentos.RemoveAll(EIndice);
        }

        return string.Join('.', segmentos);
    }

    /// <summary>
    /// O campo de uma falha: em <c>additionalProperties</c>, o ponteiro aponta o campo a mais, e o campo é o do pai;
    /// em <c>required</c>, o ponteiro já é o do pai.
    /// </summary>
    public static string Campo(FalhaDeSchema falha)
    {
        ArgumentNullException.ThrowIfNull(falha);
        var ponteiro = falha.PalavraChave == "additionalProperties" && falha.CaminhoDaInstancia.LastIndexOf('/') is var barra and >= 0
            ? falha.CaminhoDaInstancia[..barra]
            : falha.CaminhoDaInstancia;
        return De(ponteiro);
    }

    /// <summary>O ponteiro de exemplo, com o campo ausente no fim quando houver.</summary>
    public static string Exemplo(string ponteiro, string? campoAusente = null)
    {
        ArgumentNullException.ThrowIfNull(ponteiro);
        return campoAusente is null ? ponteiro : $"{ponteiro}/{campoAusente.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal)}";
    }

    private static bool EIndice(string segmento) => segmento.Length > 0 && segmento.All(char.IsAsciiDigit);
}
