using System.Globalization;
using System.Text.Json.Nodes;
using Mqd.Servico.Armazenamento;

namespace Mqd.Servico.Api;

/// <summary>O critério de <c>POST /api/v1/validacoes/consultas</c>, já conferido.</summary>
public sealed record CriterioDaConsulta(string Tipo, IReadOnlyList<string> Valores, DateTimeOffset De, DateTimeOffset Ate, string? Role, int Limite, int Deslocamento);

/// <summary>
/// O recorte da lista de erros: papel, contraparte, endpoint e o período das ocorrências; com <c>PorImpacto</c>, os erros
/// que mais respostas tiraram da nota vêm primeiro (spec 012).
/// </summary>
public sealed record FiltroDosErros(string? Role = null, string? Contraparte = null, string? Endpoint = null, DateTimeOffset? De = null, DateTimeOffset? Ate = null, bool PorImpacto = false);

/// <summary>As leituras das validações e dos erros pela API, nas colunas de <c>validacoes</c> e <c>erros_validacao</c>.</summary>
public interface ILeituraDeResultados
{
    Task<IReadOnlyList<JsonObject>> Validacoes(string fapiInteractionId, string? role, CancellationToken cancelamento);

    Task<IReadOnlyList<JsonObject>> ErrosDaValidacao(string fapiInteractionId, string role, CancellationToken cancelamento);

    Task<IReadOnlyList<JsonObject>> Erros(FiltroDosErros filtro, int limite, int deslocamento, CancellationToken cancelamento);

    Task<IReadOnlyList<JsonObject>> Consultar(CriterioDaConsulta criterio, CancellationToken cancelamento);

    Task<bool> Disponivel(CancellationToken cancelamento);
}

/// <summary>As leituras da API no ClickHouse, sempre com <c>FINAL</c> para a deduplicação por <c>trace_id</c>.</summary>
public sealed class LeituraDeResultados(ClienteClickHouse clickHouse, OpcoesDoMqd opcoes) : ILeituraDeResultados
{
    private static readonly string[] ColunasDaChave = ["role", "contraparte", "endpoint", "origem_regra", "campo", "tipo_oficial"];

    private const string ColunasDoResumo = """
        trace_id, toUnixTimestamp64Milli(timestamp) AS ts, toUnixTimestamp64Milli(validado_em) AS vem, role, source,
        client_org_id, server_org_id, familia, endpoint, versao_api, consent_id, resultado, motivo,
        erros_schema, erros_negocio + erros_paginacao AS erros_de_negocio, erros_cabecalho, regua_id, commit_specs, schema_hash, versao_spec
        """;

    public async Task<IReadOnlyList<JsonObject>> Validacoes(string fapiInteractionId, string? role, CancellationToken cancelamento)
    {
        var parametros = new Dictionary<string, string> { ["id"] = fapiInteractionId };
        var filtro = "trace_id = {id:String}";
        if (role is not null)
        {
            parametros["role"] = role;
            filtro += " AND role = {role:String}";
        }

        return await clickHouse.Consultar($"SELECT {ColunasDoResumo} FROM {clickHouse.Banco}.validacoes FINAL WHERE {filtro} ORDER BY role", parametros, cancelamento).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<JsonObject>> ErrosDaValidacao(string fapiInteractionId, string role, CancellationToken cancelamento) =>
        await clickHouse.Consultar(
            $"""
            SELECT origem_regra, campo, tipo_oficial, palavra_chave, ocorrencias, caminho_exemplo, valor_mascarado, esperado
            FROM {clickHouse.Banco}.erros_validacao FINAL
            WHERE trace_id = {"{id:String}"} AND role = {"{role:String}"}
            ORDER BY origem_regra, campo, tipo_oficial
            """,
            new Dictionary<string, string> { ["id"] = fapiInteractionId, ["role"] = role },
            cancelamento).ConfigureAwait(false);

    /// <summary>Os erros de qualidade (RN60, RN62): papel × contraparte × endpoint × origem × campo × tipo.</summary>
    public async Task<IReadOnlyList<JsonObject>> Erros(FiltroDosErros filtro, int limite, int deslocamento, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var parametros = new Dictionary<string, string>
        {
            ["limite"] = (limite + 1).ToString(CultureInfo.InvariantCulture),
            ["deslocamento"] = deslocamento.ToString(CultureInfo.InvariantCulture),
        };
        var filtros = new List<string> { "1" };
        Filtrar(filtros, parametros, "role", filtro.Role);
        Filtrar(filtros, parametros, "contraparte", filtro.Contraparte);
        Filtrar(filtros, parametros, "endpoint", filtro.Endpoint);
        if (!string.IsNullOrEmpty(opcoes.Indicadores.InstituicaoPropria))
        {
            parametros["propria"] = opcoes.Indicadores.InstituicaoPropria;
            filtros.Add("NOT (role = 'CLIENT' AND contraparte = {propria:String})");
        }

        if (filtro.De is { } de)
        {
            parametros["de"] = de.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            filtros.Add("timestamp >= parseDateTime64BestEffort({de:String}, 3, 'UTC')");
        }

        if (filtro.Ate is { } ate)
        {
            parametros["ate"] = ate.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            filtros.Add("timestamp < parseDateTime64BestEffort({ate:String}, 3, 'UTC')");
        }

        var ordem = filtro.PorImpacto ? "respostas DESC, ultima DESC" : "ultima DESC";
        return await clickHouse.Consultar(
            $"""
            SELECT role, contraparte, endpoint, origem_regra, campo, tipo_oficial,
                   toUnixTimestamp64Milli(min(timestamp)) AS primeira, toUnixTimestamp64Milli(max(timestamp)) AS ultima,
                   argMin(trace_id, timestamp) AS evidencia, sum(ocorrencias) AS ocorrencias, count() AS respostas
            FROM {clickHouse.Banco}.erros_validacao FINAL
            WHERE {string.Join(" AND ", filtros)}
            GROUP BY role, contraparte, endpoint, origem_regra, campo, tipo_oficial
            ORDER BY {ordem}, role, contraparte, endpoint, origem_regra, campo, tipo_oficial
            LIMIT {"{limite:UInt32}"} OFFSET {"{deslocamento:UInt32}"}
            """,
            parametros,
            cancelamento).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<JsonObject>> Consultar(CriterioDaConsulta criterio, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(criterio);
        var parametros = new Dictionary<string, string>
        {
            ["de"] = criterio.De.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
            ["ate"] = criterio.Ate.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
            ["limite"] = (criterio.Limite + 1).ToString(CultureInfo.InvariantCulture),
            ["deslocamento"] = criterio.Deslocamento.ToString(CultureInfo.InvariantCulture),
            ["valores"] = ClienteClickHouse.Lista(criterio.Valores),
        };
        var filtros = new List<string>
        {
            "timestamp >= parseDateTime64BestEffort({de:String}, 3, 'UTC')",
            "timestamp < parseDateTime64BestEffort({ate:String}, 3, 'UTC')",
            // Os trace_id da chave saem de busca_validacoes, pela ordem da tabela (research R2 da spec 010, RNF14).
            $$"""
            (role, trace_id) IN (
                SELECT role, trace_id FROM {{clickHouse.Banco}}.busca_validacoes
                WHERE tipo_chave = {tipo:String}
                  AND has({valores:Array(String)}, if(hmac_key_version = '', chave, concat(chave, '|', hmac_key_version)))
                  AND timestamp >= parseDateTime64BestEffort({de:String}, 3, 'UTC') AND timestamp < parseDateTime64BestEffort({ate:String}, 3, 'UTC'))
            """,
        };
        parametros["tipo"] = criterio.Tipo switch
        {
            "documentHashes" => "document_hash",
            "accountHashes" => "account_hash",
            "consentId" => "consent_id",
            _ => "fapi_interaction_id",
        };
        Filtrar(filtros, parametros, "role", criterio.Role);
        return await clickHouse.Consultar(
            $"SELECT {ColunasDoResumo} FROM {clickHouse.Banco}.validacoes FINAL WHERE {string.Join(" AND ", filtros)} ORDER BY timestamp DESC, trace_id, role LIMIT {{limite:UInt32}} OFFSET {{deslocamento:UInt32}}",
            parametros,
            cancelamento).ConfigureAwait(false);
    }

    public async Task<bool> Disponivel(CancellationToken cancelamento)
    {
        try
        {
            await clickHouse.Consultar("SELECT 1 AS ok", new Dictionary<string, string>(), cancelamento).ConfigureAwait(false);
            return true;
        }
        catch (Exception erro) when (erro is HttpRequestException or ClickHouseException or TaskCanceledException)
        {
            return false;
        }
    }

    private static void Filtrar(List<string> filtros, Dictionary<string, string> parametros, string coluna, string? valor)
    {
        if (valor is null)
        {
            return;
        }

        parametros[coluna] = valor;
        filtros.Add($"{coluna} = {{{coluna}:String}}");
    }

    /// <summary>A chave opaca de um erro de qualidade.</summary>
    public static string Chave(JsonObject linha)
    {
        ArgumentNullException.ThrowIfNull(linha);
        return Indicadores.ChaveDoErro.De([.. ColunasDaChave.Select(c => linha[c]!.GetValue<string>())]);
    }
}
