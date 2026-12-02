using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Mqd.Dominio.Ingestao;

/// <summary>Os tipos de evento que o ingestor do Validador MQD recebe (RN10).</summary>
public static class TiposDeEvento
{
    public const string RespostaCapturada = "resposta.capturada";
    public const string PaginacaoConcluida = "paginacao.concluida";

    public static readonly FrozenSet<string> Todos = new[] { RespostaCapturada, PaginacaoConcluida }.ToFrozenSet(StringComparer.Ordinal);
}

/// <summary>
/// Conferência do envelope no recebimento (RN11, RN12, RN17), pelo contrato de envio 0.5.0 do Coletor: campos
/// obrigatórios e tipos, <c>GET</c> 2XX, nenhum documento em claro fora do corpo e a versão do contrato. O corpo nunca
/// é conferido: um corpo fora do schema é o dado que o MQD mede. Campo desconhecido é aceito e ignorado.
/// </summary>
public static partial class ConferenciaDoEnvelope
{
    /// <summary>Nomes de documento em claro que não podem vir fora do corpo (RN17).</summary>
    public static readonly FrozenSet<string> CamposDeDocumento = new[]
    {
        "cpf", "cnpj", "cpfNumber", "cnpjNumber", "documentNumber", "document", "documento", "accountNumber", "conta",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private enum Tipo
    {
        Texto,
        TextoNaoVazio,
        Uuid,
        UuidOuVazio,
        Instante,
        Hash,
        Inteiro,
        InteiroOuNulo,
        Lista,
    }

    private static readonly (string Campo, Tipo Tipo)[] Envelope =
    [
        ("eventId", Tipo.Uuid), ("eventType", Tipo.TextoNaoVazio), ("schemaVersion", Tipo.TextoNaoVazio), ("source", Tipo.TextoNaoVazio),
        ("environment", Tipo.TextoNaoVazio), ("producer", Tipo.TextoNaoVazio), ("producedAt", Tipo.Instante),
    ];

    private static readonly (string Campo, Tipo Tipo)[] Resposta =
    [
        ("role", Tipo.TextoNaoVazio), ("fapiInteractionId", Tipo.Uuid), ("receivedFapiInteractionId", Tipo.UuidOuVazio),
        ("clientOrgId", Tipo.Uuid), ("serverOrgId", Tipo.Uuid), ("endpoint", Tipo.Texto), ("apiVersion", Tipo.Texto),
        ("family", Tipo.Texto), ("frequencyClass", Tipo.Texto), ("httpMethod", Tipo.TextoNaoVazio), ("statusCode", Tipo.InteiroOuNulo),
        ("timestamp", Tipo.Instante), ("query", Tipo.Texto), ("page", Tipo.Inteiro), ("bodyBytes", Tipo.Inteiro),
    ];

    private static readonly (string Campo, Tipo Tipo)[] Paginacao =
    [
        ("correlationId", Tipo.TextoNaoVazio), ("role", Tipo.TextoNaoVazio), ("serverOrgId", Tipo.Uuid), ("endpoint", Tipo.Texto),
        ("apiVersion", Tipo.Texto), ("family", Tipo.Texto), ("firstFapiInteractionId", Tipo.Uuid), ("pages", Tipo.Lista),
    ];

    private static readonly (string Campo, Tipo Tipo)[] Opcionais =
    [
        ("correlationId", Tipo.Texto), ("consentId", Tipo.Texto), ("resourceId", Tipo.Texto), ("documentHash", Tipo.Hash),
        ("accountHash", Tipo.Hash), ("hmacKeyVersion", Tipo.Texto), ("bodySkipReason", Tipo.Texto),
    ];

    private static readonly FrozenSet<string> Fontes = new[] { "trafego", "coleta", "carga" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>A MAJOR e a MINOR mínima aceitas: o contrato 0.5 e as MINOR seguintes.</summary>
    public const int MinorMinima = 5;

    /// <summary>O motivo da recusa, ou nulo quando o evento é aceito.</summary>
    public static string? Conferir(JsonElement evento, string eventTypeDaRota)
    {
        if (evento.ValueKind != JsonValueKind.Object)
        {
            return "evento não é objeto";
        }

        foreach (var campo in evento.EnumerateObject())
        {
            if (CamposDeDocumento.Contains(campo.Name))
            {
                return "campo fora do contrato";
            }
        }

        if (Primeira(evento, Envelope) is { } falhaDoEnvelope)
        {
            return falhaDoEnvelope;
        }

        var eventType = evento.GetProperty("eventType").GetString()!;
        if (eventType != eventTypeDaRota)
        {
            return "eventType diferente da rota";
        }

        if (!VersaoAceita(evento.GetProperty("schemaVersion").GetString()!))
        {
            return "versão do contrato não suportada";
        }

        if (!Fontes.Contains(evento.GetProperty("source").GetString()!))
        {
            return "source inválido";
        }

        return eventType == TiposDeEvento.RespostaCapturada ? ConferirResposta(evento) : ConferirPaginacao(evento);
    }

    private static string? ConferirResposta(JsonElement evento)
    {
        if ((Primeira(evento, Resposta) ?? Primeira(evento, Opcionais, obrigatorio: false)) is { } falha)
        {
            return falha;
        }

        if (Role(evento) is { } role)
        {
            return role;
        }

        if (evento.GetProperty("httpMethod").GetString() != "GET")
        {
            return "método fora de GET";
        }

        if (evento.GetProperty("statusCode") is not { ValueKind: JsonValueKind.Number } status || status.GetInt32() is < 200 or > 299)
        {
            return "status fora de 2XX";
        }

        if (evento.GetProperty("page").GetInt64() < 1 || evento.GetProperty("bodyBytes").GetInt64() < 0)
        {
            return "page ou bodyBytes inválido";
        }

        var semCorpo = evento.TryGetProperty("bodySkipReason", out var motivo) && motivo.GetString() == "corpo_grande_demais";
        if (!semCorpo && !evento.TryGetProperty("body", out _))
        {
            return "body ausente";
        }

        var temPseudonimo = Preenchido(evento, "documentHash") || Preenchido(evento, "accountHash");
        return temPseudonimo && !Preenchido(evento, "hmacKeyVersion") ? "hmacKeyVersion ausente" : null;
    }

    private static string? ConferirPaginacao(JsonElement evento)
    {
        if (Primeira(evento, Paginacao) is { } falha)
        {
            return falha;
        }

        if (evento.GetProperty("role").GetString() != "CLIENT")
        {
            return "role inválido";
        }

        return evento.GetProperty("pages").GetArrayLength() == 0 ? "pages vazio" : null;
    }

    private static string? Role(JsonElement evento) =>
        evento.GetProperty("role").GetString() is "CLIENT" or "SERVER" ? null : "role inválido";

    private static bool Preenchido(JsonElement evento, string campo) =>
        evento.TryGetProperty(campo, out var valor) && valor.ValueKind == JsonValueKind.String && valor.GetString()!.Length > 0;

    private static bool VersaoAceita(string versao)
    {
        var partes = PadraoDaVersao().Match(versao);
        return partes.Success
            && partes.Groups[1].Value == "0"
            && int.Parse(partes.Groups[2].Value, CultureInfo.InvariantCulture) >= MinorMinima;
    }

    private static string? Primeira(JsonElement evento, (string Campo, Tipo Tipo)[] campos, bool obrigatorio = true)
    {
        foreach (var (campo, tipo) in campos)
        {
            var ausente = !evento.TryGetProperty(campo, out var valor) || (!obrigatorio && valor.ValueKind == JsonValueKind.Null);
            if (ausente && obrigatorio)
            {
                return $"{campo} ausente";
            }

            if (!ausente && !Valido(valor, tipo))
            {
                return $"{campo} inválido";
            }
        }

        return null;
    }

    private static bool Valido(JsonElement valor, Tipo tipo) => tipo switch
    {
        Tipo.Texto => valor.ValueKind == JsonValueKind.String,
        Tipo.TextoNaoVazio => valor.ValueKind == JsonValueKind.String && valor.GetString()!.Length > 0,
        Tipo.Uuid => valor.ValueKind == JsonValueKind.String && PadraoDoUuid().IsMatch(valor.GetString()!),
        Tipo.UuidOuVazio => valor.ValueKind == JsonValueKind.String && (valor.GetString()!.Length == 0 || PadraoDoUuid().IsMatch(valor.GetString()!)),
        Tipo.Instante => valor.ValueKind == JsonValueKind.String && PadraoDoInstante().IsMatch(valor.GetString()!),
        Tipo.Hash => valor.ValueKind == JsonValueKind.String && PadraoDoHash().IsMatch(valor.GetString()!),
        Tipo.Inteiro => valor.ValueKind == JsonValueKind.Number && valor.TryGetInt64(out _),
        Tipo.InteiroOuNulo => valor.ValueKind == JsonValueKind.Null || (valor.ValueKind == JsonValueKind.Number && valor.TryGetInt32(out _)),
        _ => valor.ValueKind == JsonValueKind.Array,
    };

    [GeneratedRegex("^([0-9]+)\\.([0-9]+)\\.[0-9]+$")]
    private static partial Regex PadraoDaVersao();

    [GeneratedRegex("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$")]
    private static partial Regex PadraoDoUuid();

    [GeneratedRegex("^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}\\.[0-9]{3}Z$")]
    private static partial Regex PadraoDoInstante();

    [GeneratedRegex("^([0-9a-f]{64})?$")]
    private static partial Regex PadraoDoHash();
}

/// <summary>Chave de partição no log: papel × contraparte × endpoint, para o worker escalar por partição (ADR-003).</summary>
public static class ChaveDaParticao
{
    public static string De(JsonElement evento)
    {
        var role = Texto(evento, "role");
        var contraparte = role == "SERVER" ? Texto(evento, "clientOrgId") : Texto(evento, "serverOrgId");
        return $"{role}|{contraparte}|{Texto(evento, "endpoint")}";
    }

    private static string Texto(JsonElement evento, string campo) =>
        evento.TryGetProperty(campo, out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString()! : "";
}
