using System.Globalization;
using System.Text.Json;
using Mqd.Dominio.Validacao;

namespace Mqd.Dominio.Regras;

/// <summary>Uma regra além do MQD oficial, com origem própria (ADR-005): nunca entra no IC (RN32).</summary>
public interface IRegraDaResposta
{
    OrigemDaRegra Origem { get; }

    IEnumerable<ErroDeQualidade> Avaliar(RespostaCapturada resposta, JsonElement corpo);
}

/// <summary>
/// RN30: um <c>x-fapi-interaction-id</c> ausente na resposta, ou diferente do enviado, é erro de origem <c>header</c>.
/// No <c>SERVER</c>, o recebido vazio quer dizer que a instituição gerou o valor e não é erro.
/// </summary>
public sealed class RegraInteractionId : IRegraDaResposta
{
    public const string Campo = "x-fapi-interaction-id";
    public const string Ausente = "interaction_id_ausente";
    public const string Divergente = "interaction_id_divergente";

    public OrigemDaRegra Origem => OrigemDaRegra.Header;

    public IEnumerable<ErroDeQualidade> Avaliar(RespostaCapturada resposta, JsonElement corpo)
    {
        ArgumentNullException.ThrowIfNull(resposta);
        var enviado = resposta.FapiInteractionId;
        var recebido = resposta.ReceivedFapiInteractionId;
        if (recebido.Length == 0)
        {
            return resposta.Role == Role.Server ? [] : [Erro(Ausente, "", enviado)];
        }

        return string.Equals(recebido, enviado, StringComparison.OrdinalIgnoreCase) ? [] : [Erro(Divergente, recebido, enviado)];
    }

    private ErroDeQualidade Erro(string tipo, string valor, string esperado) =>
        new(Origem, Campo, tipo, Campo, 1, "header:x-fapi-interaction-id", valor, esperado);
}

/// <summary>
/// RN31: um registro de <c>data[]</c> com data fora da janela pedida na query é erro de origem <c>business</c>. Os
/// pares são <c>fromBookingDate</c>/<c>toBookingDate</c>, <c>fromTransactionDate</c>/<c>toTransactionDate</c> e
/// <c>fromDueDate</c>/<c>toDueDate</c>. Data-hora em UTC é comparada no dia de Brasília.
/// </summary>
public sealed class RegraJanelaDeDatas : IRegraDaResposta
{
    public const string Tipo = "fora_da_janela";

    /// <summary>Brasília não tem horário de verão desde 2019.</summary>
    public static readonly TimeSpan Brasilia = TimeSpan.FromHours(-3);

    private static readonly (string De, string Ate, string[] Campos)[] Pares =
    [
        ("fromBookingDate", "toBookingDate", ["transactionDateTime", "bookingDate"]),
        ("fromTransactionDate", "toTransactionDate", ["transactionDateTime", "transactionDate"]),
        ("fromDueDate", "toDueDate", ["dueDate"]),
    ];

    public OrigemDaRegra Origem => OrigemDaRegra.Business;

    public IEnumerable<ErroDeQualidade> Avaliar(RespostaCapturada resposta, JsonElement corpo)
    {
        ArgumentNullException.ThrowIfNull(resposta);
        var query = Query(resposta.Query);
        if (corpo.ValueKind != JsonValueKind.Object || !corpo.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var erros = new List<ErroDeQualidade>();
        foreach (var (nomeDe, nomeAte, campos) in Pares)
        {
            var de = Data(query.GetValueOrDefault(nomeDe));
            var ate = Data(query.GetValueOrDefault(nomeAte));
            if (de is null && ate is null)
            {
                continue;
            }

            var esperado = $"de {de?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "…"} a {ate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "…"}";
            var indice = 0;
            foreach (var registro in data.EnumerateArray())
            {
                if (registro.ValueKind == JsonValueKind.Object
                    && campos.FirstOrDefault(c => registro.TryGetProperty(c, out var v) && v.ValueKind == JsonValueKind.String) is { } campo
                    && DiaEmBrasilia(registro.GetProperty(campo).GetString()!) is { } dia
                    && (dia < de || dia > ate))
                {
                    Acrescentar(erros, campo, indice, registro.GetProperty(campo).GetString()!, esperado);
                }

                indice++;
            }
        }

        return erros;
    }

    /// <summary>O dia de Brasília de uma data (<c>2026-11-10</c>) ou data-hora (<c>2026-11-11T02:30:00.000Z</c>).</summary>
    public static DateOnly? DiaEmBrasilia(string valor)
    {
        ArgumentNullException.ThrowIfNull(valor);
        if (valor.Length == 10)
        {
            return Data(valor);
        }

        return DateTimeOffset.TryParse(valor, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var instante)
            ? DateOnly.FromDateTime(instante.ToOffset(Brasilia).DateTime)
            : null;
    }

    private static void Acrescentar(List<ErroDeQualidade> erros, string campo, int indice, string valor, string esperado)
    {
        var nome = $"data.{campo}";
        var posicao = erros.FindIndex(e => e.Campo == nome);
        if (posicao >= 0)
        {
            erros[posicao] = erros[posicao] with { Ocorrencias = erros[posicao].Ocorrencias + 1 };
            return;
        }

        erros.Add(new ErroDeQualidade(OrigemDaRegra.Business, nome, Tipo, "janela", 1, $"/data/{indice}/{campo}", valor, esperado));
    }

    private static DateOnly? Data(string? texto) =>
        DateOnly.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data) ? data : null;

    private static Dictionary<string, string> Query(string query)
    {
        var pares = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var par in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var partes = par.Split('=', 2);
            pares.TryAdd(Uri.UnescapeDataString(partes[0]), partes.Length > 1 ? Uri.UnescapeDataString(partes[1]) : "");
        }

        return pares;
    }
}
