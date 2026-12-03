using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Mqd.Dominio.Indicadores;
using Mqd.Servico.Armazenamento;

namespace Mqd.Servico.Indicadores;

/// <summary>O corte de uma contagem; <c>SoPrevia</c> aplica o recorte da prévia (RN15, RN50).</summary>
public sealed record CorteDosIndicadores(string? Role = null, string? Contraparte = null, string? Familia = null, string? Endpoint = null, bool SoPrevia = false);

/// <summary>Um erro de qualidade como as respostas o mostram (RN60, RN62), com o exemplo para a evidência (RN68).</summary>
public sealed record ErroObservado(
    string Role, string Contraparte, string Endpoint, string Origem, string Campo, string Tipo,
    DateTimeOffset PrimeiraVez, DateTimeOffset UltimaVez, string PrimeiraEvidencia, string Esperado, string ValorMascarado, bool SoDoReprocessamento = false)
{
    public string Chave => ChaveDoErro.De(Role, Contraparte, Endpoint, Origem, Campo, Tipo);
}

/// <summary>A chave opaca de um erro de qualidade: papel × contraparte × endpoint × origem × campo × tipo (RN60).</summary>
public static class ChaveDoErro
{
    public static string De(params string[] partes) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join('\u001f', partes))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>A resolução da série: por minuto, por hora ou por dia (spec 013).</summary>
public enum Granularidade
{
    Minuto,
    Hora,
    Dia,
}

/// <summary>As leituras dos indicadores e do avaliador.</summary>
public interface ILeituraDeIndicadores
{
    /// <summary>A contagem por minuto, por hora ou por dia, no corte (UC06, spec 013).</summary>
    Task<IReadOnlyList<(DateTimeOffset Periodo, Contagem Contagem)>> Serie(CorteDosIndicadores corte, DateTimeOffset de, DateTimeOffset ate, Granularidade granularidade, CancellationToken cancelamento);

    /// <summary>A contagem na janela, agrupada por <c>endpoint</c>, <c>contraparte</c> ou <c>familia</c>.</summary>
    Task<IReadOnlyDictionary<string, Contagem>> Agrupada(CorteDosIndicadores corte, string coluna, DateTimeOffset de, DateTimeOffset ate, CancellationToken cancelamento);

    Task<IReadOnlyList<ErroObservado>> Erros(CancellationToken cancelamento);

    /// <summary>As respostas validadas do endpoint, no papel e na contraparte, depois do instante (RN61).</summary>
    Task<long> ValidadasDesde(string role, string contraparte, string endpoint, DateTimeOffset desde, CancellationToken cancelamento);

    /// <summary>Até <paramref name="limite"/> <c>x-fapi-interaction-id</c> do erro, os mais recentes (RN29, RN68).</summary>
    Task<IReadOnlyList<string>> Interacoes(ErroObservado erro, int limite, CancellationToken cancelamento);

    /// <summary>O maior atraso entre a resposta e a validação desde o instante, sem o reprocessamento (RN77); nulo sem validação.</summary>
    Task<TimeSpan?> Atraso(DateTimeOffset desde, CancellationToken cancelamento);
}

/// <summary>As leituras no ClickHouse, sempre de <c>validacoes FINAL</c> (research R1 da spec 006).</summary>
public sealed class LeituraDeIndicadores(ClienteClickHouse clickHouse, OpcoesDoMqd opcoes) : ILeituraDeIndicadores
{
    private const string Contagens = """
        count() AS recebidas,
        countIf(resultado != 'not_validated') AS validadas,
        countIf(resultado != 'not_validated' AND erros_schema > 0) AS invalidas_schema,
        countIf(resultado = 'invalid') AS invalidas_total,
        countIf(resultado = 'not_validated') AS nao_validadas
        """;

    private static readonly HashSet<string> Colunas = new(StringComparer.Ordinal) { "endpoint", "contraparte", "familia" };

    public async Task<IReadOnlyList<(DateTimeOffset Periodo, Contagem Contagem)>> Serie(CorteDosIndicadores corte, DateTimeOffset de, DateTimeOffset ate, Granularidade granularidade, CancellationToken cancelamento)
    {
        var (filtro, parametros) = Filtro(corte, de, ate);
        var periodo = granularidade switch
        {
            Granularidade.Dia => "toStartOfDay(timestamp)",
            Granularidade.Minuto => "toStartOfMinute(timestamp)",
            _ => "toStartOfHour(timestamp)",
        };
        var linhas = await clickHouse.Consultar(
            $"SELECT toUnixTimestamp({periodo}) AS periodo, {Contagens} FROM {clickHouse.Banco}.validacoes FINAL WHERE {filtro} GROUP BY periodo ORDER BY periodo",
            parametros,
            cancelamento).ConfigureAwait(false);
        return linhas.Select(l => (DateTimeOffset.FromUnixTimeSeconds(ClienteClickHouse.Inteiro(l["periodo"])), Contagem(l))).ToList();
    }

    public async Task<IReadOnlyDictionary<string, Contagem>> Agrupada(CorteDosIndicadores corte, string coluna, DateTimeOffset de, DateTimeOffset ate, CancellationToken cancelamento)
    {
        if (!Colunas.Contains(coluna))
        {
            throw new ArgumentException($"Coluna de agrupamento desconhecida: {coluna}", nameof(coluna));
        }

        var (filtro, parametros) = Filtro(corte, de, ate);
        var linhas = await clickHouse.Consultar(
            $"SELECT {coluna} AS grupo, {Contagens} FROM {clickHouse.Banco}.validacoes FINAL WHERE {filtro} GROUP BY grupo ORDER BY grupo",
            parametros,
            cancelamento).ConfigureAwait(false);
        return linhas.ToDictionary(l => l["grupo"]!.GetValue<string>(), Contagem, StringComparer.Ordinal);
    }

    public async Task<IReadOnlyList<ErroObservado>> Erros(CancellationToken cancelamento)
    {
        var linhas = await clickHouse.Consultar(
            $"""
            SELECT role, contraparte, endpoint, origem_regra, campo, tipo_oficial,
                   toUnixTimestamp64Milli(min(timestamp)) AS primeira, toUnixTimestamp64Milli(max(timestamp)) AS ultima,
                   argMin(trace_id, timestamp) AS evidencia, argMax(esperado, timestamp) AS esperado, argMax(valor_mascarado, timestamp) AS valor,
                   countIf(reprocessamento_id = '') = 0 AS so_reprocessado
            FROM {clickHouse.Banco}.erros_validacao FINAL
            GROUP BY role, contraparte, endpoint, origem_regra, campo, tipo_oficial
            """,
            new Dictionary<string, string>(),
            cancelamento).ConfigureAwait(false);
        return linhas.Select(l => new ErroObservado(
            Texto(l, "role"), Texto(l, "contraparte"), Texto(l, "endpoint"), Texto(l, "origem_regra"), Texto(l, "campo"), Texto(l, "tipo_oficial"),
            DateTimeOffset.FromUnixTimeMilliseconds(ClienteClickHouse.Inteiro(l["primeira"])),
            DateTimeOffset.FromUnixTimeMilliseconds(ClienteClickHouse.Inteiro(l["ultima"])),
            Texto(l, "evidencia"), Texto(l, "esperado"), Texto(l, "valor"), ClienteClickHouse.Inteiro(l["so_reprocessado"]) == 1)).ToList();
    }

    public async Task<long> ValidadasDesde(string role, string contraparte, string endpoint, DateTimeOffset desde, CancellationToken cancelamento)
    {
        var linhas = await clickHouse.Consultar(
            $"""
            SELECT countIf(resultado != 'not_validated') AS total FROM {clickHouse.Banco}.validacoes FINAL
            WHERE role = {"{role:String}"} AND contraparte = {"{contraparte:String}"} AND endpoint = {"{endpoint:String}"}
              AND timestamp > parseDateTime64BestEffort({"{desde:String}"}, 3, 'UTC')
            """,
            new Dictionary<string, string> { ["role"] = role, ["contraparte"] = contraparte, ["endpoint"] = endpoint, ["desde"] = Data(desde) },
            cancelamento).ConfigureAwait(false);
        return ClienteClickHouse.Inteiro(linhas[0]["total"]);
    }

    public async Task<IReadOnlyList<string>> Interacoes(ErroObservado erro, int limite, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(erro);
        var linhas = await clickHouse.Consultar(
            $"""
            SELECT trace_id FROM {clickHouse.Banco}.xfapi_por_erro FINAL
            WHERE role = {"{role:String}"} AND contraparte = {"{contraparte:String}"} AND endpoint = {"{endpoint:String}"}
              AND campo = {"{campo:String}"} AND tipo_oficial = {"{tipo:String}"}
            ORDER BY timestamp DESC LIMIT {"{limite:UInt32}"}
            """,
            new Dictionary<string, string>
            {
                ["role"] = erro.Role,
                ["contraparte"] = erro.Contraparte,
                ["endpoint"] = erro.Endpoint,
                ["campo"] = erro.Campo,
                ["tipo"] = erro.Tipo,
                ["limite"] = limite.ToString(CultureInfo.InvariantCulture),
            },
            cancelamento).ConfigureAwait(false);
        return linhas.Select(l => Texto(l, "trace_id")).ToList();
    }

    public async Task<TimeSpan?> Atraso(DateTimeOffset desde, CancellationToken cancelamento)
    {
        var linhas = await clickHouse.Consultar(
            $"""
            SELECT count() AS total, max(toUnixTimestamp64Milli(validado_em) - toUnixTimestamp64Milli(timestamp)) AS atraso
            FROM {clickHouse.Banco}.validacoes WHERE validado_em >= parseDateTime64BestEffort({"{desde:String}"}, 3, 'UTC') AND reprocessamento_id = ''
            """,
            new Dictionary<string, string> { ["desde"] = Data(desde) },
            cancelamento).ConfigureAwait(false);
        return ClienteClickHouse.Inteiro(linhas[0]["total"]) == 0 ? null : TimeSpan.FromMilliseconds(Math.Max(0, ClienteClickHouse.Inteiro(linhas[0]["atraso"])));
    }

    private (string Filtro, Dictionary<string, string> Parametros) Filtro(CorteDosIndicadores corte, DateTimeOffset de, DateTimeOffset ate)
    {
        ArgumentNullException.ThrowIfNull(corte);
        var parametros = new Dictionary<string, string> { ["de"] = Data(de), ["ate"] = Data(ate) };
        var filtros = new List<string>
        {
            "timestamp >= parseDateTime64BestEffort({de:String}, 3, 'UTC')",
            "timestamp < parseDateTime64BestEffort({ate:String}, 3, 'UTC')",
        };
        foreach (var (coluna, valor) in new[] { ("role", corte.Role), ("contraparte", corte.Contraparte), ("familia", corte.Familia), ("endpoint", corte.Endpoint) })
        {
            if (valor is not null)
            {
                parametros[coluna] = valor;
                filtros.Add($"{coluna} = {{{coluna}:String}}");
            }
        }

        if (!string.IsNullOrEmpty(opcoes.Indicadores.InstituicaoPropria))
        {
            parametros["propria"] = opcoes.Indicadores.InstituicaoPropria;
            filtros.Add("NOT (role = 'CLIENT' AND contraparte = {propria:String})");
        }

        if (corte.SoPrevia)
        {
            parametros["ambiente"] = opcoes.Indicadores.AmbienteDaPrevia;
            filtros.Add("role = 'SERVER' AND source = 'trafego' AND environment = {ambiente:String} AND no_escopo_oficial = 1");
        }

        return (string.Join(" AND ", filtros), parametros);
    }

    private static Contagem Contagem(JsonObject l) => new(
        ClienteClickHouse.Inteiro(l["recebidas"]), ClienteClickHouse.Inteiro(l["validadas"]), ClienteClickHouse.Inteiro(l["invalidas_schema"]),
        ClienteClickHouse.Inteiro(l["invalidas_total"]), ClienteClickHouse.Inteiro(l["nao_validadas"]));

    private static string Texto(JsonObject linha, string coluna) => linha[coluna]!.GetValue<string>();

    private static string Data(DateTimeOffset instante) => instante.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
}
