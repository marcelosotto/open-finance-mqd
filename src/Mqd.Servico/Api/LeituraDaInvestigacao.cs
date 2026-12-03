using System.Globalization;
using System.Text.Json.Nodes;
using Confluent.Kafka;
using Mqd.Servico.Armazenamento;
using Mqd.Servico.Indicadores;

namespace Mqd.Servico.Api;

/// <summary>As partes da chave de um erro de qualidade (RN60).</summary>
public sealed record PartesDaChave(string Role, string Contraparte, string Endpoint, string Origem, string Campo, string Tipo)
{
    public string Chave => ChaveDoErro.De(Role, Contraparte, Endpoint, Origem, Campo, Tipo);

    /// <summary>A chave opaca lida de volta, ou nulo quando não é uma chave do MQD.</summary>
    public static PartesDaChave? Ler(string chave)
    {
        ArgumentNullException.ThrowIfNull(chave);
        var base64 = chave.Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
        var bytes = new byte[base64.Length];
        if (!Convert.TryFromBase64String(base64, bytes, out var lidos))
        {
            return null;
        }

        var partes = System.Text.Encoding.UTF8.GetString(bytes, 0, lidos).Split('\u001f');
        return partes.Length == 6 ? new PartesDaChave(partes[0], partes[1], partes[2], partes[3], partes[4], partes[5]) : null;
    }
}

/// <summary>O erro com o que o detalhe e a exportação mostram (RN25, RN62).</summary>
public sealed record ErroDetalhado(ErroObservado Erro, string Familia, string Caminho, long Respostas, long Ocorrencias);

/// <summary>Onde a resposta está: a validação e a posição do evento no log.</summary>
public sealed record PosicaoDaResposta(string TraceId, string Role, DateTimeOffset Timestamp, string Resultado, string Topico, int Particao, long Offset);

/// <summary>As leituras da investigação (UC08) e da exportação (UC13).</summary>
public interface ILeituraDaInvestigacao
{
    /// <summary>O erro agregado; com <paramref name="de"/> e <paramref name="ate"/>, só as ocorrências do período (spec 013).</summary>
    Task<ErroDetalhado?> Erro(PartesDaChave partes, DateTimeOffset? de, DateTimeOffset? ate, CancellationToken cancelamento);

    /// <summary>Os erros do papel e da família com ocorrência no período, agregados por chave.</summary>
    Task<IReadOnlyList<ErroDetalhado>> ErrosDaFamilia(string role, string familia, DateTimeOffset de, DateTimeOffset ate, CancellationToken cancelamento);

    /// <summary>As contrapartes com o mesmo erro: papel, endpoint, origem, campo e tipo; no período, quando informado.</summary>
    Task<IReadOnlyList<string>> Contrapartes(PartesDaChave partes, DateTimeOffset? de, DateTimeOffset? ate, CancellationToken cancelamento);

    /// <summary>Até <paramref name="porHora"/> <c>x-fapi-interaction-id</c> por hora, da mais recente à mais antiga (RN29).</summary>
    Task<IReadOnlyList<(DateTimeOffset Hora, IReadOnlyList<string> Ids)>> InteracoesPorHora(PartesDaChave partes, DateTimeOffset de, DateTimeOffset ate, int porHora, CancellationToken cancelamento);

    Task<IReadOnlyList<PosicaoDaResposta>> Posicoes(string traceId, string? role, CancellationToken cancelamento);

    /// <summary>O payload mascarado da amostra, ou nulo quando não houve amostra ou ela expirou (RN43, RN44).</summary>
    Task<string?> Amostra(string traceId, string role, CancellationToken cancelamento);

    /// <summary>Os caminhos de exemplo dos erros da resposta, para destacar no payload (RN25).</summary>
    Task<IReadOnlyList<string>> Caminhos(string traceId, string role, CancellationToken cancelamento);
}

/// <summary>Lê um evento do log pela posição gravada em <c>validacoes</c> (research R5 da spec 007).</summary>
public interface ILeituraDoLog
{
    /// <summary>O valor do evento, ou nulo quando o offset já saiu da retenção do tópico.</summary>
    Task<byte[]?> Ler(string topico, int particao, long offset, CancellationToken cancelamento);
}

/// <summary>No Kafka, com um consumidor sem grupo de consumo, que só lê o offset pedido.</summary>
public sealed class LeituraDoLogNoKafka(OpcoesDoMqd opcoes) : ILeituraDoLog
{
    public Task<byte[]?> Ler(string topico, int particao, long offset, CancellationToken cancelamento) => Task.Run(
        () =>
        {
            using var consumidor = new ConsumerBuilder<Ignore, byte[]>(new ConsumerConfig
            {
                BootstrapServers = opcoes.Kafka.Servidores,
                GroupId = $"mqd-investigacao-{Guid.NewGuid():N}",
                EnableAutoCommit = false,
                AutoOffsetReset = AutoOffsetReset.Error,
                MaxPartitionFetchBytes = opcoes.Kafka.MaxBytesDaMensagem + 64 * 1024,
            }).Build();
            consumidor.Assign(new TopicPartitionOffset(topico, particao, offset));
            try
            {
                var lida = consumidor.Consume(TimeSpan.FromSeconds(5));
                return lida is not null && lida.Offset.Value == offset ? lida.Message.Value : null;
            }
            catch (ConsumeException)
            {
                return null;
            }
        },
        cancelamento);
}

/// <summary>No ClickHouse, sempre com <c>FINAL</c>.</summary>
public sealed class LeituraDaInvestigacao(ClienteClickHouse clickHouse) : ILeituraDaInvestigacao
{
    private const string Agregado = """
        SELECT role, contraparte, endpoint, origem_regra, campo, tipo_oficial, any(familia) AS familia_do_erro,
               toUnixTimestamp64Milli(min(timestamp)) AS primeira, toUnixTimestamp64Milli(max(timestamp)) AS ultima,
               argMin(trace_id, timestamp) AS evidencia, argMax(esperado, timestamp) AS esperado, argMax(valor_mascarado, timestamp) AS valor,
               argMax(caminho_exemplo, timestamp) AS caminho, uniqExact(trace_id) AS respostas, sum(ocorrencias) AS total_de_ocorrencias
        """;

    public async Task<ErroDetalhado?> Erro(PartesDaChave partes, DateTimeOffset? de, DateTimeOffset? ate, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(partes);
        var parametros = Parametros(partes);
        var linhas = await clickHouse.Consultar(
            $"""
            {Agregado}
            FROM {clickHouse.Banco}.erros_validacao FINAL
            WHERE role = {"{role:String}"} AND contraparte = {"{contraparte:String}"} AND endpoint = {"{endpoint:String}"}
              AND origem_regra = {"{origem:String}"} AND campo = {"{campo:String}"} AND tipo_oficial = {"{tipo:String}"}{NoPeriodo(parametros, de, ate)}
            GROUP BY role, contraparte, endpoint, origem_regra, campo, tipo_oficial
            """,
            parametros,
            cancelamento).ConfigureAwait(false);
        return linhas.Count == 0 ? null : Detalhado(linhas[0]);
    }

    public async Task<IReadOnlyList<ErroDetalhado>> ErrosDaFamilia(string role, string familia, DateTimeOffset de, DateTimeOffset ate, CancellationToken cancelamento)
    {
        var linhas = await clickHouse.Consultar(
            $"""
            {Agregado}
            FROM {clickHouse.Banco}.erros_validacao FINAL
            WHERE role = {"{role:String}"} AND familia = {"{familia:String}"}
              AND timestamp >= parseDateTime64BestEffort({"{de:String}"}, 3, 'UTC') AND timestamp < parseDateTime64BestEffort({"{ate:String}"}, 3, 'UTC')
            GROUP BY role, contraparte, endpoint, origem_regra, campo, tipo_oficial
            ORDER BY primeira
            """,
            new Dictionary<string, string> { ["role"] = role, ["familia"] = familia, ["de"] = Data(de), ["ate"] = Data(ate) },
            cancelamento).ConfigureAwait(false);
        return [.. linhas.Select(Detalhado)];
    }

    public async Task<IReadOnlyList<string>> Contrapartes(PartesDaChave partes, DateTimeOffset? de, DateTimeOffset? ate, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(partes);
        var parametros = Parametros(partes);
        var linhas = await clickHouse.Consultar(
            $"""
            SELECT DISTINCT contraparte FROM {clickHouse.Banco}.erros_validacao FINAL
            WHERE role = {"{role:String}"} AND endpoint = {"{endpoint:String}"} AND origem_regra = {"{origem:String}"}
              AND campo = {"{campo:String}"} AND tipo_oficial = {"{tipo:String}"}{NoPeriodo(parametros, de, ate)}
            ORDER BY contraparte
            """,
            parametros,
            cancelamento).ConfigureAwait(false);
        return [.. linhas.Select(l => Texto(l, "contraparte"))];
    }

    public async Task<IReadOnlyList<(DateTimeOffset Hora, IReadOnlyList<string> Ids)>> InteracoesPorHora(PartesDaChave partes, DateTimeOffset de, DateTimeOffset ate, int porHora, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(partes);
        var parametros = Parametros(partes);
        parametros["de"] = Data(de);
        parametros["ate"] = Data(ate);
        var linhas = await clickHouse.Consultar(
            string.Create(CultureInfo.InvariantCulture, $"""
            SELECT toUnixTimestamp(hora) AS h, groupArray({porHora})(trace_id) AS ids
            FROM (
                SELECT hora, trace_id FROM {clickHouse.Banco}.xfapi_por_erro FINAL
                WHERE role = {"{role:String}"} AND contraparte = {"{contraparte:String}"} AND endpoint = {"{endpoint:String}"}
                  AND origem_regra = {"{origem:String}"} AND campo = {"{campo:String}"} AND tipo_oficial = {"{tipo:String}"}
                  AND hora >= toStartOfHour(parseDateTimeBestEffort({"{de:String}"}, 'UTC')) AND hora < parseDateTimeBestEffort({"{ate:String}"}, 'UTC')
                  AND timestamp >= parseDateTime64BestEffort({"{de:String}"}, 3, 'UTC') AND timestamp < parseDateTime64BestEffort({"{ate:String}"}, 3, 'UTC')
                ORDER BY timestamp DESC
            )
            GROUP BY h ORDER BY h DESC
            """),
            parametros,
            cancelamento).ConfigureAwait(false);
        return [.. linhas.Select(l => (DateTimeOffset.FromUnixTimeSeconds(ClienteClickHouse.Inteiro(l["h"])), (IReadOnlyList<string>)[.. l["ids"]!.AsArray().Select(i => i!.GetValue<string>())]))];
    }

    /// <summary>O filtro do período nas ocorrências, quando informado (spec 013).</summary>
    private static string NoPeriodo(Dictionary<string, string> parametros, DateTimeOffset? de, DateTimeOffset? ate)
    {
        var filtro = "";
        if (de is { } inicio)
        {
            parametros["de"] = Data(inicio);
            filtro += " AND timestamp >= parseDateTime64BestEffort({de:String}, 3, 'UTC')";
        }

        if (ate is { } fim)
        {
            parametros["ate"] = Data(fim);
            filtro += " AND timestamp < parseDateTime64BestEffort({ate:String}, 3, 'UTC')";
        }

        return filtro;
    }

    public async Task<IReadOnlyList<PosicaoDaResposta>> Posicoes(string traceId, string? role, CancellationToken cancelamento)
    {
        var parametros = new Dictionary<string, string> { ["id"] = traceId };
        var filtroDoPapel = "";
        if (role is not null)
        {
            parametros["role"] = role;
            filtroDoPapel = "AND role = {role:String}";
        }

        var linhas = await clickHouse.Consultar(
            $"""
            SELECT trace_id, role, toUnixTimestamp64Milli(timestamp) AS ts, resultado, log_topico, log_particao, log_offset
            FROM {clickHouse.Banco}.validacoes FINAL WHERE trace_id = {"{id:String}"} {filtroDoPapel}
            """,
            parametros,
            cancelamento).ConfigureAwait(false);
        return [.. linhas.Select(l => new PosicaoDaResposta(
            Texto(l, "trace_id"), Texto(l, "role"), DateTimeOffset.FromUnixTimeMilliseconds(ClienteClickHouse.Inteiro(l["ts"])), Texto(l, "resultado"),
            Texto(l, "log_topico"), (int)ClienteClickHouse.Inteiro(l["log_particao"]), ClienteClickHouse.Inteiro(l["log_offset"])))];
    }

    public async Task<string?> Amostra(string traceId, string role, CancellationToken cancelamento)
    {
        var linhas = await clickHouse.Consultar(
            $"SELECT payload_mascarado FROM {clickHouse.Banco}.amostras FINAL WHERE trace_id = {{id:String}} AND role = {{role:String}} LIMIT 1",
            new Dictionary<string, string> { ["id"] = traceId, ["role"] = role },
            cancelamento).ConfigureAwait(false);
        return linhas.Count == 0 ? null : Texto(linhas[0], "payload_mascarado");
    }

    public async Task<IReadOnlyList<string>> Caminhos(string traceId, string role, CancellationToken cancelamento)
    {
        var linhas = await clickHouse.Consultar(
            $"SELECT DISTINCT caminho_exemplo FROM {clickHouse.Banco}.erros_validacao FINAL WHERE trace_id = {{id:String}} AND role = {{role:String}} AND caminho_exemplo != '' ORDER BY caminho_exemplo",
            new Dictionary<string, string> { ["id"] = traceId, ["role"] = role },
            cancelamento).ConfigureAwait(false);
        return [.. linhas.Select(l => Texto(l, "caminho_exemplo"))];
    }

    private static Dictionary<string, string> Parametros(PartesDaChave partes) => new()
    {
        ["role"] = partes.Role,
        ["contraparte"] = partes.Contraparte,
        ["endpoint"] = partes.Endpoint,
        ["origem"] = partes.Origem,
        ["campo"] = partes.Campo,
        ["tipo"] = partes.Tipo,
    };

    private static ErroDetalhado Detalhado(JsonObject l) => new(
        new ErroObservado(
            Texto(l, "role"), Texto(l, "contraparte"), Texto(l, "endpoint"), Texto(l, "origem_regra"), Texto(l, "campo"), Texto(l, "tipo_oficial"),
            DateTimeOffset.FromUnixTimeMilliseconds(ClienteClickHouse.Inteiro(l["primeira"])),
            DateTimeOffset.FromUnixTimeMilliseconds(ClienteClickHouse.Inteiro(l["ultima"])),
            Texto(l, "evidencia"), Texto(l, "esperado"), Texto(l, "valor")),
        Texto(l, "familia_do_erro"),
        Texto(l, "caminho"),
        ClienteClickHouse.Inteiro(l["respostas"]),
        ClienteClickHouse.Inteiro(l["total_de_ocorrencias"]));

    private static string Texto(JsonObject linha, string coluna) => linha[coluna]!.GetValue<string>();

    private static string Data(DateTimeOffset instante) => instante.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
}
