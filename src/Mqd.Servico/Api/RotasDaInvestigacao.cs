using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using MongoDB.Driver;
using Mqd.Dominio.Validacao;
using Mqd.Servico.Armazenamento;
using Mqd.Servico.Avaliacao;
using Mqd.Servico.Configuracao;
using Mqd.Servico.Estado;
using Mqd.Servico.Indicadores;

namespace Mqd.Servico.Api;

/// <summary>
/// As rotas da investigação e da exportação da spec 007 (contrato openapi/validador-mqd.yaml): o erro com a evidência
/// (M-10), o corpo mascarado (M-05), o corpo bruto desligado (M-06) e a evidência da família (UC13).
/// </summary>
public static class RotasDaInvestigacao
{
    public const string AvisoDeAmostraExpirada = "amostra expirada";
    public const string AvisoDosTickets = "nenhum ticket do retorno oficial ligado aos erros";
    public static readonly TimeSpan JanelaDasInteracoes = TimeSpan.FromHours(24);
    public static readonly TimeSpan JanelaMaximaDaEvidencia = TimeSpan.FromDays(92);

    public static void Mapear(RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        api.MapGet("/erros/{chave}", Erro);
        api.MapGet("/respostas/{fapiInteractionId}/corpo", Corpo);
        api.MapPost("/respostas/{fapiInteractionId}/corpo-bruto", CorpoBruto);
        api.MapGet("/evidencias", Evidencia);
    }

    /// <summary>O fim do corpo disponível: o maior entre a amostra e o log (research R6 da spec 007).</summary>
    public static DateTimeOffset CorpoDisponivelAte(DateTimeOffset timestamp, Dominio.Configuracao.ConfiguracaoDaRetencao retencao)
    {
        ArgumentNullException.ThrowIfNull(retencao);
        return timestamp.AddDays(Math.Max(retencao.AmostrasDias, retencao.CorpoNoLogDias));
    }

    /// <summary>O erro com a evidência; com <c>de</c> e <c>ate</c>, contado só no período (spec 013).</summary>
    private static async Task<IResult> Erro(string chave, DateTimeOffset? de, DateTimeOffset? ate, HttpContext contexto, ILeituraDaInvestigacao leitura, IRepositorioDeEstado estado, ConfiguracaoVigente vigente, TimeProvider tempo)
    {
        if (PartesDaChave.Ler(chave) is not { } partes)
        {
            return NaoEncontrado(contexto, "Erro não encontrado");
        }

        if (de >= ate)
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "parametro-invalido", "de antes de ate");
        }

        return await Tentar(contexto, async () =>
        {
            if (await leitura.Erro(partes, de, ate, contexto.RequestAborted).ConfigureAwait(false) is not { } detalhado)
            {
                return NaoEncontrado(contexto, de is null && ate is null ? "Erro não encontrado" : "Erro sem ocorrência no período");
            }

            var erro = detalhado.Erro;
            var situacoes = await estado.Erros(contexto.RequestAborted).ConfigureAwait(false);
            var situacao = situacoes.GetValueOrDefault(erro.Chave);
            var afetadas = await leitura.Contrapartes(partes, de, ate, contexto.RequestAborted).ConfigureAwait(false);
            var interacoes = await leitura.InteracoesPorHora(
                partes, de is { } inicio && inicio > erro.UltimaVez - JanelaDasInteracoes ? inicio : erro.UltimaVez - JanelaDasInteracoes, erro.UltimaVez.AddMilliseconds(1), vigente.Atual.Limites.InteracoesPorErro, contexto.RequestAborted).ConfigureAwait(false);
            var item = Item(detalhado, situacao, tempo.GetUtcNow());
            item["instituicoesAfetadas"] = new JsonArray([.. afetadas.Select(a => (JsonNode)a)]);
            item["interacoesPorHora"] = new JsonArray([.. interacoes.Select(h => (JsonNode)new JsonObject
            {
                ["hora"] = FormatoDoAlerta.Instante(h.Hora),
                ["fapiInteractionIds"] = new JsonArray([.. h.Ids.Select(i => (JsonNode)i)]),
            })]);
            return Results.Json(item);
        }).ConfigureAwait(false);
    }

    /// <summary>A amostra mascarada; sem ela, o corpo do log mascarado em memória, sem gravar; 410 depois da retenção (RN45).</summary>
    private static async Task<IResult> Corpo(string fapiInteractionId, string? role, HttpContext contexto, ILeituraDaInvestigacao leitura, ILeituraDoLog log, ConfiguracaoVigente vigente, TimeProvider tempo)
    {
        if (role is not (null or "CLIENT" or "SERVER"))
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "parametro-invalido", "role inválido");
        }

        contexto.Response.Headers.CacheControl = "no-store";
        return await Tentar(contexto, async () =>
        {
            var posicoes = await leitura.Posicoes(fapiInteractionId, role, contexto.RequestAborted).ConfigureAwait(false);
            if (posicoes.Count == 0)
            {
                return NaoEncontrado(contexto, "Resposta não encontrada");
            }

            if (posicoes.Count > 1)
            {
                return Problemas.Criar(contexto, StatusCodes.Status409Conflict, "role-ambiguo", "O fapiInteractionId existe nos dois papéis; informe role");
            }

            var posicao = posicoes[0];
            var retencao = vigente.Atual.Retencao;
            var destaques = await leitura.Caminhos(posicao.TraceId, posicao.Role, contexto.RequestAborted).ConfigureAwait(false);
            if (await leitura.Amostra(posicao.TraceId, posicao.Role, contexto.RequestAborted).ConfigureAwait(false) is { } amostra)
            {
                return Results.Json(CorpoDaResposta(posicao, "amostra", posicao.Timestamp.AddDays(retencao.AmostrasDias), JsonNode.Parse(amostra), destaques));
            }

            var fimDoLog = posicao.Timestamp.AddDays(retencao.CorpoNoLogDias);
            var evento = tempo.GetUtcNow() < fimDoLog && posicao.Topico.Length > 0
                ? await log.Ler(posicao.Topico, posicao.Particao, posicao.Offset, contexto.RequestAborted).ConfigureAwait(false)
                : null;
            if (evento is null)
            {
                return Problemas.Criar(contexto, StatusCodes.Status410Gone, "corpo-expirado", "O corpo saiu da retenção do log (RN44)");
            }

            return Results.Json(CorpoDaResposta(posicao, "log", fimDoLog, CorpoDoEvento(evento, vigente.Atual.Mascaras()), destaques));
        }).ConfigureAwait(false);
    }

    /// <summary>Desligado por chave de implantação até o jurídico aprovar (RN46); a leitura ligada é da spec 010.</summary>
    /// <remarks>
    /// Ligado: perfil <c>engenharia</c>, <c>X-Motivo</c>, <c>acessoId</c> em UUID e justificativa de 10 a 1000
    /// caracteres; o acesso entra no histórico antes da leitura do log (research R4 da spec 010).
    /// </remarks>
    private static async Task<IResult> CorpoBruto(string fapiInteractionId, string? role, HttpContext contexto, OpcoesDoMqd opcoes, ILeituraDaInvestigacao leitura, ILeituraDoLog log, IRepositorioDeEstado estado, ConfiguracaoVigente vigente, TimeProvider tempo)
    {
        if (!opcoes.AcessoAoCorpoBruto)
        {
            return Problemas.Criar(contexto, StatusCodes.Status403Forbidden, "corpo-bruto-desligado", "Acesso ao corpo bruto desligado nesta implantação (RN46)");
        }

        var cabecalhos = contexto.Request.Headers;
        if (cabecalhos["X-Perfil"].ToString() != "engenharia")
        {
            return Problemas.Criar(contexto, StatusCodes.Status403Forbidden, "perfil-sem-acesso", "O corpo bruto é só do perfil engenharia (RN46)");
        }

        var motivo = cabecalhos["X-Motivo"].ToString();
        if (motivo.Length is 0 or > 500 || role is not (null or "CLIENT" or "SERVER"))
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "motivo-ausente", "Informe X-Motivo, com até 500 caracteres, e role CLIENT ou SERVER");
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

        var acessoId = corpo?["acessoId"] is JsonValue a && a.TryGetValue<string>(out var id) && Guid.TryParse(id, out _) ? id : null;
        var justificativa = corpo?["justificativa"] is JsonValue j && j.TryGetValue<string>(out var texto) && texto.Length is >= 10 and <= 1000 ? texto : null;
        var chamado = corpo?["chamado"] is JsonValue c && c.TryGetValue<string>(out var numero) && numero.Length <= 100 ? numero : null;
        if (acessoId is null || justificativa is null)
        {
            return Problemas.Criar(
                contexto, StatusCodes.Status422UnprocessableEntity, "pedido-invalido", "Informe acessoId e a justificativa", erros: new[] { new { campo = "justificativa", mensagem = "acessoId em UUID e justificativa de 10 a 1000 caracteres." } });
        }

        contexto.Response.Headers.CacheControl = "no-store";
        return await Tentar(contexto, async () =>
        {
            var posicoes = await leitura.Posicoes(fapiInteractionId, role, contexto.RequestAborted).ConfigureAwait(false);
            if (posicoes.Count != 1)
            {
                return posicoes.Count == 0
                    ? NaoEncontrado(contexto, "Resposta não encontrada")
                    : Problemas.Criar(contexto, StatusCodes.Status409Conflict, "role-ambiguo", "O fapiInteractionId existe nos dois papéis; informe role");
            }

            var posicao = posicoes[0];
            var agora = tempo.GetUtcNow();
            var acesso = new JsonObject { ["acessoId"] = acessoId, ["justificativa"] = justificativa, ["chamado"] = chamado, ["fapiInteractionId"] = posicao.TraceId, ["role"] = posicao.Role };
            await estado.Registrar(
                new EntradaDoHistorico(agora, "corpo-bruto", acessoId, "acesso", null, acesso.ToJsonString(), cabecalhos["X-Usuario"].ToString(), "engenharia", motivo, cabecalhos[QuemPede.Correlacao].ToString()),
                contexto.RequestAborted).ConfigureAwait(false);

            var fimDoLog = posicao.Timestamp.AddDays(vigente.Atual.Retencao.CorpoNoLogDias);
            var evento = agora < fimDoLog && posicao.Topico.Length > 0
                ? await log.Ler(posicao.Topico, posicao.Particao, posicao.Offset, contexto.RequestAborted).ConfigureAwait(false)
                : null;
            if (evento is null)
            {
                return Problemas.Criar(contexto, StatusCodes.Status410Gone, "corpo-expirado", "O corpo saiu da retenção do log (RN44)");
            }

            var resposta = CorpoDaResposta(posicao, "log", fimDoLog, CorpoDoEvento(evento, null), []);
            resposta["mascarado"] = false;
            return Results.Json(resposta);
        }).ConfigureAwait(false);
    }

    /// <summary>A evidência da família no período (RN74): série do IC, erros, primeira evidência, correção e tickets.</summary>
    private static async Task<IResult> Evidencia(string? family, DateTimeOffset? de, DateTimeOffset? ate, HttpContext contexto, ILeituraDeIndicadores indicadores, ILeituraDaInvestigacao leitura, IRepositorioDeEstado estado, RetornoOficial.IRepositorioDoRetorno retorno, TimeProvider tempo)
    {
        if (string.IsNullOrEmpty(family) || de is not { } inicio || ate is not { } fim || fim <= inicio || fim - inicio > JanelaMaximaDaEvidencia)
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "parametro-invalido", "Parâmetro inválido", "family, de e ate, com até 92 dias.");
        }

        return await Tentar(contexto, async () =>
        {
            var serie = await indicadores.Serie(new CorteDosIndicadores(Familia: family, SoPrevia: true), inicio, fim, Granularidade.Dia, contexto.RequestAborted).ConfigureAwait(false);
            var erros = await leitura.ErrosDaFamilia(Codigos.De(Role.Server), family, inicio, fim, contexto.RequestAborted).ConfigureAwait(false);
            var situacoes = await estado.Erros(contexto.RequestAborted).ConfigureAwait(false);
            var chaves = erros.Select(e => e.Erro.Chave).ToHashSet(StringComparer.Ordinal);
            var tickets = (await retorno.Tickets(contexto.RequestAborted).ConfigureAwait(false)).Where(t => t.ErrosLigados.Any(chaves.Contains)).OrderBy(t => t.Ticket.EmitidoEm).ToList();
            var agora = tempo.GetUtcNow();
            contexto.Response.Headers.ContentDisposition = string.Create(CultureInfo.InvariantCulture, $"attachment; filename=\"evidencia-{family}-{inicio.UtcDateTime:yyyyMMdd}-{fim.UtcDateTime:yyyyMMdd}.json\"");
            return Results.Json(new JsonObject
            {
                ["family"] = family,
                ["de"] = FormatoDoAlerta.Instante(inicio),
                ["ate"] = FormatoDoAlerta.Instante(fim),
                ["geradoEm"] = FormatoDoAlerta.Instante(agora),
                ["serieDoIc"] = new JsonArray([.. serie.Select(p => (JsonNode)new JsonObject
                {
                    ["dia"] = FormatoDoAlerta.Instante(p.Periodo),
                    ["validadas"] = p.Contagem.Validadas,
                    ["invalidasSchema"] = p.Contagem.InvalidasSchema,
                    ["ic"] = p.Contagem.Ic is { } ic ? Math.Round(ic, 4) : null,
                })]),
                ["erros"] = new JsonArray([.. erros.Select(e => (JsonNode)Item(e, situacoes.GetValueOrDefault(e.Erro.Chave), agora))]),
                ["tickets"] = new JsonArray([.. tickets.Select(t => (JsonNode)new JsonObject
                {
                    ["codigo"] = t.Ticket.Codigo,
                    ["family"] = t.Ticket.Familia,
                    ["endpoint"] = t.Ticket.Endpoint,
                    ["campo"] = t.Ticket.Campo,
                    ["tipoOficial"] = t.Ticket.TipoOficial,
                    ["emitidoEm"] = FormatoDoAlerta.Instante(t.Ticket.EmitidoEm),
                    ["prazo"] = FormatoDoAlerta.Instante(t.Ticket.Prazo),
                    ["resolvidoEm"] = t.Ticket.ResolvidoEm is { } resolvido ? FormatoDoAlerta.Instante(resolvido) : null,
                    ["noPrazo"] = t.Ticket.NoPrazo,
                    ["errosLigados"] = new JsonArray([.. t.ErrosLigados.Where(chaves.Contains).Select(c => (JsonNode)c)]),
                })]),
                ["avisos"] = tickets.Count == 0 ? new JsonArray(AvisoDosTickets) : new JsonArray(),
            });
        }).ConfigureAwait(false);
    }

    private static JsonObject Item(ErroDetalhado detalhado, Dominio.Ciclo.SituacaoDoErro? situacao, DateTimeOffset agora)
    {
        var erro = detalhado.Erro;
        return new JsonObject
        {
            ["chave"] = erro.Chave,
            ["role"] = erro.Role,
            ["contraparte"] = erro.Contraparte,
            ["family"] = detalhado.Familia,
            ["endpoint"] = erro.Endpoint,
            ["origemRegra"] = erro.Origem,
            ["campo"] = erro.Campo,
            ["tipoOficial"] = erro.Tipo,
            ["estado"] = situacao is not null ? TextosDoEstado.De(situacao.Estado) : agora - erro.PrimeiraVez < TimeSpan.FromHours(24) ? "novo" : "ativo",
            ["primeiraVez"] = FormatoDoAlerta.Instante(erro.PrimeiraVez),
            ["ultimaVez"] = FormatoDoAlerta.Instante(erro.UltimaVez),
            ["primeiraEvidencia"] = erro.PrimeiraEvidencia,
            ["corrigidoEm"] = situacao?.ResolvidoEm is { } resolvido ? FormatoDoAlerta.Instante(resolvido) : null,
            ["esperado"] = erro.Esperado,
            ["valorMascarado"] = erro.ValorMascarado,
            ["caminhoExemplo"] = detalhado.Caminho,
            ["respostas"] = detalhado.Respostas,
            ["ocorrencias"] = detalhado.Ocorrencias,
        };
    }

    private static JsonObject CorpoDaResposta(PosicaoDaResposta posicao, string origem, DateTimeOffset disponivelAte, JsonNode? corpo, IReadOnlyList<string> destaques) => new()
    {
        ["fapiInteractionId"] = posicao.TraceId,
        ["role"] = posicao.Role,
        ["origem"] = origem,
        ["mascarado"] = true,
        ["disponivelAte"] = FormatoDoAlerta.Instante(disponivelAte),
        ["destaques"] = new JsonArray([.. destaques.Select(d => (JsonNode)d)]),
        ["corpo"] = corpo,
    };

    /// <summary>O corpo do evento com a máscara vigente; o texto que não é JSON sai mascarado inteiro (RN41, RN42).</summary>
    private static JsonNode? CorpoDoEvento(byte[] evento, ConfiguracaoDaMascara? mascara)
    {
        JsonElement raiz;
        using (var documento = JsonDocument.Parse(evento))
        {
            raiz = documento.RootElement.Clone();
        }

        if (!raiz.TryGetProperty("body", out var corpo) || corpo.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        // Sem máscara, só para o corpo bruto (RN46).
        var mascarador = mascara is null ? null : new Mascarador(mascara);
        if (corpo.ValueKind == JsonValueKind.String)
        {
            try
            {
                using var embutido = JsonDocument.Parse(corpo.GetString()!);
                var raizEmbutida = embutido.RootElement.Clone();
                return mascarador is null ? JsonNode.Parse(raizEmbutida.GetRawText()) : mascarador.MascararPayload(raizEmbutida);
            }
            catch (JsonException)
            {
                return mascarador is null ? corpo.GetString() : Mascarador.MascararTexto(corpo.GetString()!);
            }
        }

        return mascarador is null ? JsonNode.Parse(corpo.GetRawText()) : mascarador.MascararPayload(corpo);
    }

    private static IResult NaoEncontrado(HttpContext contexto, string titulo) =>
        Problemas.Criar(contexto, StatusCodes.Status404NotFound, "nao-encontrado", titulo);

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
