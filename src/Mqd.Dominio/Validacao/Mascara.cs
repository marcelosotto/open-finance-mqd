using System.Collections.Frozen;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mqd.Dominio.Validacao;

/// <summary>Atributos mascarados: <c>companyCnpj</c> sempre, mais a lista configurável (RN40, RN81).</summary>
public sealed class ConfiguracaoDaMascara
{
    public const string CompanyCnpj = "companyCnpj";

    /// <summary>A lista padrão de RN40.</summary>
    public static ConfiguracaoDaMascara Padrao { get; } = new(
    [
        CompanyCnpj, "cpfNumber", "cnpjNumber", "documentNumber", "partieCnpjCpf", "civilName", "socialName", "email", "phoneNumber", "transactionName",
    ]);

    /// <exception cref="ArgumentException">Lista sem <c>companyCnpj</c>, que não sai da máscara.</exception>
    public ConfiguracaoDaMascara(IEnumerable<string> atributos)
    {
        ArgumentNullException.ThrowIfNull(atributos);
        Atributos = atributos.ToFrozenSet(StringComparer.Ordinal);
        if (!Atributos.Contains(CompanyCnpj))
        {
            throw new ArgumentException("companyCnpj não sai da máscara (RN40, RN81).", nameof(atributos));
        }
    }

    public FrozenSet<string> Atributos { get; }
}

/// <summary>
/// Máscara do oficial (RN41): texto com o primeiro e o último caractere e o resto em <c>*</c>,
/// número <c>0</c> e booleano <c>false</c>. Aplicada antes de qualquer gravação (RN42, ADR-006).
/// </summary>
public sealed class Mascarador(ConfiguracaoDaMascara configuracao)
{
    /// <summary>Tamanho máximo do valor de exemplo de um objeto ou lista.</summary>
    public const int TamanhoMaximoDoExemplo = 200;

    private static readonly JsonSerializerOptions Compacto = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public bool DeveMascarar(string atributo) => configuracao.Atributos.Contains(atributo);

    /// <summary>Texto mascarado; com até 2 caracteres, tudo vira <c>*</c>, para não sobrar o valor inteiro.</summary>
    public static string MascararTexto(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        return texto.Length <= 2 ? new string('*', texto.Length) : string.Concat(texto.AsSpan(0, 1), new string('*', texto.Length - 2), texto.AsSpan(texto.Length - 1));
    }

    /// <summary>A regra da máscara aplicada a um valor inteiro, em JSON (RN41).</summary>
    public static string Mascarar(JsonElement valor) => Texto(MascararTudo(valor));

    /// <summary>O valor de um atributo, mascarado se o atributo estiver na lista; em JSON.</summary>
    public string MascararValor(string atributo, JsonElement valor) =>
        Texto(DeveMascarar(atributo) ? MascararTudo(valor) : MascararPayload(valor));

    /// <summary>O corpo com os atributos da lista mascarados, no mesmo formato.</summary>
    public JsonNode? MascararPayload(JsonElement corpo) => corpo.ValueKind switch
    {
        JsonValueKind.Object => new JsonObject(corpo.EnumerateObject().Select(p =>
            KeyValuePair.Create(p.Name, DeveMascarar(p.Name) ? MascararTudo(p.Value) : MascararPayload(p.Value)))),
        JsonValueKind.Array => new JsonArray(corpo.EnumerateArray().Select(MascararPayload).ToArray()),
        _ => JsonValue.Create(corpo),
    };

    /// <summary>O payload mascarado em JSON compacto.</summary>
    public string MascararPayloadEmTexto(JsonElement corpo) => Texto(MascararPayload(corpo));

    /// <summary>
    /// O valor de exemplo de um erro: mascarado inteiro se algum segmento do caminho for atributo da lista,
    /// texto sem aspas e objeto ou lista em JSON compacto, cortado em <see cref="TamanhoMaximoDoExemplo"/>.
    /// </summary>
    public string ValorDeExemplo(string ponteiro, JsonElement? valor)
    {
        if (valor is not { } elemento)
        {
            return "";
        }

        var mascararTudo = CaminhoNormalizado.Segmentos(ponteiro).Any(DeveMascarar);
        var no = mascararTudo ? MascararTudo(elemento) : MascararPayload(elemento);
        var texto = no is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : Texto(no);
        return texto.Length <= TamanhoMaximoDoExemplo ? texto : string.Concat(texto.AsSpan(0, TamanhoMaximoDoExemplo), "…");
    }

    private static JsonNode? MascararTudo(JsonElement valor) => valor.ValueKind switch
    {
        JsonValueKind.String => JsonValue.Create(MascararTexto(valor.GetString()!)),
        JsonValueKind.Number => JsonValue.Create(0),
        JsonValueKind.True or JsonValueKind.False => JsonValue.Create(false),
        JsonValueKind.Object => new JsonObject(valor.EnumerateObject().Select(p => KeyValuePair.Create(p.Name, MascararTudo(p.Value)))),
        JsonValueKind.Array => new JsonArray(valor.EnumerateArray().Select(MascararTudo).ToArray()),
        _ => null,
    };

    private static string Texto(JsonNode? no) => no is null ? "null" : no.ToJsonString(Compacto);
}
