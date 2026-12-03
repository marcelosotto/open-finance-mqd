using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using MongoDB.Driver;
using Mqd.Dominio.RetornoOficial;
using Mqd.Servico.Armazenamento;
using Mqd.Servico.Avaliacao;
using Mqd.Servico.Estado;
using Mqd.Servico.RetornoOficial;

namespace Mqd.Servico.Api;

/// <summary>
/// As rotas do retorno oficial da spec 009 (contrato openapi/validador-mqd.yaml): carga e lista (M-15), o arquivo como
/// veio, a recusa de edição e a conciliação do mês (UC09, UC10).
/// </summary>
public static class RotasDoRetorno
{
    public const string EntidadeDoRetorno = "retorno-oficial";

    public static void Mapear(RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        api.MapGet("/retornos-oficiais", Listar);
        api.MapPost("/retornos-oficiais", Carregar).DisableAntiforgery();
        api.MapGet("/retornos-oficiais/{id}/arquivo", Arquivo);
        api.MapMethods("/retornos-oficiais/{id}", ["PUT", "PATCH", "DELETE"], (HttpContext contexto) =>
            Problemas.Criar(contexto, StatusCodes.Status405MethodNotAllowed, "retorno-imutavel", "O retorno oficial fica como veio, sem edição (RN70)"));
        api.MapGet("/conciliacoes/{mes}", ObterConciliacao);
        api.MapPost("/conciliacoes/{mes}", Conciliar);
    }

    public static JsonObject Json(RetornoGuardado retorno)
    {
        ArgumentNullException.ThrowIfNull(retorno);
        return new JsonObject
        {
            ["id"] = retorno.Id,
            ["tipo"] = RetornoNoMongo.Textos.De(retorno.Tipo),
            ["periodo"] = retorno.Periodo,
            ["sha256"] = retorno.Sha256,
            ["nomeDoArquivo"] = retorno.NomeDoArquivo,
            ["tamanho"] = retorno.Tamanho,
            ["linhas"] = retorno.Linhas,
            ["registradoPor"] = retorno.RegistradoPor,
            ["em"] = FormatoDoAlerta.Instante(retorno.Em),
        };
    }

    private static async Task<IResult> Listar(int? limite, string? cursor, HttpContext contexto, IRepositorioDoRetorno repositorio)
    {
        if (limite is < 1 or > RotasDaApi.LimiteMaximo || RotasDaApi.DeslocamentoDo(cursor) is not { } deslocamento)
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "parametro-invalido", "Parâmetro inválido");
        }

        var tamanho = limite ?? RotasDaApi.LimitePadrao;
        return await Tentar(contexto, async () =>
        {
            var retornos = await repositorio.Retornos(tamanho, deslocamento, contexto.RequestAborted).ConfigureAwait(false);
            return Results.Json(new JsonObject
            {
                ["itens"] = new JsonArray([.. retornos.Take(tamanho).Select(r => (JsonNode)Json(r))]),
                ["proximoCursor"] = retornos.Count > tamanho ? RotasDaApi.Cursor(deslocamento + tamanho) : null,
            });
        }).ConfigureAwait(false);
    }

    /// <summary>O arquivo como veio (RN70): formato desconhecido é 422 sem gravar nada; o mesmo arquivo de novo, 409.</summary>
    private static async Task<IResult> Carregar(HttpContext contexto, ServicoDoRetorno servico, IRepositorioDeEstado estado)
    {
        var cabecalhos = contexto.Request.Headers;
        var motivo = cabecalhos["X-Motivo"].ToString();
        if (motivo.Length is 0 or > 500)
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "motivo-ausente", "Informe X-Motivo, com até 500 caracteres");
        }

        if (!contexto.Request.HasFormContentType)
        {
            return Problemas.Criar(contexto, StatusCodes.Status415UnsupportedMediaType, "formato-do-pedido", "Envie multipart/form-data com arquivo e tipo");
        }

        var formulario = await contexto.Request.ReadFormAsync(contexto.RequestAborted).ConfigureAwait(false);
        var tipo = formulario["tipo"].ToString() switch
        {
            "tickets" => TipoDeRetorno.Tickets,
            "iqd" => TipoDeRetorno.Iqd,
            _ => (TipoDeRetorno?)null,
        };
        if (tipo is null || formulario.Files.GetFile("arquivo") is not { } arquivo)
        {
            return Problemas.Criar(contexto, StatusCodes.Status422UnprocessableEntity, "pedido-invalido", "Informe arquivo e tipo (tickets ou iqd)", erros: new[] { new { campo = "tipo", mensagem = "tickets ou iqd, com o arquivo." } });
        }

        if (arquivo.Length > ServicoDoRetorno.TamanhoMaximo)
        {
            return Problemas.Criar(contexto, StatusCodes.Status422UnprocessableEntity, "formato-desconhecido", "Arquivo acima de 5 MB");
        }

        using var memoria = new MemoryStream();
        await arquivo.CopyToAsync(memoria, contexto.RequestAborted).ConfigureAwait(false);
        return await Tentar(contexto, async () =>
        {
            var carga = await servico.Registrar(tipo.Value, arquivo.FileName, memoria.ToArray(), cabecalhos["X-Usuario"].ToString(), contexto.RequestAborted).ConfigureAwait(false);
            if (carga.Repetido)
            {
                return Problemas.Criar(contexto, StatusCodes.Status409Conflict, "retorno-repetido", "Este arquivo já foi registrado");
            }

            if (carga.Retorno is not { } retorno)
            {
                return Problemas.Criar(
                    contexto, StatusCodes.Status422UnprocessableEntity, "formato-desconhecido", "Arquivo fora do formato esperado; nada foi gravado", erros: carga.Erros.Select(e => new { campo = e.Campo, mensagem = e.Mensagem }).ToList());
            }

            var json = Json(retorno);
            carga.Resumo?.Remove("oficial");
            json["resumo"] = carga.Resumo;
            await estado.Registrar(
                RotasDaConfiguracao.Entrada(contexto, retorno.Em, EntidadeDoRetorno, retorno.Id, "registrado", null, Json(retorno).ToJsonString(), null),
                contexto.RequestAborted).ConfigureAwait(false);
            return Results.Json(json, statusCode: StatusCodes.Status201Created);
        }).ConfigureAwait(false);
    }

    private static async Task<IResult> Arquivo(string id, HttpContext contexto, IRepositorioDoRetorno repositorio)
    {
        return await Tentar(contexto, async () =>
        {
            if (await repositorio.Arquivo(id, contexto.RequestAborted).ConfigureAwait(false) is not { } achado)
            {
                return Problemas.Criar(contexto, StatusCodes.Status404NotFound, "nao-encontrado", "Retorno oficial não encontrado");
            }

            var (retorno, bytes) = achado;

            contexto.Response.Headers["X-Sha256"] = retorno.Sha256;
            return Results.File(bytes, "application/octet-stream", retorno.NomeDoArquivo);
        }).ConfigureAwait(false);
    }

    private static async Task<IResult> ObterConciliacao(string mes, HttpContext contexto, IRepositorioDoRetorno repositorio)
    {
        if (!Mes(mes))
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "parametro-invalido", "mes no formato AAAA-MM");
        }

        return await Tentar(contexto, async () =>
        {
            if (await repositorio.Conciliacao(mes, contexto.RequestAborted).ConfigureAwait(false) is not { } conciliacao)
            {
                return Problemas.Criar(contexto, StatusCodes.Status404NotFound, "nao-encontrado", "Sem IQD oficial registrado no mês");
            }

            conciliacao.Remove("oficial");
            conciliacao["itens"] = ServicoDoRetorno.Itens(await repositorio.Itens(mes, contexto.RequestAborted).ConfigureAwait(false));
            return Results.Json(conciliacao);
        }).ConfigureAwait(false);
    }

    /// <summary>Roda a conciliação de novo, com o IQD já registrado (RN72); itens abertos não se repetem.</summary>
    private static async Task<IResult> Conciliar(string mes, HttpContext contexto, ServicoDoRetorno servico, IRepositorioDeEstado estado, TimeProvider tempo)
    {
        var motivo = contexto.Request.Headers["X-Motivo"].ToString();
        if (!Mes(mes) || motivo.Length is 0 or > 500)
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "parametro-invalido", "mes no formato AAAA-MM e X-Motivo");
        }

        return await Tentar(contexto, async () =>
        {
            if (await servico.Conciliar(mes, contexto.RequestAborted).ConfigureAwait(false) is not { } conciliacao)
            {
                return Problemas.Criar(contexto, StatusCodes.Status404NotFound, "nao-encontrado", "Sem IQD oficial registrado no mês");
            }

            conciliacao.Remove("oficial");
            await estado.Registrar(RotasDaConfiguracao.Entrada(contexto, tempo.GetUtcNow(), EntidadeDoRetorno, mes, "conciliado", null, conciliacao.ToJsonString(), null), contexto.RequestAborted).ConfigureAwait(false);
            return Results.Json(conciliacao);
        }).ConfigureAwait(false);
    }

    private static bool Mes(string mes) => DateOnly.TryParseExact(mes + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private static async Task<IResult> Tentar(HttpContext contexto, Func<Task<IResult>> acao)
    {
        try
        {
            return await acao().ConfigureAwait(false);
        }
        catch (Exception erro) when (erro is HttpRequestException or ClickHouseException or MongoException or TimeoutException)
        {
            contexto.Response.Headers.RetryAfter = "5";
            return Problemas.Criar(contexto, StatusCodes.Status503ServiceUnavailable, "banco-indisponivel", "Banco indisponível");
        }
    }
}
