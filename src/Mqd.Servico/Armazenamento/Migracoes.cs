using System.Globalization;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Mqd.Servico.Armazenamento;

/// <summary>Uma migração versionada do banco do MQD.</summary>
public sealed record Migracao(int Versao, string Nome, string Sql);

/// <summary>
/// Migrações versionadas (modelo de dados: nunca um script que só cria quando não existe). Cada uma é aplicada uma vez,
/// em ordem, e registrada em <c>migracoes</c>. Partição mensal e TTL de 90 dias (RN44).
/// </summary>
public static class Migracoes
{
    public static IReadOnlyList<Migracao> Todas(string banco, int retencaoEmDias, int retencaoDasAmostrasEmDias = 7, int retencaoDoLogDeIngestaoEmDias = 30) =>
    [
        new(1, "validacoes", string.Create(CultureInfo.InvariantCulture, $"""
            CREATE TABLE {banco}.validacoes
            (
                trace_id String,
                event_id String,
                validado_em DateTime64(3, 'UTC'),
                timestamp DateTime64(3, 'UTC'),
                role LowCardinality(String),
                source LowCardinality(String),
                environment LowCardinality(String),
                client_org_id String,
                server_org_id String,
                contraparte String,
                familia LowCardinality(String),
                endpoint LowCardinality(String),
                versao_api LowCardinality(String),
                regua_id LowCardinality(String),
                commit_specs LowCardinality(String),
                schema_hash LowCardinality(String),
                versao_spec LowCardinality(String),
                no_escopo_oficial UInt8,
                resultado LowCardinality(String),
                motivo LowCardinality(String),
                registros UInt32,
                erros_schema UInt32,
                erros_negocio UInt32,
                erros_cabecalho UInt32,
                custo_us UInt64,
                consent_id String,
                document_hash String,
                account_hash String,
                hmac_key_version String,
                log_topico String,
                log_particao Int32,
                log_offset Int64
            )
            ENGINE = ReplacingMergeTree(validado_em)
            PARTITION BY toYYYYMM(timestamp)
            ORDER BY (role, contraparte, endpoint, trace_id)
            TTL toDateTime(timestamp) + INTERVAL {retencaoEmDias} DAY
            """)),
        new(2, "erros_validacao", string.Create(CultureInfo.InvariantCulture, $"""
            CREATE TABLE {banco}.erros_validacao
            (
                trace_id String,
                validado_em DateTime64(3, 'UTC'),
                timestamp DateTime64(3, 'UTC'),
                role LowCardinality(String),
                contraparte String,
                familia LowCardinality(String),
                endpoint LowCardinality(String),
                versao_api LowCardinality(String),
                origem_regra LowCardinality(String),
                campo String,
                tipo_oficial LowCardinality(String),
                palavra_chave LowCardinality(String),
                ocorrencias UInt32,
                caminho_exemplo String,
                valor_mascarado String,
                esperado String
            )
            ENGINE = ReplacingMergeTree(validado_em)
            PARTITION BY toYYYYMM(timestamp)
            ORDER BY (role, contraparte, endpoint, campo, tipo_oficial, origem_regra, trace_id)
            TTL toDateTime(timestamp) + INTERVAL {retencaoEmDias} DAY
            """)),
        new(3, "erros_paginacao", $"ALTER TABLE {banco}.validacoes ADD COLUMN erros_paginacao UInt32 DEFAULT 0 AFTER erros_cabecalho"),
        new(4, "amostras", string.Create(CultureInfo.InvariantCulture, $"""
            CREATE TABLE {banco}.amostras
            (
                trace_id String,
                validado_em DateTime64(3, 'UTC'),
                timestamp DateTime64(3, 'UTC'),
                hora DateTime('UTC'),
                role LowCardinality(String),
                contraparte String,
                familia LowCardinality(String),
                endpoint LowCardinality(String),
                versao_api LowCardinality(String),
                origem_regra LowCardinality(String),
                campo String,
                tipo_oficial LowCardinality(String),
                payload_mascarado String
            )
            ENGINE = ReplacingMergeTree(validado_em)
            PARTITION BY toYYYYMM(timestamp)
            ORDER BY (role, contraparte, endpoint, campo, tipo_oficial, origem_regra, trace_id)
            TTL toDateTime(timestamp) + INTERVAL {retencaoDasAmostrasEmDias} DAY
            """)),
        new(5, "xfapi_por_erro", string.Create(CultureInfo.InvariantCulture, $"""
            CREATE TABLE {banco}.xfapi_por_erro
            (
                hora DateTime('UTC'),
                timestamp DateTime64(3, 'UTC'),
                role LowCardinality(String),
                contraparte String,
                endpoint LowCardinality(String),
                origem_regra LowCardinality(String),
                campo String,
                tipo_oficial LowCardinality(String),
                trace_id String
            )
            ENGINE = ReplacingMergeTree
            PARTITION BY toYYYYMM(hora)
            ORDER BY (role, contraparte, endpoint, origem_regra, campo, tipo_oficial, hora, trace_id)
            TTL hora + INTERVAL {retencaoEmDias} DAY
            """)),
        new(6, "log_ingestao", string.Create(CultureInfo.InvariantCulture, $"""
            CREATE TABLE {banco}.log_ingestao
            (
                recebido_em DateTime64(3, 'UTC'),
                lote_id String,
                producer String,
                produtor LowCardinality(String),
                event_type LowCardinality(String),
                posicao UInt32,
                event_id String,
                aceito UInt8,
                motivo String,
                bytes UInt64
            )
            ENGINE = MergeTree
            PARTITION BY toYYYYMM(recebido_em)
            ORDER BY (recebido_em, produtor)
            TTL toDateTime(recebido_em) + INTERVAL {retencaoDoLogDeIngestaoEmDias} DAY
            """)),
        new(7, "reprocessamento_em_validacoes", $"ALTER TABLE {banco}.validacoes ADD COLUMN reprocessamento_id String DEFAULT ''"),
        new(8, "reprocessamento_em_erros", $"ALTER TABLE {banco}.erros_validacao ADD COLUMN reprocessamento_id String DEFAULT ''"),
        new(9, "resultados_substituidos", string.Create(CultureInfo.InvariantCulture, $"""
            CREATE TABLE {banco}.resultados_substituidos
            (
                substituida_em DateTime64(3, 'UTC'),
                reprocessamento_id String,
                tabela LowCardinality(String),
                role LowCardinality(String),
                trace_id String,
                regua_antiga LowCardinality(String),
                regua_nova LowCardinality(String),
                linha String
            )
            ENGINE = ReplacingMergeTree
            PARTITION BY toYYYYMM(substituida_em)
            ORDER BY (reprocessamento_id, tabela, role, trace_id, cityHash64(linha))
            TTL toDateTime(substituida_em) + INTERVAL {retencaoEmDias} DAY
            """)),
        new(10, "busca_validacoes", string.Create(CultureInfo.InvariantCulture, $"""
            CREATE TABLE {banco}.busca_validacoes
            (
                tipo_chave LowCardinality(String),
                chave String,
                hmac_key_version LowCardinality(String),
                timestamp DateTime64(3, 'UTC'),
                trace_id String,
                role LowCardinality(String)
            )
            ENGINE = ReplacingMergeTree
            PARTITION BY toYYYYMM(timestamp)
            ORDER BY (tipo_chave, chave, timestamp, trace_id, role)
            TTL toDateTime(timestamp) + INTERVAL {retencaoEmDias} DAY
            """)),
        new(11, "busca_validacoes_mv", $"""
            CREATE MATERIALIZED VIEW {banco}.busca_validacoes_mv TO {banco}.busca_validacoes AS
            {Busca(banco)}
            """),
        new(12, "carga_da_busca_validacoes", $"""
            INSERT INTO {banco}.busca_validacoes
            {Busca(banco)}
            """),
    ];

    /// <summary>Uma linha por chave de busca não vazia de cada validação (research R2 da spec 010).</summary>
    private static string Busca(string banco) => $"""
        SELECT tipo_chave, chave, if(tipo_chave IN ('document_hash', 'account_hash'), validacoes.hmac_key_version, '') AS hmac_key_version, timestamp, trace_id, role
        FROM {banco}.validacoes
        ARRAY JOIN
            ['document_hash', 'account_hash', 'consent_id', 'fapi_interaction_id'] AS tipo_chave,
            [document_hash, account_hash, consent_id, trace_id] AS chave
        WHERE chave != ''
        """;

    public static async Task<IReadOnlyList<int>> Aplicar(ClienteClickHouse cliente, OpcoesDoClickHouse retencao, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(retencao);
        var banco = cliente.Banco;
        await cliente.Executar($"CREATE DATABASE IF NOT EXISTS {banco}", cancelamento).ConfigureAwait(false);
        await cliente.Executar(
            $"CREATE TABLE IF NOT EXISTS {banco}.migracoes (versao UInt32, nome String, aplicada_em DateTime64(3, 'UTC') DEFAULT now64(3)) ENGINE = MergeTree ORDER BY versao",
            cancelamento).ConfigureAwait(false);
        var aplicadas = (await cliente.Consultar($"SELECT versao FROM {banco}.migracoes", new Dictionary<string, string>(), cancelamento).ConfigureAwait(false))
            .Select(l => (int)ClienteClickHouse.Inteiro(l["versao"])).ToHashSet();
        var novas = new List<int>();
        foreach (var migracao in Todas(banco, retencao.RetencaoEmDias, retencao.RetencaoDasAmostrasEmDias, retencao.RetencaoDoLogDeIngestaoEmDias).Where(m => !aplicadas.Contains(m.Versao)).OrderBy(m => m.Versao))
        {
            await cliente.Executar(migracao.Sql, cancelamento).ConfigureAwait(false);
            await cliente.Inserir("migracoes", [new() { ["versao"] = migracao.Versao, ["nome"] = migracao.Nome }], cancelamento).ConfigureAwait(false);
            novas.Add(migracao.Versao);
        }

        return novas;
    }
}

/// <summary>Aplica as migrações na subida, com novas tentativas enquanto o ClickHouse não responde.</summary>
public sealed partial class AplicacaoDasMigracoes(ClienteClickHouse cliente, OpcoesDoMqd opcoes, ILogger<AplicacaoDasMigracoes> log) : BackgroundService
{
    private readonly TaskCompletionSource _pronto = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completa quando o banco está na última versão.</summary>
    public Task Pronto => _pronto.Task;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var novas = await Migracoes.Aplicar(cliente, opcoes.ClickHouse, stoppingToken).ConfigureAwait(false);
                LogAplicadas(log, novas.Count);
                _pronto.TrySetResult();
                return;
            }
            catch (Exception erro) when (erro is HttpRequestException or ClickHouseException or TaskCanceledException && !stoppingToken.IsCancellationRequested)
            {
                LogTentativa(log, erro.Message);
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken).ConfigureAwait(false);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Migrações do ClickHouse: {Novas} aplicadas agora")]
    private static partial void LogAplicadas(ILogger logger, int novas);

    [LoggerMessage(Level = LogLevel.Warning, Message = "ClickHouse indisponível para as migrações, nova tentativa: {Motivo}")]
    private static partial void LogTentativa(ILogger logger, string motivo);
}
