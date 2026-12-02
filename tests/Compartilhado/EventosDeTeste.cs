using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;

namespace Mqd.Testes;

/// <summary>Eventos do contrato de envio 0.5.0 do Coletor, como a biblioteca de captura serializa.</summary>
internal static class EventosDeTeste
{
    public const string Transacoes = "/open-banking/accounts/v2/accounts/{accountId}/transactions";
    public const string Token = "token-de-teste";
    public const string BancoBeta = "bbbbbbbb-2222-4222-8222-222222222222";
    public const string Receptora = "aaaaaaaa-1111-4111-8111-111111111111";

    public static JsonObject Resposta(JsonNode? corpo = null, string? fapiInteractionId = null, string role = "CLIENT", string endpoint = Transacoes)
    {
        corpo ??= ExemplosDaRegua.De(endpoint);
        var texto = corpo.ToJsonString();
        fapiInteractionId ??= Guid.NewGuid().ToString();
        return new JsonObject
        {
            ["eventId"] = Guid.NewGuid().ToString(),
            ["eventType"] = "resposta.capturada",
            ["schemaVersion"] = "0.5.0",
            ["source"] = "coleta",
            ["environment"] = "local",
            ["producer"] = "coletor/0.2.0/teste",
            ["producedAt"] = "2026-12-02T10:00:00.123Z",
            ["role"] = role,
            ["fapiInteractionId"] = fapiInteractionId,
            ["receivedFapiInteractionId"] = fapiInteractionId,
            ["correlationId"] = "c-1",
            ["clientOrgId"] = Receptora,
            ["serverOrgId"] = BancoBeta,
            ["endpoint"] = endpoint,
            ["apiVersion"] = endpoint.Split('/')[3],
            ["family"] = "accounts",
            ["frequencyClass"] = "alta",
            ["httpMethod"] = "GET",
            ["statusCode"] = 200,
            ["timestamp"] = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture),
            ["query"] = "page=1&page-size=25",
            ["consentId"] = "urn:banco-beta:consentimento-1",
            ["documentHash"] = new string('a', 64),
            ["hmacKeyVersion"] = "local-1",
            ["page"] = 1,
            ["body"] = corpo.DeepClone(),
            ["bodyBytes"] = Encoding.UTF8.GetByteCount(texto),
        };
    }

    public static JsonObject Paginacao() => new()
    {
        ["eventId"] = Guid.NewGuid().ToString(),
        ["eventType"] = "paginacao.concluida",
        ["schemaVersion"] = "0.5.0",
        ["source"] = "coleta",
        ["environment"] = "local",
        ["producer"] = "coletor/0.2.0/teste",
        ["producedAt"] = "2026-12-02T10:00:00.123Z",
        ["correlationId"] = "c-1",
        ["role"] = "CLIENT",
        ["serverOrgId"] = BancoBeta,
        ["endpoint"] = Transacoes,
        ["apiVersion"] = "v2",
        ["family"] = "accounts",
        ["firstFapiInteractionId"] = Guid.NewGuid().ToString(),
        ["pages"] = new JsonArray(new JsonObject { ["page"] = 1, ["fapiInteractionId"] = Guid.NewGuid().ToString(), ["records"] = 1, ["totalRecordsDeclared"] = 1, ["totalPagesDeclared"] = 1, ["recordIds"] = new JsonArray("t-1") }),
    };

    /// <summary>O corpo de transações com o <c>amount</c> fora do pattern.</summary>
    public static JsonNode CorpoComAmountInvalido()
    {
        var corpo = ExemplosDaRegua.De(Transacoes);
        corpo["data"]![0]!["transactionAmount"]!["amount"] = "1500.5";
        return corpo;
    }

    public static HttpContent Lote(params JsonNode[] eventos)
    {
        var bytes = Encoding.UTF8.GetBytes(new JsonArray(eventos.Select(e => e.DeepClone()).ToArray()).ToJsonString());
        using var memoria = new MemoryStream();
        using (var gzip = new GZipStream(memoria, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(bytes);
        }

        var conteudo = new ByteArrayContent(memoria.ToArray());
        conteudo.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        conteudo.Headers.ContentEncoding.Add("gzip");
        return conteudo;
    }
}
