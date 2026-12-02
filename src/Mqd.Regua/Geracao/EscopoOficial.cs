using System.Text.Json;

namespace Mqd.Regua.Geracao;

/// <summary>Endpoint tirado do escopo oficial, com o motivo.</summary>
internal sealed record ForaDoEscopo(string Endpoint, string VersaoApi, string Motivo);

/// <summary>Tabela de endpoints validados pelo MQD oficial (RN07, F12), em <c>config/escopo-oficial.json</c>.</summary>
internal sealed record EscopoOficial(string Fonte, string CapturadoEm, IReadOnlyList<string> Familias, IReadOnlyList<ForaDoEscopo> ForaDoEscopo)
{
    private static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web);

    public static EscopoOficial Ler(string json) =>
        JsonSerializer.Deserialize<EscopoOficial>(json, Opcoes) ?? throw new JsonException("escopo oficial vazio.");

    public bool NoEscopo(string family, string endpoint, string versaoApi) =>
        Familias.Contains(family, StringComparer.Ordinal)
        && !ForaDoEscopo.Any(f => string.Equals(f.Endpoint, endpoint, StringComparison.Ordinal)
            && string.Equals(f.VersaoApi, versaoApi, StringComparison.Ordinal));
}
