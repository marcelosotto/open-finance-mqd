using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Mqd.Dominio.Ingestao;

namespace Mqd.Servico.Ingestor;

/// <summary>Uma recusa por posição, no formato que a biblioteca de captura lê (contrato de envio 0.5.0).</summary>
public sealed record Recusa(int Index, string Reason);

/// <summary>A resposta do ingestor: <c>{"rejected": [...]}</c> ou <c>{"rejected": null}</c>.</summary>
public sealed record RespostaDoIngestor(IReadOnlyList<Recusa>? Rejected);

/// <summary>
/// <c>POST /ingestao/v1/{eventType}</c> (UC01, ADR-003): autentica o produtor, aplica a taxa dele (429), confere só o
/// envelope de cada evento, grava os aceitos no tópico do tipo e um registro de metadados por evento no log de ingestão,
/// e responde 202 depois da confirmação dos dois, com as recusas por posição.
/// </summary>
public static class RotasDoIngestor
{
    public const int MaxEventos = 5_000;

    /// <summary>5 MB de eventos, com folga para os separadores do array.</summary>
    public const int MaxBytes = 5 * 1024 * 1024 + 256 * 1024;

    public const string MotivoDoCorpoGrande = "corpo grande demais para o log";

    public static void Mapear(IEndpointRouteBuilder rotas)
    {
        rotas.MapGet("/saude", () => Results.Ok(new { estado = "vivo", destino = "mqd" }));
        rotas.MapPost("/ingestao/v1/{eventType}", Receber);
    }

    private static async Task<IResult> Receber(string eventType, HttpContext contexto, OpcoesDoMqd opcoes, ILogDeEventos log, LimiteDeTaxa taxa, TimeProvider tempo)
    {
        if (Problemas.Produtor(contexto.Request, opcoes.Ingestor.ProdutoresOuPadrao(opcoes.TokenDeServico)) is not { } produtor)
        {
            return Problemas.Criar(contexto, StatusCodes.Status401Unauthorized, "sem-credencial", "Sem credencial");
        }

        if (!TiposDeEvento.Todos.Contains(eventType))
        {
            return Problemas.Criar(contexto, StatusCodes.Status404NotFound, "tipo-desconhecido", "Tipo de evento desconhecido");
        }

        var bytes = await Ler(contexto.Request, contexto.RequestAborted).ConfigureAwait(false);
        if (bytes is null)
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "lote-invalido", "Lote que não é gzip válido");
        }

        if (bytes.Length > MaxBytes)
        {
            return Problemas.Criar(contexto, StatusCodes.Status413PayloadTooLarge, "lote-grande", "Lote acima de 5 MB");
        }

        JsonDocument documento;
        try
        {
            documento = JsonDocument.Parse(bytes);
        }
        catch (JsonException)
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "lote-invalido", "Lote que não é JSON");
        }

        using (documento)
        {
            var lote = documento.RootElement;
            if (lote.ValueKind != JsonValueKind.Array || lote.GetArrayLength() == 0)
            {
                return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "lote-invalido", "O lote é um array com ao menos um evento");
            }

            if (lote.GetArrayLength() > MaxEventos)
            {
                return Problemas.Criar(contexto, StatusCodes.Status413PayloadTooLarge, "lote-grande", "Lote acima de 5.000 eventos");
            }

            if (taxa.Consumir(produtor, lote.GetArrayLength()) is { } espera)
            {
                contexto.Response.Headers.RetryAfter = espera.ToString(CultureInfo.InvariantCulture);
                return Problemas.Criar(contexto, StatusCodes.Status429TooManyRequests, "taxa-excedida", "Taxa do produtor excedida", "Nenhum evento foi aceito; tente de novo depois do Retry-After.");
            }

            var recebidoEm = tempo.GetUtcNow();
            var loteId = Guid.NewGuid().ToString();
            var recusas = new List<Recusa>();
            var aceitos = new List<EventoParaOLog>();
            var posicao = 0;
            foreach (var evento in lote.EnumerateArray())
            {
                if (ConferenciaDoEnvelope.Conferir(evento, eventType) is { } motivo)
                {
                    recusas.Add(new Recusa(posicao, motivo));
                }
                else
                {
                    aceitos.Add(new EventoParaOLog(posicao, ChaveDaParticao.De(evento), Encoding.UTF8.GetBytes(evento.GetRawText())));
                }

                posicao++;
            }

            try
            {
                if (aceitos.Count > 0)
                {
                    var grandes = await log.Gravar(opcoes.Kafka.Topico(eventType), aceitos, contexto.RequestAborted).ConfigureAwait(false);
                    recusas.AddRange(grandes.Select(p => new Recusa(p, MotivoDoCorpoGrande)));
                }

                var registros = Registros(lote, eventType, produtor, loteId, recebidoEm, recusas);
                await log.Gravar(opcoes.Kafka.TopicoDoLogDeIngestao, registros, contexto.RequestAborted).ConfigureAwait(false);
            }
            catch (LogIndisponivelException)
            {
                contexto.Response.Headers.RetryAfter = "5";
                return Problemas.Criar(contexto, StatusCodes.Status503ServiceUnavailable, "log-indisponivel", "Log indisponível", "Nenhum evento foi aceito; tente de novo.");
            }

            return Results.Json(new RespostaDoIngestor(recusas.Count == 0 ? null : recusas.OrderBy(r => r.Index).ToList()), statusCode: StatusCodes.Status202Accepted);
        }
    }

    /// <summary>Um registro de metadados por evento recebido, no formato da tabela <c>log_ingestao</c>, sem o corpo (RN44).</summary>
    private static List<EventoParaOLog> Registros(JsonElement lote, string eventType, string produtor, string loteId, DateTimeOffset recebidoEm, List<Recusa> recusas)
    {
        var motivos = recusas.ToDictionary(r => r.Index, r => r.Reason);
        var recebido = recebidoEm.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        return lote.EnumerateArray().Select((evento, posicao) =>
        {
            var motivo = motivos.GetValueOrDefault(posicao);
            var registro = new JsonObject
            {
                ["recebido_em"] = recebido,
                ["lote_id"] = loteId,
                ["producer"] = Texto(evento, "producer"),
                ["produtor"] = produtor,
                ["event_type"] = eventType,
                ["posicao"] = posicao,
                ["event_id"] = Texto(evento, "eventId"),
                ["aceito"] = motivo is null ? 1 : 0,
                ["motivo"] = motivo ?? "",
                ["bytes"] = Encoding.UTF8.GetByteCount(evento.GetRawText()),
            };
            return new EventoParaOLog(posicao, produtor, Encoding.UTF8.GetBytes(registro.ToJsonString()));
        }).ToList();
    }

    private static string Texto(JsonElement evento, string campo) =>
        evento.ValueKind == JsonValueKind.Object && evento.TryGetProperty(campo, out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString()! : "";

    private static async Task<byte[]?> Ler(HttpRequest pedido, CancellationToken cancelamento)
    {
        using var memoria = new MemoryStream();
        var gzip = pedido.Headers.ContentEncoding.ToString().Contains("gzip", StringComparison.OrdinalIgnoreCase);
        try
        {
            await using var descompressao = gzip ? new GZipStream(pedido.Body, CompressionMode.Decompress, leaveOpen: true) : null;
            var origem = descompressao ?? pedido.Body;
            var buffer = new byte[81920];
            int lidos;
            while ((lidos = await origem.ReadAsync(buffer, cancelamento).ConfigureAwait(false)) > 0)
            {
                memoria.Write(buffer, 0, lidos);
                if (memoria.Length > MaxBytes)
                {
                    break;
                }
            }
        }
        catch (InvalidDataException)
        {
            return null;
        }

        return memoria.ToArray();
    }
}
