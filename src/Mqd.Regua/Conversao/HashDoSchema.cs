using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mqd.Dominio.Regua;

namespace Mqd.Regua.Conversao;

/// <summary>Hash estável dos schemas e da régua (RN05, research R4).</summary>
public static class HashDoSchema
{
    private static readonly JsonSerializerOptions Compacto = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Cópia com as chaves dos objetos em ordem ordinal, em toda a árvore.</summary>
    public static JsonNode? Ordenar(JsonNode? no) => no switch
    {
        JsonObject objeto => new JsonObject(objeto
            .OrderBy(par => par.Key, StringComparer.Ordinal)
            .Select(par => KeyValuePair.Create(par.Key, Ordenar(par.Value)))),
        JsonArray lista => new JsonArray(lista.Select(Ordenar).ToArray()),
        null => null,
        _ => no.DeepClone(),
    };

    /// <summary>Forma canônica: chaves ordenadas e sem espaços.</summary>
    public static string Canonico(JsonNode no) => Ordenar(no)!.ToJsonString(Compacto);

    /// <summary>Os 8 primeiros hexadecimais do SHA-256 da forma canônica.</summary>
    public static string Calcular(JsonNode schema) => Curto(Canonico(schema));

    /// <summary>Identificador da régua: hash da lista ordenada de <c>endpoint|versaoApi|schemaHash</c>.</summary>
    public static string IdDaRegua(IEnumerable<SchemaDeEndpoint> schemas) =>
        Curto(string.Join('\n', schemas
            .Select(s => $"{s.Endpoint.Valor}|{s.VersaoApi}|{s.SchemaHash}")
            .Order(StringComparer.Ordinal)));

    private static string Curto(string texto) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texto)))[..8];
}
