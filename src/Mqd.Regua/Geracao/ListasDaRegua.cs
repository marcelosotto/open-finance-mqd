using System.Text.Json;
using Mqd.Dominio.Regua;

namespace Mqd.Regua.Geracao;

/// <summary>Exemplo que não passa na régua, com o motivo (research R6).</summary>
internal sealed record ExcecaoDeExemplo(string Endpoint, string VersaoApi, string Motivo);

/// <summary>Listas versionadas em <c>config/</c>.</summary>
internal static class ListasDaRegua
{
    private static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web);

    public static IReadOnlyList<AvisoDeConversao> AvisosAceitos(string json) =>
        JsonSerializer.Deserialize<List<AvisoDeConversao>>(json, Opcoes) ?? [];

    public static IReadOnlyList<ExcecaoDeExemplo> ExcecoesDeExemplo(string json) =>
        JsonSerializer.Deserialize<List<ExcecaoDeExemplo>>(json, Opcoes) ?? [];
}
