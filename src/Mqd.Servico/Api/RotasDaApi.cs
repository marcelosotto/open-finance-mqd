using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Mqd.Servico.Armazenamento;

namespace Mqd.Servico.Api;

/// <summary>
/// As rotas da API do Validador MQD desta spec (ADR-009, contrato openapi/validador-mqd.yaml): validação por
/// <c>fapiInteractionId</c>, busca do Atendimento, erros de qualidade e as sondas. As demais respondem 501 até as specs
/// que as entregam. Só o BFF chama, com o token de serviço (RN82).
/// </summary>
public static class RotasDaApi
{
    public const int LimitePadrao = 100;
    public const int LimiteMaximo = 500;
    public static readonly TimeSpan JanelaMaxima = TimeSpan.FromDays(90);

    private static readonly string[] Criterios = ["documentHashes", "accountHashes", "consentId", "fapiInteractionId"];

    public static void Mapear(IEndpointRouteBuilder rotas, Func<CancellationToken, Task<bool>> logPronto)
    {
        rotas.MapGet("/saude/vivo", () => Results.Ok(new { estado = "vivo" }));
        rotas.MapGet("/saude/pronto", async (HttpContext contexto, ILeituraDeResultados leitura) =>
        {
            var clickHouse = await leitura.Disponivel(contexto.RequestAborted).ConfigureAwait(false);
            var kafka = await logPronto(contexto.RequestAborted).ConfigureAwait(false);
            return clickHouse && kafka
                ? Results.Ok(new { estado = "pronto", clickHouse, kafka })
                : Problemas.Criar(contexto, StatusCodes.Status503ServiceUnavailable, "nao-pronto", "Dependência indisponível", $"clickHouse={clickHouse}, kafka={kafka}");
        });

        var api = rotas.MapGroup("/api/v1").AddEndpointFilter(async (contexto, proximo) =>
        {
            var opcoes = contexto.HttpContext.RequestServices.GetService(typeof(OpcoesDoMqd)) as OpcoesDoMqd;
            if (!Problemas.Autenticado(contexto.HttpContext.Request, opcoes?.TokenDeServico ?? ""))
            {
                return Problemas.Criar(contexto.HttpContext, StatusCodes.Status401Unauthorized, "sem-credencial", "Sem credencial");
            }

            return QuemPede.Conferir(contexto.HttpContext) ?? await proximo(contexto).ConfigureAwait(false);
        });
        api.MapGet("/validacoes/{fapiInteractionId}", ObterValidacao);
        api.MapPost("/validacoes/consultas", ConsultarValidacoes);
        api.MapGet("/erros", ListarErros);
        RotasDosIndicadores.Mapear(api);
        RotasDaInvestigacao.Mapear(api);
        RotasDaConfiguracao.Mapear(api);
        RotasDaOperacao.Mapear(api);
        RotasDoRetorno.Mapear(api);
        api.Map("/{**resto}", (HttpContext contexto) =>
            Problemas.Criar(contexto, StatusCodes.Status501NotImplemented, "nao-implementado", "Ainda não implementado", "Esta rota entra numa spec seguinte (docs/07-gerenciamento/sequencia-de-specs.md)."));
    }

    private static async Task<IResult> ObterValidacao(string fapiInteractionId, string? role, HttpContext contexto, ILeituraDeResultados leitura, Configuracao.ConfiguracaoVigente vigente, TimeProvider tempo)
    {
        if (role is not (null or "CLIENT" or "SERVER"))
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "parametro-invalido", "role inválido");
        }

        var linhas = await Ler(contexto, () => leitura.Validacoes(fapiInteractionId, role, contexto.RequestAborted)).ConfigureAwait(false);
        if (linhas is null)
        {
            return Indisponivel(contexto);
        }

        if (linhas.Count == 0)
        {
            return Problemas.Criar(contexto, StatusCodes.Status404NotFound, "nao-encontrado", "Validação não encontrada");
        }

        if (linhas.Count > 1)
        {
            return Problemas.Criar(contexto, StatusCodes.Status409Conflict, "role-ambiguo", "O fapiInteractionId existe nos dois papéis; informe role");
        }

        var linha = linhas[0];
        var erros = await leitura.ErrosDaValidacao(fapiInteractionId, linha["role"]!.GetValue<string>(), contexto.RequestAborted).ConfigureAwait(false);
        var detalhe = Resumo(linha);
        detalhe["regua"] = new JsonObject
        {
            ["reguaId"] = linha["regua_id"]!.GetValue<string>(),
            ["commitSpecs"] = linha["commit_specs"]!.GetValue<string>(),
            ["schemaHash"] = linha["schema_hash"]!.GetValue<string>(),
            ["versaoSpec"] = linha["versao_spec"]!.GetValue<string>(),
        };
        // O corpo sai da amostra ou do log até o fim da maior retenção; depois, a resposta inválida avisa (RN44, UC08).
        var disponivelAte = RotasDaInvestigacao.CorpoDisponivelAte(DateTimeOffset.FromUnixTimeMilliseconds(ClienteClickHouse.Inteiro(linha["ts"])), vigente.Atual.Retencao);
        var expirado = tempo.GetUtcNow() >= disponivelAte;
        detalhe["corpoDisponivelAte"] = expirado ? null : Avaliacao.FormatoDoAlerta.Instante(disponivelAte);
        detalhe["avisos"] = expirado && linha["resultado"]!.GetValue<string>() == "invalid" ? new JsonArray(RotasDaInvestigacao.AvisoDeAmostraExpirada) : new JsonArray();
        detalhe["erros"] = new JsonArray(erros.Select(e => (JsonNode)new JsonObject
        {
            ["origemRegra"] = e["origem_regra"]!.GetValue<string>(),
            ["campo"] = e["campo"]!.GetValue<string>(),
            ["tipoOficial"] = e["tipo_oficial"]!.GetValue<string>(),
            ["palavraChave"] = e["palavra_chave"]!.GetValue<string>(),
            ["ocorrencias"] = ClienteClickHouse.Inteiro(e["ocorrencias"]),
            ["caminhoExemplo"] = e["caminho_exemplo"]!.GetValue<string>(),
            ["valorMascarado"] = e["valor_mascarado"]!.GetValue<string>(),
            ["esperado"] = e["esperado"]!.GetValue<string>(),
        }).ToArray());
        return Results.Json(detalhe);
    }

    private static async Task<IResult> ConsultarValidacoes(HttpContext contexto, ILeituraDeResultados leitura, OpcoesDoMqd opcoes, Estado.IRepositorioDeEstado estado, TimeProvider tempo)
    {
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

        var (criterio, erros, indisponivel) = ConferenciaDaConsulta.Conferir(corpo, opcoes.GravarPseudonimos);
        if (indisponivel)
        {
            return Problemas.Criar(contexto, StatusCodes.Status422UnprocessableEntity, "criterio-indisponivel", "Critério indisponível", "A gravação de pseudônimos está desligada nesta implantação (RN17, RN18).");
        }

        if (criterio is null)
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "pedido-invalido", "Consulta inválida", erros: erros);
        }

        var linhas = await Ler(contexto, () => leitura.Consultar(criterio, contexto.RequestAborted)).ConfigureAwait(false);
        if (linhas is null)
        {
            return Indisponivel(contexto);
        }

        if (criterio.Tipo is "documentHashes" or "accountHashes")
        {
            // Quem buscou, o tipo do critério e quantas linhas voltaram; nunca o hash (RN84).
            var cabecalhos = contexto.Request.Headers;
            var depois = new JsonObject
            {
                ["criterio"] = criterio.Tipo,
                ["de"] = Avaliacao.FormatoDoAlerta.Instante(criterio.De),
                ["ate"] = Avaliacao.FormatoDoAlerta.Instante(criterio.Ate),
                ["linhas"] = Math.Min(linhas.Count, criterio.Limite),
            };
            try
            {
                await estado.Registrar(
                    new Estado.EntradaDoHistorico(
                        tempo.GetUtcNow(), "consulta-por-pseudonimo", Guid.NewGuid().ToString("N"), "busca", null, depois.ToJsonString(),
                        cabecalhos["X-Usuario"].ToString(), cabecalhos["X-Perfil"].ToString(), "", cabecalhos[QuemPede.Correlacao].ToString()),
                    contexto.RequestAborted).ConfigureAwait(false);
            }
            catch (Exception erro) when (erro is MongoDB.Driver.MongoException or TimeoutException)
            {
                return Indisponivel(contexto);
            }
        }

        var proximo = linhas.Count > criterio.Limite ? Cursor(criterio.Deslocamento + criterio.Limite) : null;
        return Results.Json(new JsonObject
        {
            ["itens"] = new JsonArray(linhas.Take(criterio.Limite).Select(l => (JsonNode)Resumo(l)).ToArray()),
            ["proximoCursor"] = proximo,
        });
    }

    private static async Task<IResult> ListarErros(string? role, string? contraparte, string? endpoint, string? estado, DateTimeOffset? de, DateTimeOffset? ate, string? ordem, int? limite, string? cursor, HttpContext contexto, ILeituraDeResultados leitura, Estado.IRepositorioDeEstado repositorio, TimeProvider tempo)
    {
        if (role is not (null or "CLIENT" or "SERVER") || estado is not (null or "novo" or "ativo" or "resolvido" or "reaberto") || ordem is not (null or "recentes" or "impacto")
            || (de is { } inicio && ate is { } fim && fim <= inicio) || limite is < 1 or > LimiteMaximo || DeslocamentoDo(cursor) is not { } deslocamento)
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "parametro-invalido", "Parâmetro inválido");
        }

        var tamanho = limite ?? LimitePadrao;
        var linhas = await Ler(contexto, () => leitura.Erros(new FiltroDosErros(role, contraparte, endpoint, de, ate, ordem == "impacto"), tamanho, deslocamento, contexto.RequestAborted)).ConfigureAwait(false);
        if (linhas is null)
        {
            return Indisponivel(contexto);
        }

        var agora = tempo.GetUtcNow();
        IReadOnlyDictionary<string, Dominio.Ciclo.SituacaoDoErro> situacoes;
        try
        {
            situacoes = await repositorio.Erros(contexto.RequestAborted).ConfigureAwait(false);
        }
        catch (Exception erro) when (erro is MongoDB.Driver.MongoException or TimeoutException)
        {
            return Indisponivel(contexto);
        }

        var itens = linhas.Take(tamanho).Select(l =>
        {
            var primeira = DateTimeOffset.FromUnixTimeMilliseconds(ClienteClickHouse.Inteiro(l["primeira"]));
            var chave = LeituraDeResultados.Chave(l);
            return new JsonObject
            {
                ["chave"] = chave,
                ["role"] = l["role"]!.GetValue<string>(),
                ["contraparte"] = l["contraparte"]!.GetValue<string>(),
                ["endpoint"] = l["endpoint"]!.GetValue<string>(),
                ["origemRegra"] = l["origem_regra"]!.GetValue<string>(),
                ["campo"] = l["campo"]!.GetValue<string>(),
                ["tipoOficial"] = l["tipo_oficial"]!.GetValue<string>(),
                // O estado do avaliador (RN61); antes da primeira avaliação, novo nas primeiras 24 horas e ativo depois.
                ["estado"] = situacoes.TryGetValue(chave, out var situacao) ? Estado.TextosDoEstado.De(situacao.Estado) : agora - primeira < TimeSpan.FromHours(24) ? "novo" : "ativo",
                ["primeiraVez"] = Instante(l["primeira"]),
                ["ultimaVez"] = Instante(l["ultima"]),
                ["primeiraEvidencia"] = l["evidencia"]!.GetValue<string>(),
                ["respostas"] = ClienteClickHouse.Inteiro(l["respostas"]),
                ["ocorrencias"] = ClienteClickHouse.Inteiro(l["ocorrencias"]),
            };
        }).Where(e => estado is null || e["estado"]!.GetValue<string>() == estado).ToList();
        return Results.Json(new JsonObject
        {
            ["itens"] = new JsonArray(itens.Select(i => (JsonNode)i).ToArray()),
            ["proximoCursor"] = linhas.Count > tamanho ? Cursor(deslocamento + tamanho) : null,
        });
    }

    private static JsonObject Resumo(JsonObject l) => new()
    {
        ["fapiInteractionId"] = l["trace_id"]!.GetValue<string>(),
        ["timestamp"] = Instante(l["ts"]),
        ["validadoEm"] = Instante(l["vem"]),
        ["role"] = l["role"]!.GetValue<string>(),
        ["source"] = l["source"]!.GetValue<string>(),
        ["clientOrgId"] = l["client_org_id"]!.GetValue<string>(),
        ["serverOrgId"] = l["server_org_id"]!.GetValue<string>(),
        ["family"] = l["familia"]!.GetValue<string>(),
        ["endpoint"] = l["endpoint"]!.GetValue<string>(),
        ["apiVersion"] = l["versao_api"]!.GetValue<string>(),
        ["consentId"] = l["consent_id"]!.GetValue<string>() is { Length: > 0 } consentimento ? consentimento : null,
        ["resultado"] = l["resultado"]!.GetValue<string>(),
        ["motivo"] = l["motivo"]!.GetValue<string>() is { Length: > 0 } motivo ? motivo : null,
        ["errosSchema"] = ClienteClickHouse.Inteiro(l["erros_schema"]),
        ["errosNegocio"] = ClienteClickHouse.Inteiro(l["erros_de_negocio"]),
        ["errosCabecalho"] = ClienteClickHouse.Inteiro(l["erros_cabecalho"]),
    };

    private static string Instante(JsonNode? milissegundos) =>
        DateTimeOffset.FromUnixTimeMilliseconds(ClienteClickHouse.Inteiro(milissegundos)).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    internal static string Cursor(int deslocamento) => Convert.ToBase64String(BitConverter.GetBytes(deslocamento));

    internal static int? DeslocamentoDo(string? cursor)
    {
        if (cursor is null)
        {
            return 0;
        }

        Span<byte> bytes = stackalloc byte[8];
        return Convert.TryFromBase64String(cursor, bytes, out var lidos) && lidos == 4 && BitConverter.ToInt32(bytes[..4]) is >= 0 and var valor ? valor : null;
    }

    private static async Task<IReadOnlyList<JsonObject>?> Ler(HttpContext contexto, Func<Task<IReadOnlyList<JsonObject>>> leitura)
    {
        _ = contexto;
        try
        {
            return await leitura().ConfigureAwait(false);
        }
        catch (Exception erro) when (erro is HttpRequestException or ClickHouseException)
        {
            return null;
        }
    }

    private static IResult Indisponivel(HttpContext contexto)
    {
        contexto.Response.Headers.RetryAfter = "5";
        return Problemas.Criar(contexto, StatusCodes.Status503ServiceUnavailable, "banco-indisponivel", "Banco de resultados indisponível");
    }

    /// <summary>A conferência do corpo da consulta (M-03, RN84): um critério, janela de até 90 dias.</summary>
    internal static class ConferenciaDaConsulta
    {
        public static (CriterioDaConsulta? Criterio, List<object> Erros, bool Indisponivel) Conferir(JsonObject corpo, bool pseudonimosLigados)
        {
            var erros = new List<object>();
            var presentes = Criterios.Where(c => corpo[c] is not null).ToList();
            if (presentes.Count != 1)
            {
                erros.Add(new { campo = "criterio", mensagem = "Informe exatamente um critério: documentHashes, accountHashes, consentId ou fapiInteractionId." });
                return (null, erros, false);
            }

            var tipo = presentes[0];
            if (tipo is "documentHashes" or "accountHashes" && !pseudonimosLigados)
            {
                return (null, erros, true);
            }

            var valores = Valores(corpo[tipo]!, tipo, erros);
            var de = Data(corpo, "de", erros);
            var ate = Data(corpo, "ate", erros);
            if (de is not null && ate is not null && (ate <= de || ate - de > JanelaMaxima))
            {
                erros.Add(new { campo = "ate", mensagem = "A janela vai de 'de' (incluso) a 'ate' (excluso), com até 90 dias." });
            }

            var role = corpo["role"] is JsonValue r && r.TryGetValue<string>(out var papel) ? papel : null;
            if (corpo["role"] is not null && role is not ("CLIENT" or "SERVER"))
            {
                erros.Add(new { campo = "role", mensagem = "CLIENT ou SERVER." });
            }

            var limite = corpo["limite"] is JsonValue l && l.TryGetValue<int>(out var n) ? n : LimitePadrao;
            if (limite is < 1 or > LimiteMaximo)
            {
                erros.Add(new { campo = "limite", mensagem = "De 1 a 500." });
            }

            var cursor = corpo["cursor"] is JsonValue c && c.TryGetValue<string>(out var texto) ? texto : null;
            if (DeslocamentoDo(cursor) is not { } deslocamento)
            {
                erros.Add(new { campo = "cursor", mensagem = "Cursor inválido." });
                deslocamento = 0;
            }

            return erros.Count > 0 || valores is null || de is null || ate is null
                ? (null, erros, false)
                : (new CriterioDaConsulta(tipo, valores, de.Value, ate.Value, role, limite, deslocamento), erros, false);
        }

        private static List<string>? Valores(JsonNode no, string tipo, List<object> erros)
        {
            if (tipo is "consentId" or "fapiInteractionId")
            {
                if (no is JsonValue valor && valor.TryGetValue<string>(out var texto) && texto.Length > 0)
                {
                    return [texto];
                }

                erros.Add(new { campo = tipo, mensagem = "Texto não vazio." });
                return null;
            }

            if (no is not JsonArray lista || lista.Count is 0 or > 5
                || lista.Any(i => i?["hash"] is not JsonValue || i["hmacKeyVersion"] is not JsonValue))
            {
                erros.Add(new { campo = tipo, mensagem = "De 1 a 5 itens com hash e hmacKeyVersion." });
                return null;
            }

            return lista.Select(i => $"{i!["hash"]!.GetValue<string>()}|{i["hmacKeyVersion"]!.GetValue<string>()}").ToList();
        }

        private static DateTimeOffset? Data(JsonObject corpo, string campo, List<object> erros)
        {
            if (corpo[campo] is JsonValue valor && valor.TryGetValue<string>(out var texto)
                && DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var data))
            {
                return data;
            }

            erros.Add(new { campo, mensagem = "Data-hora UTC em ISO 8601." });
            return null;
        }
    }
}
