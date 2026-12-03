using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using MongoDB.Driver;
using Mqd.Dominio.Reprocessamento;
using Mqd.Servico.Avaliacao;
using Mqd.Servico.Configuracao;
using Mqd.Servico.Estado;
using Mqd.Servico.Reprocessamento;

namespace Mqd.Servico.Api;

/// <summary>As rotas de operação da spec 008 (contrato openapi/validador-mqd.yaml): pedir e acompanhar o reprocessamento (M-15).</summary>
public static class RotasDaOperacao
{
    public static void Mapear(RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        api.MapPost("/reprocessamentos", Pedir);
        api.MapGet("/reprocessamentos/{id}", Obter);
    }

    /// <summary>O pedido no formato da resposta.</summary>
    public static JsonObject Json(PedidoGuardado pedido)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        static string? Instante(DateTimeOffset? instante) => instante is { } i ? FormatoDoAlerta.Instante(i) : null;
        static JsonNode? Indices(IReadOnlyDictionary<string, double?>? indices) =>
            indices is null ? null : new JsonObject(indices.OrderBy(i => i.Key, StringComparer.Ordinal).Select(i => KeyValuePair.Create(i.Key, (JsonNode?)i.Value)));
        return new JsonObject
        {
            ["id"] = pedido.Id,
            ["estado"] = TextosDoReprocessamento.De(pedido.Estado),
            ["de"] = FormatoDoAlerta.Instante(pedido.De),
            ["ate"] = FormatoDoAlerta.Instante(pedido.Ate),
            ["reguaId"] = pedido.ReguaId,
            ["pedidoEm"] = FormatoDoAlerta.Instante(pedido.PedidoEm),
            ["usuario"] = pedido.Usuario,
            ["iniciadoEm"] = Instante(pedido.IniciadoEm),
            ["concluidoEm"] = Instante(pedido.ConcluidoEm),
            ["lidas"] = pedido.Lidas,
            ["gravadas"] = pedido.Gravadas,
            ["icAntes"] = Indices(pedido.Antes),
            ["icDepois"] = Indices(pedido.Depois),
            ["erro"] = pedido.Erro,
        };
    }

    /// <summary>Período dentro da retenção do log e régua do catálogo (RN76), com o histórico (RN82); 202 com o id.</summary>
    private static async Task<IResult> Pedir(HttpContext contexto, ConfiguracaoVigente vigente, IRepositorioDeReprocessamentos pedidos, IRepositorioDeEstado estado, TimeProvider tempo)
    {
        var cabecalhos = contexto.Request.Headers;
        var motivo = cabecalhos["X-Motivo"].ToString();
        if (motivo.Length is 0 or > 500)
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "motivo-ausente", "Informe X-Motivo, com até 500 caracteres");
        }

        JsonObject? corpo;
        try
        {
            corpo = await JsonSerializer.DeserializeAsync<JsonObject>(contexto.Request.Body, cancellationToken: contexto.RequestAborted).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            corpo = null;
        }

        var de = Data(corpo, "de");
        var ate = Data(corpo, "ate");
        var reguaId = corpo?["reguaId"] is JsonValue r && r.TryGetValue<string>(out var texto) ? texto : null;
        if (de is null || ate is null || reguaId is null)
        {
            return Problemas.Criar(contexto, StatusCodes.Status422UnprocessableEntity, "pedido-invalido", "Informe de, ate e reguaId", erros: new[] { new { campo = "corpo", mensagem = "de e ate em ISO 8601 UTC e reguaId." } });
        }

        var agora = tempo.GetUtcNow();
        var erros = PedidoDeReprocessamento.Conferir(de.Value, ate.Value, agora, vigente.Atual.Retencao.CorpoNoLogDias, vigente.Catalogo.Buscar(reguaId) is not null);
        if (erros.Count > 0)
        {
            return Problemas.Criar(contexto, StatusCodes.Status422UnprocessableEntity, "reprocessamento-recusado", "Reprocessamento recusado", erros: erros.Select(e => new { campo = e.Campo, mensagem = e.Mensagem }).ToList());
        }

        var pedido = new PedidoGuardado(Guid.NewGuid().ToString("N"), de.Value, ate.Value, reguaId, EstadoDoReprocessamento.Pendente, agora, cabecalhos["X-Usuario"].ToString());
        try
        {
            await pedidos.Criar(pedido, contexto.RequestAborted).ConfigureAwait(false);
            string? Opcional(string nome) => cabecalhos[nome].ToString() is { Length: > 0 } valor ? valor : null;
            await estado.Registrar(
                TextosDoReprocessamento.Entrada(pedido, cabecalhos["X-Perfil"].ToString(), motivo, cabecalhos["X-Correlation-Id"].ToString(), Opcional("X-Aprovador"), Opcional("X-Proposta-Id")),
                contexto.RequestAborted).ConfigureAwait(false);
        }
        catch (Exception erro) when (erro is MongoException or TimeoutException)
        {
            return Indisponivel(contexto);
        }

        return Results.Json(Json(pedido), statusCode: StatusCodes.Status202Accepted);
    }

    private static async Task<IResult> Obter(string id, HttpContext contexto, IRepositorioDeReprocessamentos pedidos)
    {
        try
        {
            return await pedidos.Obter(id, contexto.RequestAborted).ConfigureAwait(false) is { } pedido
                ? Results.Json(Json(pedido))
                : Problemas.Criar(contexto, StatusCodes.Status404NotFound, "nao-encontrado", "Reprocessamento não encontrado");
        }
        catch (Exception erro) when (erro is MongoException or TimeoutException)
        {
            return Indisponivel(contexto);
        }
    }

    private static DateTimeOffset? Data(JsonObject? corpo, string campo) =>
        corpo?[campo] is JsonValue valor && valor.TryGetValue<string>(out var texto)
        && DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var data) ? data : null;

    private static IResult Indisponivel(HttpContext contexto)
    {
        contexto.Response.Headers.RetryAfter = "5";
        return Problemas.Criar(contexto, StatusCodes.Status503ServiceUnavailable, "banco-indisponivel", "Banco de estado indisponível");
    }
}
