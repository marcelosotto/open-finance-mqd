using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using MongoDB.Driver;
using Mqd.Dominio.Alertas;
using Mqd.Dominio.Indicadores;
using Mqd.Servico.Armazenamento;
using Mqd.Servico.Avaliacao;
using Mqd.Servico.Estado;
using Mqd.Servico.Indicadores;

namespace Mqd.Servico.Api;

/// <summary>
/// As rotas da spec 006 (contrato openapi/validador-mqd.yaml): prévia do IQD (M-07), conformidade (M-08), saúde do
/// reporte (M-14), instituições (M-09) e alertas com reconhecimento (M-11).
/// </summary>
public static class RotasDosIndicadores
{
    public static readonly TimeSpan JanelaMaxima = TimeSpan.FromDays(90);

    public static void Mapear(RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        api.MapGet("/indicadores/previa-iqd", Previa);
        api.MapGet("/indicadores/conformidade", Conformidade);
        api.MapGet("/indicadores/saude", Saude);
        api.MapGet("/instituicoes", Instituicoes);
        api.MapGet("/alertas", Alertas);
        api.MapPost("/alertas/{alertaId}/reconhecimento", Reconhecer);
    }

    private static async Task<IResult> Previa(string? mes, HttpContext contexto, ServicoDeIndicadores indicadores, TimeProvider tempo)
    {
        if (Mes(mes) is not var (ano, numero))
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "parametro-invalido", "mes no formato AAAA-MM");
        }

        return await Tentar(contexto, async () =>
        {
            var (previa, saude) = await indicadores.Previa(ano, numero, tempo.GetUtcNow(), contexto.RequestAborted).ConfigureAwait(false);
            return Results.Json(new JsonObject
            {
                ["mes"] = mes,
                ["iqd"] = Arredondar(previa.Iqd),
                ["classificacao"] = Classificacao(previa.Classificacao),
                ["avisos"] = new JsonArray([.. previa.Avisos.Select(a => (JsonNode)a)]),
                ["riscoDeDesconformidade"] = saude.EmRisco,
                ["familias"] = new JsonArray([.. previa.Familias.Select(f => (JsonNode)new JsonObject
                {
                    ["family"] = f.Familia,
                    ["ic"] = Arredondar(f.Ic),
                    ["ir"] = f.Ir,
                    ["irNaoInformado"] = f.IrNaoInformado,
                    ["fc"] = Arredondar(f.Fc),
                    ["fcNaoInformado"] = f.FcNaoInformado,
                    ["iqf"] = Arredondar(f.Iqf),
                    ["ia"] = Arredondar(f.Ia),
                    ["classificacao"] = Classificacao(f.Classificacao),
                })]),
            });
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// A série por hora ou por dia; com <c>agrupar</c> (<c>family</c> ou <c>endpoint</c>), uma linha por grupo no período
    /// inteiro, para achar onde a nota cai (spec 012). Os limiares vêm junto, para a tela explicar a cor.
    /// </summary>
    private static async Task<IResult> Conformidade(string? role, string? contraparte, string? family, string? endpoint, DateTimeOffset? de, DateTimeOffset? ate, string? granularidade, string? agrupar, HttpContext contexto, ILeituraDeIndicadores leitura, Configuracao.ConfiguracaoVigente vigente, TimeProvider tempo)
    {
        var fim = ate ?? tempo.GetUtcNow();
        var inicio = de ?? fim.AddHours(-24);
        if (role is not (null or "CLIENT" or "SERVER") || granularidade is not (null or "minuto" or "hora" or "dia") || agrupar is not (null or "family" or "endpoint") || fim <= inicio || fim - inicio > JanelaMaxima)
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "parametro-invalido", "Parâmetro inválido", "role CLIENT ou SERVER, granularidade minuto, hora ou dia, agrupar family ou endpoint e janela de até 90 dias.");
        }

        var limiares = vigente.Atual.Limiares();
        var corte = new CorteDosIndicadores(role, contraparte, family, endpoint);
        return await Tentar(contexto, async () =>
        {
            if (agrupar is not null)
            {
                var grupos = await leitura.Agrupada(corte, agrupar == "family" ? "familia" : "endpoint", inicio, fim, contexto.RequestAborted).ConfigureAwait(false);
                return Results.Json(new JsonObject
                {
                    ["itens"] = new JsonArray([.. grupos.Select(g => (JsonNode)Item(inicio, role, contraparte, agrupar == "family" ? g.Key : family, agrupar == "endpoint" ? g.Key : endpoint, g.Value, limiares))]),
                    ["limiares"] = Limiares(limiares),
                });
            }

            var resolucao = granularidade switch { "dia" => Granularidade.Dia, "minuto" => Granularidade.Minuto, _ => Granularidade.Hora };
            var serie = await leitura.Serie(corte, inicio, fim, resolucao, contexto.RequestAborted).ConfigureAwait(false);
            return Results.Json(new JsonObject
            {
                ["itens"] = new JsonArray([.. serie.Select(p => (JsonNode)Item(p.Periodo, role, contraparte, family, endpoint, p.Contagem, limiares))]),
                ["limiares"] = Limiares(limiares),
            });
        }).ConfigureAwait(false);
    }

    /// <summary>Os limiares do semáforo e da amostra (RN55, RN56).</summary>
    internal static JsonObject Limiares(Limiares limiares) => new()
    {
        ["verde"] = limiares.Verde,
        ["amarelo"] = limiares.Amarelo,
        ["oficial"] = Dominio.Indicadores.Limiares.Oficial,
        ["coberturaMinima"] = limiares.CoberturaMinima,
        ["validadasMinimas"] = limiares.ValidadasMinimas,
    };

    /// <summary>Por transmissora, no mês (<c>mes</c>) ou no período <c>de</c>/<c>ate</c> de até 90 dias (spec 013).</summary>
    private static async Task<IResult> Instituicoes(string? role, string? mes, DateTimeOffset? de, DateTimeOffset? ate, HttpContext contexto, ILeituraDeIndicadores leitura, Configuracao.ConfiguracaoVigente vigente)
    {
        if (role != "CLIENT" || Periodo(mes, de, ate) is not var (inicio, fim))
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "parametro-invalido", "role=CLIENT e mes no formato AAAA-MM, ou de e ate com até 90 dias");
        }

        var limiares = vigente.Atual.Limiares();
        return await Tentar(contexto, async () =>
        {
            var porTransmissora = await leitura.Agrupada(new CorteDosIndicadores(Role: "CLIENT"), "contraparte", inicio, fim, contexto.RequestAborted).ConfigureAwait(false);
            return Results.Json(new JsonObject
            {
                ["itens"] = new JsonArray([.. porTransmissora.Select(t => (JsonNode)Item(inicio, "CLIENT", t.Key, null, null, t.Value, limiares))]),
                ["limiares"] = Limiares(limiares),
            });
        }).ConfigureAwait(false);
    }

    private static async Task<IResult> Saude(HttpContext contexto, ILeituraDeIndicadores leitura, IClienteOficial cliente, ILagDoLog lag, OpcoesDoMqd opcoes, TimeProvider tempo)
    {
        var agora = tempo.GetUtcNow();
        return await Tentar(contexto, async () =>
        {
            var ultimaHora = (await leitura.Agrupada(new CorteDosIndicadores(), "endpoint", agora.AddHours(-1), agora, contexto.RequestAborted).ConfigureAwait(false))
                .Values.Aggregate(Contagem.Vazia, (total, c) => total.Somar(c));
            var atraso = await leitura.Atraso(agora - opcoes.Alertas.RitmoCurto, contexto.RequestAborted).ConfigureAwait(false);
            var saude = await cliente.Saude(agora.Year, agora.Month, agora, contexto.RequestAborted).ConfigureAwait(false);
            return Results.Json(new JsonObject
            {
                ["cobertura"] = Arredondar(ultimaHora.Cobertura),
                ["atrasoDeIngestaoSegundos"] = atraso is { } a ? (long)a.TotalSeconds : null,
                ["lagDoLog"] = await lag.Lag(contexto.RequestAborted).ConfigureAwait(false),
                ["clienteOficial"] = new JsonObject
                {
                    ["metricasDisponiveis"] = saude.MetricasDisponiveis,
                    ["diasComRelatorio"] = saude.DiasComRelatorio,
                    ["diasFechados"] = saude.DiasFechados,
                    ["disponibilidade"] = saude.Disponibilidade,
                    ["fc"] = Arredondar(saude.Fc),
                    ["fcNaoInformado"] = saude.Fc is null,
                    ["riscoDeDesconformidade"] = saude.EmRisco,
                },
            });
        }).ConfigureAwait(false);
    }

    private static async Task<IResult> Alertas(string? estado, string? nivel, string? contraparte, int? limite, string? cursor, HttpContext contexto, IRepositorioDeEstado repositorio)
    {
        var estadoLido = Enum.TryParse<EstadoDoAlerta>(estado, ignoreCase: true, out var e) && estado is "aberto" or "reconhecido" or "encerrado" ? e : (EstadoDoAlerta?)null;
        var nivelLido = Enum.TryParse<Nivel>(nivel, ignoreCase: true, out var n) && nivel is "informativo" or "amarelo" or "vermelho" ? n : (Nivel?)null;
        if ((estado is not null && estadoLido is null) || (nivel is not null && nivelLido is null) || limite is < 1 or > RotasDaApi.LimiteMaximo || RotasDaApi.DeslocamentoDo(cursor) is not { } deslocamento)
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "parametro-invalido", "Parâmetro inválido");
        }

        var tamanho = limite ?? RotasDaApi.LimitePadrao;
        return await Tentar(contexto, async () =>
        {
            var alertas = await repositorio.Alertas(estadoLido, nivelLido, tamanho, deslocamento, contexto.RequestAborted, string.IsNullOrEmpty(contraparte) ? null : contraparte).ConfigureAwait(false);
            return Results.Json(new JsonObject
            {
                ["itens"] = new JsonArray([.. alertas.Take(tamanho).Select(a => (JsonNode)FormatoDoAlerta.Json(a))]),
                ["proximoCursor"] = alertas.Count > tamanho ? RotasDaApi.Cursor(deslocamento + tamanho) : null,
            });
        }).ConfigureAwait(false);
    }

    /// <summary>Aberto → reconhecido (RN67), com <c>If-Match</c> (428 sem ele, 412 com versão velha) e o histórico (RN82).</summary>
    private static async Task<IResult> Reconhecer(string alertaId, HttpContext contexto, IRepositorioDeEstado repositorio, TimeProvider tempo)
    {
        var cabecalhos = contexto.Request.Headers;
        var ifMatch = cabecalhos.IfMatch.ToString();
        if (ifMatch.Length == 0)
        {
            return Problemas.Criar(contexto, StatusCodes.Status428PreconditionRequired, "if-match-ausente", "Informe If-Match com a versão do alerta");
        }

        var motivo = cabecalhos["X-Motivo"].ToString();
        if (motivo.Length is 0 or > 500)
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "motivo-ausente", "Informe X-Motivo, com até 500 caracteres");
        }

        return await Tentar(contexto, async () =>
        {
            if (await repositorio.Alerta(alertaId, contexto.RequestAborted).ConfigureAwait(false) is not { } alerta)
            {
                return Problemas.Criar(contexto, StatusCodes.Status404NotFound, "nao-encontrado", "Alerta não encontrado");
            }

            var lida = long.TryParse(ifMatch.Replace("W/", "", StringComparison.Ordinal).Trim('"').TrimStart('v'), NumberStyles.None, CultureInfo.InvariantCulture, out var versao) ? versao : -1;
            var agora = tempo.GetUtcNow();
            var (reconhecido, resultado) = CicloDoAlerta.Reconhecer(alerta, lida, agora);
            if (resultado == ResultadoDoReconhecimento.VersaoDiferente || (resultado == ResultadoDoReconhecimento.Reconhecido && !await repositorio.Salvar(reconhecido, contexto.RequestAborted).ConfigureAwait(false)))
            {
                return Problemas.Criar(contexto, StatusCodes.Status412PreconditionFailed, "versao-diferente", "O alerta mudou; releia e tente de novo");
            }

            if (resultado == ResultadoDoReconhecimento.EstadoInvalido)
            {
                return Problemas.Criar(contexto, StatusCodes.Status409Conflict, "estado-invalido", $"Só um alerta aberto é reconhecido; este está {TextosDoEstado.De(alerta.Estado)}");
            }

            await repositorio.Registrar(
                new EntradaDoHistorico(
                    agora, "alerta", alertaId, "reconhecido", FormatoDoAlerta.Json(alerta).ToJsonString(), FormatoDoAlerta.Json(reconhecido).ToJsonString(),
                    cabecalhos["X-Usuario"].ToString(), cabecalhos["X-Perfil"].ToString(), motivo, cabecalhos["X-Correlation-Id"].ToString()),
                contexto.RequestAborted).ConfigureAwait(false);
            contexto.Response.Headers.ETag = FormatoDoAlerta.Etag(reconhecido);
            return Results.Json(FormatoDoAlerta.Json(reconhecido));
        }).ConfigureAwait(false);
    }

    internal static JsonObject Item(DateTimeOffset periodo, string? role, string? contraparte, string? familia, string? endpoint, Contagem contagem, Limiares limiares) => new()
    {
        ["periodo"] = FormatoDoAlerta.Instante(periodo),
        ["role"] = role,
        ["contraparte"] = contraparte,
        ["family"] = familia,
        ["endpoint"] = endpoint,
        ["recebidas"] = contagem.Recebidas,
        ["validadas"] = contagem.Validadas,
        ["invalidasSchema"] = contagem.InvalidasSchema,
        ["invalidasTotal"] = contagem.InvalidasTotal,
        ["naoValidadas"] = contagem.NaoValidadas,
        ["ic"] = Arredondar(contagem.Ic),
        ["cobertura"] = Arredondar(contagem.Cobertura),
        ["conformidadeAmpliada"] = Arredondar(contagem.ConformidadeAmpliada),
        ["semaforo"] = TextosDoEstado.De(limiares.Cor(contagem)),
        ["amostraInsuficiente"] = limiares.AmostraInsuficiente(contagem),
    };

    /// <summary>O período pedido: <c>de</c> e <c>ate</c> juntos, de até 90 dias, ou o mês inteiro; nulo quando não serve.</summary>
    internal static (DateTimeOffset Inicio, DateTimeOffset Fim)? Periodo(string? mes, DateTimeOffset? de, DateTimeOffset? ate)
    {
        if (de is not null || ate is not null)
        {
            return de is { } inicio && ate is { } fim && fim > inicio && fim - inicio <= JanelaMaxima ? (inicio, fim) : null;
        }

        if (Mes(mes) is not var (ano, numero))
        {
            return null;
        }

        var primeiro = new DateTimeOffset(ano, numero, 1, 0, 0, 0, TimeSpan.Zero);
        return (primeiro, primeiro.AddMonths(1));
    }

    private static (int Ano, int Mes)? Mes(string? texto) =>
        DateOnly.TryParseExact(texto + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data) ? (data.Year, data.Month) : null;

    private static string? Classificacao(Dominio.Indicadores.Classificacao? classificacao) => classificacao switch
    {
        Dominio.Indicadores.Classificacao.Conforme => "CONFORME",
        Dominio.Indicadores.Classificacao.NaoConforme => "NAO_CONFORME",
        _ => null,
    };

    private static double? Arredondar(double? valor) => valor is { } v ? Math.Round(v, 4) : null;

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
