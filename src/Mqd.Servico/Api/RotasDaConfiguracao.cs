using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using MongoDB.Driver;
using Mqd.Dominio.Configuracao;
using Mqd.Servico.Avaliacao;
using Mqd.Servico.Configuracao;
using Mqd.Servico.Estado;

namespace Mqd.Servico.Api;

/// <summary>
/// As rotas da configuração da spec 007 (contrato openapi/validador-mqd.yaml): seções (M-12), histórico e réguas
/// (M-13), com <c>ETag</c>, <c>If-Match</c> e o histórico de toda escrita (RN80 a RN83).
/// </summary>
public static class RotasDaConfiguracao
{
    public const string EntidadeDaConfiguracao = "configuracao";
    public const string EntidadeDaRegua = "regua";
    public const string EntidadeDoReprocessamento = "reprocessamento";

    public static void Mapear(RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        api.MapGet("/configuracao/historico", Historico);
        api.MapGet("/configuracao/{secao}", Obter);
        api.MapPut("/configuracao/{secao}", Alterar);
        api.MapGet("/reguas", Reguas);
        api.MapPost("/reguas/{reguaId}/ativacao", Ativar);
    }

    /// <summary>A versão do <c>If-Match</c> (<c>"v3"</c>, <c>W/"v3"</c>), ou -1 quando não dá para ler.</summary>
    public static long VersaoDo(string ifMatch)
    {
        ArgumentNullException.ThrowIfNull(ifMatch);
        return long.TryParse(ifMatch.Replace("W/", "", StringComparison.Ordinal).Trim().Trim('"').TrimStart('v'), NumberStyles.None, CultureInfo.InvariantCulture, out var versao) ? versao : -1;
    }

    /// <summary>428 sem <c>If-Match</c> e 400 sem <c>X-Motivo</c>; nulo quando a escrita pode seguir (RN82, RN83).</summary>
    internal static IResult? ConferirEscrita(HttpContext contexto)
    {
        var cabecalhos = contexto.Request.Headers;
        if (cabecalhos.IfMatch.ToString().Length == 0)
        {
            return Problemas.Criar(contexto, StatusCodes.Status428PreconditionRequired, "if-match-ausente", "Informe If-Match com a versão lida");
        }

        var motivo = cabecalhos["X-Motivo"].ToString();
        return motivo.Length is 0 or > 500
            ? Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "motivo-ausente", "Informe X-Motivo, com até 500 caracteres")
            : null;
    }

    internal static EntradaDoHistorico Entrada(HttpContext contexto, DateTimeOffset agora, string entidade, string id, string acao, string? antes, string? depois, string? secao)
    {
        var cabecalhos = contexto.Request.Headers;
        string? Opcional(string nome) => cabecalhos[nome].ToString() is { Length: > 0 } valor ? valor : null;
        return new EntradaDoHistorico(
            agora, entidade, id, acao, antes, depois, cabecalhos["X-Usuario"].ToString(), cabecalhos["X-Perfil"].ToString(), cabecalhos["X-Motivo"].ToString(),
            cabecalhos["X-Correlation-Id"].ToString(), secao, Opcional("X-Aprovador"), Opcional("X-Proposta-Id"));
    }

    private static IResult Obter(string secao, HttpContext contexto, ConfiguracaoVigente vigente)
    {
        if (!Secoes.Todas.Contains(secao))
        {
            return Problemas.Criar(contexto, StatusCodes.Status404NotFound, "secao-desconhecida", $"Seção desconhecida: {secao}");
        }

        contexto.Response.Headers.ETag = ConfiguracaoVigente.Etag(vigente.Versao(secao));
        return Results.Json(FormatoDaConfiguracao.Escrever(secao, vigente.Atual));
    }

    private static async Task<IResult> Alterar(string secao, HttpContext contexto, ConfiguracaoVigente vigente, IRepositorioDeEstado estado, TimeProvider tempo)
    {
        if (!Secoes.Todas.Contains(secao))
        {
            return Problemas.Criar(contexto, StatusCodes.Status404NotFound, "secao-desconhecida", $"Seção desconhecida: {secao}");
        }

        if (!Secoes.Editavel(secao))
        {
            return Problemas.Criar(contexto, StatusCodes.Status405MethodNotAllowed, "secao-so-leitura", "A retenção muda só por implantação, depois do jurídico (RN44)");
        }

        if (ConferirEscrita(contexto) is { } recusa)
        {
            return recusa;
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

        if (corpo is null)
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "pedido-invalido", "Corpo que não é um objeto JSON");
        }

        return await Tentar(contexto, async () =>
        {
            await vigente.Atualizar(contexto.RequestAborted).ConfigureAwait(false);
            var versao = vigente.Versao(secao);
            if (VersaoDo(contexto.Request.Headers.IfMatch.ToString()) != versao)
            {
                return VersaoDiferente(contexto);
            }

            var antes = FormatoDaConfiguracao.Escrever(secao, vigente.Atual);
            var (nova, erros) = FormatoDaConfiguracao.Ler(secao, corpo, vigente.Atual);
            if (nova is null)
            {
                return Problemas.Criar(
                    contexto, StatusCodes.Status422UnprocessableEntity, "configuracao-invalida", "Configuração recusada", erros: erros.Select(e => new { campo = e.Campo, mensagem = e.Mensagem }).ToList());
            }

            var depois = FormatoDaConfiguracao.Escrever(secao, nova);
            var agora = tempo.GetUtcNow();
            if (!await vigente.Repositorio.Gravar(new SecaoGuardada(secao, depois.ToJsonString(), versao + 1, agora), contexto.RequestAborted).ConfigureAwait(false))
            {
                return VersaoDiferente(contexto);
            }

            await estado.Registrar(Entrada(contexto, agora, EntidadeDaConfiguracao, secao, "alterada", antes.ToJsonString(), depois.ToJsonString(), secao), contexto.RequestAborted).ConfigureAwait(false);
            await vigente.Atualizar(contexto.RequestAborted).ConfigureAwait(false);
            contexto.Response.Headers.ETag = ConfiguracaoVigente.Etag(versao + 1);
            return Results.Json(depois);
        }).ConfigureAwait(false);
    }

    private static async Task<IResult> Historico(string? secao, int? limite, string? cursor, HttpContext contexto, IRepositorioDeEstado estado)
    {
        if (limite is < 1 or > RotasDaApi.LimiteMaximo || RotasDaApi.DeslocamentoDo(cursor) is not { } deslocamento)
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "parametro-invalido", "Parâmetro inválido");
        }

        var tamanho = limite ?? RotasDaApi.LimitePadrao;
        return await Tentar(contexto, async () =>
        {
            var entradas = await estado.Historico([EntidadeDaConfiguracao, EntidadeDaRegua, EntidadeDoReprocessamento, RotasDoRetorno.EntidadeDoRetorno, "consulta-por-pseudonimo", "corpo-bruto"], secao, tamanho, deslocamento, contexto.RequestAborted).ConfigureAwait(false);
            return Results.Json(new JsonObject
            {
                ["itens"] = new JsonArray([.. entradas.Take(tamanho).Select(e => (JsonNode)new JsonObject
                {
                    ["em"] = FormatoDoAlerta.Instante(e.Quando),
                    ["tipo"] = e.Entidade,
                    ["secao"] = e.Secao,
                    ["usuario"] = e.Usuario,
                    ["perfil"] = e.Perfil,
                    ["motivo"] = e.Motivo,
                    ["aprovador"] = e.Aprovador,
                    ["propostaId"] = e.PropostaId,
                    ["correlationId"] = e.CorrelationId,
                    ["antes"] = Json(e.Antes),
                    ["depois"] = Json(e.Depois),
                })]),
                ["proximoCursor"] = entradas.Count > tamanho ? RotasDaApi.Cursor(deslocamento + tamanho) : null,
            });
        }).ConfigureAwait(false);
    }

    private static async Task<IResult> Reguas(HttpContext contexto, ConfiguracaoVigente vigente)
    {
        return await Tentar(contexto, async () =>
        {
            await vigente.Atualizar(contexto.RequestAborted).ConfigureAwait(false);
            return Results.Json(new JsonObject
            {
                ["itens"] = new JsonArray([.. vigente.Catalogo.Todas.OrderBy(r => r.ReguaId, StringComparer.Ordinal).Select(r => (JsonNode)Regua(r, vigente))]),
            });
        }).ConfigureAwait(false);
    }

    /// <summary>Troca a régua ativa; o worker passa a usá-la no lote seguinte, e os resultados gravados não mudam (RN08).</summary>
    private static async Task<IResult> Ativar(string reguaId, HttpContext contexto, ConfiguracaoVigente vigente, IRepositorioDeEstado estado, TimeProvider tempo)
    {
        if (vigente.Catalogo.Buscar(reguaId) is null)
        {
            return Problemas.Criar(contexto, StatusCodes.Status404NotFound, "regua-desconhecida", $"Régua fora do catálogo: {reguaId}");
        }

        if (ConferirEscrita(contexto) is { } recusa)
        {
            return recusa;
        }

        return await Tentar(contexto, async () =>
        {
            await vigente.Atualizar(contexto.RequestAborted).ConfigureAwait(false);
            var versao = vigente.Ativacao?.Versao ?? 0;
            var anterior = vigente.Regua.ReguaId;
            var agora = tempo.GetUtcNow();
            if (VersaoDo(contexto.Request.Headers.IfMatch.ToString()) != versao
                || !await vigente.Repositorio.Ativar(new AtivacaoDaRegua(reguaId, versao + 1, agora), contexto.RequestAborted).ConfigureAwait(false))
            {
                return VersaoDiferente(contexto);
            }

            await estado.Registrar(
                Entrada(contexto, agora, EntidadeDaRegua, reguaId, "ativada", new JsonObject { ["reguaId"] = anterior }.ToJsonString(), new JsonObject { ["reguaId"] = reguaId }.ToJsonString(), null),
                contexto.RequestAborted).ConfigureAwait(false);
            await vigente.Atualizar(contexto.RequestAborted).ConfigureAwait(false);
            contexto.Response.Headers.ETag = ConfiguracaoVigente.Etag(versao + 1);
            return Results.Json(Regua(vigente.Catalogo.Buscar(reguaId)!, vigente));
        }).ConfigureAwait(false);
    }

    private static JsonObject Regua(Dominio.Regua.Regua regua, ConfiguracaoVigente vigente) => new()
    {
        ["reguaId"] = regua.ReguaId,
        ["commitSpecs"] = regua.CommitDasSpecs,
        ["versaoClienteOficial"] = regua.VersaoClienteOficial,
        ["ativa"] = regua.ReguaId == vigente.Regua.ReguaId,
        ["ativadaEm"] = regua.ReguaId == vigente.Regua.ReguaId && vigente.Ativacao is { } ativacao ? FormatoDoAlerta.Instante(ativacao.Em) : null,
        ["avisos"] = new JsonArray([.. regua.Avisos.Select(a => (JsonNode)$"{a.Endpoint} {a.Campo} {a.PalavraChave}: {a.Motivo}")]),
        ["versao"] = ConfiguracaoVigente.Etag(vigente.Ativacao?.Versao ?? 0),
    };

    private static JsonNode? Json(string? texto)
    {
        if (texto is null)
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(texto);
        }
        catch (JsonException)
        {
            return texto;
        }
    }

    private static IResult VersaoDiferente(HttpContext contexto) =>
        Problemas.Criar(contexto, StatusCodes.Status412PreconditionFailed, "versao-diferente", "A versão mudou; releia e tente de novo");

    private static async Task<IResult> Tentar(HttpContext contexto, Func<Task<IResult>> acao)
    {
        try
        {
            return await acao().ConfigureAwait(false);
        }
        catch (Exception erro) when (erro is MongoException or TimeoutException)
        {
            contexto.Response.Headers.RetryAfter = "5";
            return Problemas.Criar(contexto, StatusCodes.Status503ServiceUnavailable, "banco-indisponivel", "Banco de estado indisponível");
        }
    }
}
