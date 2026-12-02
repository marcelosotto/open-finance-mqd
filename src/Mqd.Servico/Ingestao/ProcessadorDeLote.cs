using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mqd.Dominio.Amostras;
using Mqd.Dominio.Regua;
using Mqd.Dominio.Validacao;
using Mqd.Validacao;

namespace Mqd.Servico.Ingestao;

/// <summary>Uma mensagem lida do log, com a posição para a investigação (ADR-009, M-02).</summary>
public sealed record MensagemDoLog(string Topico, int Particao, long Offset, byte[] Valor);

/// <summary>
/// Um erro de uma resposta inválida que pode virar amostra (RN43) e interação guardada (RN29), se a cota da hora deixar.
/// </summary>
public sealed record CandidataDoErro(ErroNaHora Erro, JsonObject Amostra, JsonObject Interacao);

/// <summary>As linhas de um lote para o ClickHouse.</summary>
public sealed record LinhasDoLote(IReadOnlyList<JsonObject> Validacoes, IReadOnlyList<JsonObject> Erros, int Malformados)
{
    public IReadOnlyList<CandidataDoErro> Candidatas { get; init; } = [];
}

/// <summary>
/// Valida um lote de <c>resposta.capturada</c> com a spec 002 e monta as linhas de <c>validacoes</c> e
/// <c>erros_validacao</c>. Um evento que não dá para ler é contado e pulado, sem travar a partição.
/// </summary>
public sealed class ProcessadorDeLote(IReguaAtiva regua, string commitDasSpecs, ValidadorDeResposta validador, OpcoesDoMqd opcoes, TimeProvider tempo)
{
    public LinhasDoLote Processar(IEnumerable<MensagemDoLog> mensagens)
    {
        ArgumentNullException.ThrowIfNull(mensagens);
        var validacoes = new List<JsonObject>();
        var erros = new List<JsonObject>();
        var candidatas = new List<CandidataDoErro>();
        var malformados = 0;
        foreach (var mensagem in mensagens)
        {
            if (Processar(mensagem) is not var (validacao, linhasDeErro, candidatasDaResposta))
            {
                malformados++;
                continue;
            }

            validacoes.Add(validacao);
            erros.AddRange(linhasDeErro);
            candidatas.AddRange(candidatasDaResposta);
        }

        return new LinhasDoLote(validacoes, erros, malformados) { Candidatas = candidatas };
    }

    private (JsonObject, IReadOnlyList<JsonObject>, IReadOnlyList<CandidataDoErro>)? Processar(MensagemDoLog mensagem)
    {
        JsonDocument documento;
        try
        {
            documento = JsonDocument.Parse(mensagem.Valor);
        }
        catch (JsonException)
        {
            return null;
        }

        using (documento)
        {
            var evento = documento.RootElement;
            if (evento.ValueKind != JsonValueKind.Object
                || Texto(evento, "fapiInteractionId") is not { Length: > 0 } fapi
                || Texto(evento, "role") is not ("CLIENT" or "SERVER")
                || Instante(evento, "timestamp") is not { } quando)
            {
                return null;
            }

            var role = Codigos.RoleDe(Texto(evento, "role")!);
            var resultado = Validar(evento, role, fapi);
            var contraparte = role == Role.Server ? Texto(evento, "clientOrgId") : Texto(evento, "serverOrgId");
            var familia = Familia(evento);
            var validadoEm = Milissegundos(tempo.GetUtcNow());
            var timestamp = Milissegundos(quando);
            var gravarPseudonimos = opcoes.GravarPseudonimos;
            var validacao = new JsonObject
            {
                ["trace_id"] = fapi,
                ["event_id"] = Texto(evento, "eventId") ?? "",
                ["validado_em"] = validadoEm,
                ["timestamp"] = timestamp,
                ["role"] = Codigos.De(role),
                ["source"] = Texto(evento, "source") ?? "",
                ["environment"] = Texto(evento, "environment") ?? "",
                ["client_org_id"] = Texto(evento, "clientOrgId") ?? "",
                ["server_org_id"] = Texto(evento, "serverOrgId") ?? "",
                ["contraparte"] = contraparte ?? "",
                ["familia"] = familia,
                ["endpoint"] = Texto(evento, "endpoint") ?? "",
                ["versao_api"] = Texto(evento, "apiVersion") ?? "",
                ["regua_id"] = resultado.ReguaId,
                ["commit_specs"] = commitDasSpecs,
                ["schema_hash"] = resultado.SchemaHash ?? "",
                ["versao_spec"] = resultado.VersaoSpec ?? "",
                ["no_escopo_oficial"] = resultado.NoEscopoOficial == true ? 1 : 0,
                ["resultado"] = Codigos.De(resultado.Resultado),
                ["motivo"] = resultado.Motivo is { } motivo ? Codigos.De(motivo) : "",
                ["registros"] = resultado.Registros,
                ["erros_schema"] = resultado.Erros.Count(e => e.Origem == OrigemDaRegra.Schema),
                ["erros_negocio"] = resultado.Erros.Count(e => e.Origem == OrigemDaRegra.Business),
                ["erros_cabecalho"] = resultado.Erros.Count(e => e.Origem == OrigemDaRegra.Header),
                ["erros_paginacao"] = 0,
                ["custo_us"] = resultado.CustoMicros,
                ["consent_id"] = Texto(evento, "consentId") ?? "",
                ["document_hash"] = gravarPseudonimos ? Texto(evento, "documentHash") ?? "" : "",
                ["account_hash"] = gravarPseudonimos ? Texto(evento, "accountHash") ?? "" : "",
                ["hmac_key_version"] = gravarPseudonimos ? Texto(evento, "hmacKeyVersion") ?? "" : "",
                ["log_topico"] = mensagem.Topico,
                ["log_particao"] = mensagem.Particao,
                ["log_offset"] = mensagem.Offset,
            };
            var linhasDeErro = resultado.Erros.Select(e => new JsonObject
            {
                ["trace_id"] = fapi,
                ["validado_em"] = validadoEm,
                ["timestamp"] = timestamp,
                ["role"] = Codigos.De(role),
                ["contraparte"] = contraparte ?? "",
                ["familia"] = familia,
                ["endpoint"] = Texto(evento, "endpoint") ?? "",
                ["versao_api"] = Texto(evento, "apiVersion") ?? "",
                ["origem_regra"] = Codigos.De(e.Origem),
                ["campo"] = e.Campo,
                ["tipo_oficial"] = e.TipoOficial,
                ["palavra_chave"] = e.PalavraChave,
                ["ocorrencias"] = e.Ocorrencias,
                ["caminho_exemplo"] = e.CaminhoDeExemplo,
                ["valor_mascarado"] = e.ValorMascarado,
                ["esperado"] = e.Esperado,
            }).ToList();
            return (validacao, linhasDeErro, Candidatas(resultado, role, contraparte ?? "", quando, validacao));
        }
    }

    /// <summary>Só resposta inválida com payload mascarado vira amostra: a válida grava só o resultado (modelo de dados).</summary>
    private static List<CandidataDoErro> Candidatas(ResultadoDaValidacao resultado, Role role, string contraparte, DateTimeOffset quando, JsonObject validacao)
    {
        if (resultado.PayloadMascarado is not { } payload)
        {
            return [];
        }

        var endpoint = validacao["endpoint"]!.GetValue<string>();
        return resultado.Erros.Select(e =>
        {
            var erro = ErroNaHora.De(role, contraparte, endpoint, e, quando);
            var hora = Milissegundos(erro.Hora);
            var comum = new JsonObject
            {
                ["trace_id"] = validacao["trace_id"]!.GetValue<string>(),
                ["timestamp"] = validacao["timestamp"]!.GetValue<string>(),
                ["hora"] = hora,
                ["role"] = Codigos.De(role),
                ["contraparte"] = contraparte,
                ["endpoint"] = endpoint,
                ["origem_regra"] = Codigos.De(e.Origem),
                ["campo"] = e.Campo,
                ["tipo_oficial"] = e.TipoOficial,
            };
            var amostra = (JsonObject)comum.DeepClone();
            amostra["validado_em"] = validacao["validado_em"]!.GetValue<string>();
            amostra["familia"] = validacao["familia"]!.GetValue<string>();
            amostra["versao_api"] = validacao["versao_api"]!.GetValue<string>();
            amostra["payload_mascarado"] = payload;
            return new CandidataDoErro(erro, amostra, comum);
        }).ToList();
    }

    private ResultadoDaValidacao Validar(JsonElement evento, Role role, string fapi)
    {
        var endpoint = Texto(evento, "endpoint") ?? "";
        if (!endpoint.StartsWith("/open-banking/", StringComparison.Ordinal) || endpoint.Contains('?', StringComparison.Ordinal))
        {
            // Endpoint desconhecido para a biblioteca: não há schema a escolher (RN16).
            return new ResultadoDaValidacao { Resultado = Resultado.NotValidated, Motivo = MotivoNaoValidado.NoSchema, ReguaId = regua.ReguaId };
        }

        return validador.Validar(new RespostaCapturada
        {
            Role = role,
            Endpoint = new EndpointTemplate(endpoint),
            ApiVersion = Texto(evento, "apiVersion") ?? "",
            Family = Texto(evento, "family") ?? "",
            FrequencyClass = Texto(evento, "frequencyClass") ?? "",
            FapiInteractionId = fapi,
            ReceivedFapiInteractionId = Texto(evento, "receivedFapiInteractionId") ?? "",
            Query = Texto(evento, "query") ?? "",
            Body = Corpo(evento),
            BodyBytes = evento.TryGetProperty("bodyBytes", out var tamanho) && tamanho.TryGetInt64(out var bytes) ? bytes : 0,
            BodySkipReason = Texto(evento, "bodySkipReason"),
        });
    }

    /// <summary>
    /// A família oficial do endpoint, da régua (<c>accounts</c>), quando há schema; senão, a que veio no evento. A
    /// biblioteca de captura manda o nome do catálogo dela (<c>Contas</c>), e o contrato da API e o BFF usam o oficial.
    /// </summary>
    private string Familia(JsonElement evento)
    {
        var endpoint = Texto(evento, "endpoint") ?? "";
        var oficial = endpoint.StartsWith("/open-banking/", StringComparison.Ordinal) && !endpoint.Contains('?', StringComparison.Ordinal)
            ? regua.Buscar(new EndpointTemplate(endpoint), Texto(evento, "apiVersion") ?? "")?.Family
            : null;
        return oficial ?? Texto(evento, "family") ?? "";
    }

    /// <summary>O corpo vem como JSON embutido; um texto é tratado como o corpo cru, para dar <c>not_json</c> quando for.</summary>
    private static ReadOnlyMemory<byte>? Corpo(JsonElement evento) =>
        !evento.TryGetProperty("body", out var corpo) || corpo.ValueKind == JsonValueKind.Null ? null
        : corpo.ValueKind == JsonValueKind.String ? Encoding.UTF8.GetBytes(corpo.GetString()!)
        : Encoding.UTF8.GetBytes(corpo.GetRawText());

    private static string? Texto(JsonElement evento, string campo) =>
        evento.TryGetProperty(campo, out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString() : null;

    private static DateTimeOffset? Instante(JsonElement evento, string campo) =>
        Texto(evento, campo) is { } texto && DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var valor) ? valor : null;

    /// <summary>Data-hora no formato que o ClickHouse lê em <c>DateTime64(3)</c>.</summary>
    private static string Milissegundos(DateTimeOffset instante) =>
        instante.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
}
