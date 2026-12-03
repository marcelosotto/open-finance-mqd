using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confluent.Kafka;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using Mqd.Dominio.Reprocessamento;
using Mqd.Servico.Armazenamento;
using Mqd.Servico.Configuracao;
using Mqd.Servico.Indicadores;
using Mqd.Servico.Ingestao;
using Mqd.Validacao;

namespace Mqd.Servico.Reprocessamento;

/// <summary>Os eventos de respostas e paginações do log num trecho de tempo (research R2 da spec 008).</summary>
public interface ILeituraDoPeriodo
{
    /// <summary>Do offset de <paramref name="de"/> ao fim que havia no início, ou até uma hora depois de <paramref name="ate"/>.</summary>
    IAsyncEnumerable<IReadOnlyList<MensagemDoLog>> Ler(DateTimeOffset de, DateTimeOffset ate, int tamanhoDoLote, CancellationToken cancelamento);
}

/// <summary>No Kafka, com um consumidor sem grupo de consumo, pelos offsets de cada partição no instante pedido.</summary>
public sealed class LeituraDoPeriodoNoKafka(OpcoesDoMqd opcoes) : ILeituraDoPeriodo
{
    public static readonly TimeSpan Folga = TimeSpan.FromHours(1);
    private static readonly TimeSpan Espera = TimeSpan.FromSeconds(10);

    public async IAsyncEnumerable<IReadOnlyList<MensagemDoLog>> Ler(DateTimeOffset de, DateTimeOffset ate, int tamanhoDoLote, [EnumeratorCancellation] CancellationToken cancelamento)
    {
        await Task.Yield();
        var topicos = new[] { opcoes.Kafka.TopicoDeRespostas, opcoes.Kafka.TopicoDePaginacoes };
        using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = opcoes.Kafka.Servidores }).Build();
        var particoes = admin.GetMetadata(Espera).Topics.Where(t => topicos.Contains(t.Topic))
            .SelectMany(t => t.Partitions.Select(p => new TopicPartition(t.Topic, p.PartitionId))).ToList();
        using var consumidor = new ConsumerBuilder<Ignore, byte[]>(new ConsumerConfig
        {
            BootstrapServers = opcoes.Kafka.Servidores,
            GroupId = $"mqd-reprocessamento-{Guid.NewGuid():N}",
            EnableAutoCommit = false,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            MaxPartitionFetchBytes = opcoes.Kafka.MaxBytesDaMensagem + 64 * 1024,
        }).Build();
        var inicios = consumidor.OffsetsForTimes(particoes.Select(p => new TopicPartitionTimestamp(p, new Timestamp(de.UtcDateTime))), Espera);
        var limites = consumidor.OffsetsForTimes(particoes.Select(p => new TopicPartitionTimestamp(p, new Timestamp((ate + Folga).UtcDateTime))), Espera)
            .ToDictionary(l => l.TopicPartition, l => l.Offset.Value);
        var fins = new Dictionary<TopicPartition, long>();
        foreach (var inicio in inicios.Where(i => i.Offset.Value >= 0))
        {
            var alto = consumidor.QueryWatermarkOffsets(inicio.TopicPartition, Espera).High.Value;
            var fim = limites.TryGetValue(inicio.TopicPartition, out var limite) && limite >= 0 ? Math.Min(limite, alto) : alto;
            if (fim > inicio.Offset.Value)
            {
                fins[inicio.TopicPartition] = fim;
            }
        }

        consumidor.Assign(inicios.Where(i => fins.ContainsKey(i.TopicPartition)));
        var lote = new List<MensagemDoLog>();
        while (fins.Count > 0 && !cancelamento.IsCancellationRequested)
        {
            var lida = consumidor.Consume(Espera);
            if (lida is null)
            {
                break;
            }

            if (fins.TryGetValue(lida.TopicPartition, out var fim) && lida.Offset.Value < fim)
            {
                lote.Add(new MensagemDoLog(lida.Topic, lida.Partition.Value, lida.Offset.Value, lida.Message.Value));
            }

            if (lida.Offset.Value + 1 >= fim)
            {
                fins.Remove(lida.TopicPartition);
                consumidor.IncrementalUnassign([lida.TopicPartition]);
            }

            if (lote.Count >= tamanhoDoLote)
            {
                yield return lote;
                lote = [];
            }
        }

        if (lote.Count > 0)
        {
            yield return lote;
        }
    }
}

/// <summary>A troca dos resultados das respostas reprocessadas, guardando os antigos (research R1 da spec 008).</summary>
public interface ISubstituicaoDeResultados
{
    Task Substituir(string reprocessamentoId, string reguaNova, IReadOnlyList<JsonObject> validacoes, IReadOnlyList<JsonObject> erros, DateTimeOffset agora, CancellationToken cancelamento);
}

/// <summary>No ClickHouse: copia as linhas atuais para <c>resultados_substituidos</c>, apaga os erros antigos e grava os novos.</summary>
public sealed class SubstituicaoNoClickHouse(ClienteClickHouse clickHouse) : ISubstituicaoDeResultados
{
    public async Task Substituir(string reprocessamentoId, string reguaNova, IReadOnlyList<JsonObject> validacoes, IReadOnlyList<JsonObject> erros, DateTimeOffset agora, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(validacoes);
        foreach (var porPapel in validacoes.GroupBy(v => v["role"]!.GetValue<string>()))
        {
            var parametros = new Dictionary<string, string>
            {
                ["role"] = porPapel.Key,
                ["ids"] = ClienteClickHouse.Lista(porPapel.Select(v => v["trace_id"]!.GetValue<string>()).Distinct(StringComparer.Ordinal)),
            };
            var antigas = await clickHouse.Consultar($"SELECT * FROM {clickHouse.Banco}.validacoes FINAL WHERE role = {{role:String}} AND has({{ids:Array(String)}}, trace_id)", parametros, cancelamento).ConfigureAwait(false);
            var errosAntigos = await clickHouse.Consultar($"SELECT * FROM {clickHouse.Banco}.erros_validacao FINAL WHERE role = {{role:String}} AND has({{ids:Array(String)}}, trace_id)", parametros, cancelamento).ConfigureAwait(false);
            var reguas = antigas.ToDictionary(a => a["trace_id"]!.GetValue<string>(), a => a["regua_id"]!.GetValue<string>(), StringComparer.Ordinal);
            var substituidas = antigas.Select(a => (Tabela: "validacoes", Linha: a)).Concat(errosAntigos.Select(e => (Tabela: "erros_validacao", Linha: e)))
                .Select(s => Substituida(reprocessamentoId, s.Tabela, s.Linha, reguas.GetValueOrDefault(s.Linha["trace_id"]!.GetValue<string>(), ""), reguaNova, agora)).ToList();
            await clickHouse.Inserir("resultados_substituidos", substituidas, cancelamento).ConfigureAwait(false);
            if (errosAntigos.Count > 0)
            {
                await clickHouse.Executar($"DELETE FROM {clickHouse.Banco}.erros_validacao WHERE role = {{role:String}} AND has({{ids:Array(String)}}, trace_id)", parametros, cancelamento).ConfigureAwait(false);
            }
        }

        await clickHouse.Inserir("validacoes", validacoes, cancelamento).ConfigureAwait(false);
        await clickHouse.Inserir("erros_validacao", erros, cancelamento).ConfigureAwait(false);
    }

    /// <summary>A linha de <c>resultados_substituidos</c> para uma linha antiga.</summary>
    public static JsonObject Substituida(string reprocessamentoId, string tabela, JsonObject linha, string reguaAntiga, string reguaNova, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(linha);
        return new JsonObject
        {
            ["substituida_em"] = agora.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
            ["reprocessamento_id"] = reprocessamentoId,
            ["tabela"] = tabela,
            ["role"] = linha["role"]!.GetValue<string>(),
            ["trace_id"] = linha["trace_id"]!.GetValue<string>(),
            ["regua_antiga"] = reguaAntiga,
            ["regua_nova"] = reguaNova,
            ["linha"] = linha.ToJsonString(),
        };
    }
}

/// <summary>
/// O executor do reprocessamento, no papel <c>worker</c> (UC11, RN76, RN77): toma um pedido pendente, relê o período no
/// log, valida com a régua pedida e a configuração vigente, troca os resultados guardando os antigos e grava o progresso
/// e o IC por endpoint antes e depois. Não grava amostras nem interações e não passa pela deduplicação.
/// </summary>
public sealed partial class ExecutorDeReprocessamentos(
    OpcoesDoMqd opcoes,
    IRepositorioDeReprocessamentos pedidos,
    ILeituraDoPeriodo periodo,
    ISubstituicaoDeResultados substituicao,
    IGravadorDeLinhas gravador,
    ILeituraDaPrimeiraPagina primeiraPagina,
    ILeituraDeIndicadores indicadores,
    ConfiguracaoVigente vigente,
    TimeProvider tempo,
    ILogger<ExecutorDeReprocessamentos> log) : BackgroundService
{
    public static readonly TimeSpan Intervalo = TimeSpan.FromSeconds(5);

    /// <summary>Executa um pedido pendente, se houver, e devolve como ele terminou.</summary>
    public async Task<PedidoGuardado?> ExecutarUm(CancellationToken cancelamento)
    {
        if (await pedidos.Tomar(tempo.GetUtcNow(), cancelamento).ConfigureAwait(false) is not { } pedido)
        {
            return null;
        }

        try
        {
            pedido = await Executar(pedido, cancelamento).ConfigureAwait(false);
        }
        catch (Exception erro) when (erro is HttpRequestException or ClickHouseException or KafkaException or MongoException or TimeoutException or InvalidOperationException)
        {
            LogFalha(log, pedido.Id, erro.Message);
            pedido = pedido with { Estado = EstadoDoReprocessamento.Falhou, ConcluidoEm = tempo.GetUtcNow(), Erro = erro.Message };
        }

        await pedidos.Atualizar(pedido, cancelamento).ConfigureAwait(false);
        return pedido;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var relogio = new PeriodicTimer(Intervalo, tempo);
        try
        {
            do
            {
                try
                {
                    while (await ExecutarUm(stoppingToken).ConfigureAwait(false) is not null)
                    {
                    }
                }
                catch (Exception erro) when (erro is MongoException or TimeoutException)
                {
                    LogFalha(log, "-", erro.Message);
                }
            }
            while (await relogio.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task<PedidoGuardado> Executar(PedidoGuardado pedido, CancellationToken cancelamento)
    {
        var regua = vigente.Catalogo.Buscar(pedido.ReguaId) ?? throw new InvalidOperationException($"Régua fora do catálogo: {pedido.ReguaId}");
        var configuracao = vigente.Atual;
        var validador = new ValidadorDeResposta(regua, new ConfiguracaoDaValidacao(configuracao.Limites.LimiteDoCorpoEmBytes, configuracao.Amostragens(), configuracao.Mascaras()), tempo);
        var respostas = new ProcessadorDeLote(regua, regua.CommitDasSpecs, validador, opcoes, tempo);
        var paginacoes = new ProcessadorDePaginacoes(regua, primeiraPagina, tempo);
        pedido = pedido with { Antes = await Ic(pedido, cancelamento).ConfigureAwait(false) };
        await pedidos.Atualizar(pedido, cancelamento).ConfigureAwait(false);

        var reprocessadas = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var lote in periodo.Ler(pedido.De, pedido.Ate, opcoes.Worker.TamanhoDoLote, cancelamento).ConfigureAwait(false))
        {
            var doPeriodo = lote.Where(m => m.Topico == opcoes.Kafka.TopicoDeRespostas && NoPeriodo(m.Valor, pedido.De, pedido.Ate)).ToList();
            var linhas = respostas.Processar(doPeriodo);
            Marcar(linhas.Validacoes, pedido.Id);
            Marcar(linhas.Erros, pedido.Id);
            await substituicao.Substituir(pedido.Id, regua.ReguaId, linhas.Validacoes, linhas.Erros, tempo.GetUtcNow(), cancelamento).ConfigureAwait(false);
            reprocessadas.UnionWith(linhas.Validacoes.Select(v => $"{v["role"]}|{v["trace_id"]}"));

            // As regras entre páginas refazem a primeira página só quando ela foi reprocessada aqui (research R2).
            var dasPaginas = lote.Where(m => m.Topico == opcoes.Kafka.TopicoDePaginacoes && PrimeiraPagina(m.Valor) is { } primeira && reprocessadas.Contains(primeira)).ToList();
            var entrePaginas = await paginacoes.Processar(dasPaginas, cancelamento).ConfigureAwait(false);
            Marcar(entrePaginas.Validacoes, pedido.Id);
            Marcar(entrePaginas.Erros, pedido.Id);
            await gravador.Inserir("validacoes", entrePaginas.Validacoes, cancelamento).ConfigureAwait(false);
            await gravador.Inserir("erros_validacao", entrePaginas.Erros, cancelamento).ConfigureAwait(false);
            pedido = pedido with { Lidas = pedido.Lidas + lote.Count, Gravadas = pedido.Gravadas + linhas.Validacoes.Count };
            await pedidos.Atualizar(pedido, cancelamento).ConfigureAwait(false);
        }

        LogConcluido(log, pedido.Id, pedido.Gravadas, regua.ReguaId);
        return pedido with { Estado = EstadoDoReprocessamento.Concluido, ConcluidoEm = tempo.GetUtcNow(), Depois = await Ic(pedido, cancelamento).ConfigureAwait(false) };
    }

    private async Task<IReadOnlyDictionary<string, double?>> Ic(PedidoGuardado pedido, CancellationToken cancelamento) =>
        (await indicadores.Agrupada(new CorteDosIndicadores(), "endpoint", pedido.De, pedido.Ate, cancelamento).ConfigureAwait(false))
            .ToDictionary(c => c.Key, c => c.Value.Ic is { } ic ? Math.Round(ic, 4) : (double?)null, StringComparer.Ordinal);

    private static void Marcar(IEnumerable<JsonObject> linhas, string reprocessamentoId)
    {
        foreach (var linha in linhas)
        {
            linha["reprocessamento_id"] = reprocessamentoId;
        }
    }

    /// <summary>O <c>timestamp</c> da resposta no período; o instante do log é o da ingestão, sempre depois.</summary>
    private static bool NoPeriodo(byte[] valor, DateTimeOffset de, DateTimeOffset ate)
    {
        try
        {
            using var documento = JsonDocument.Parse(valor);
            return documento.RootElement.ValueKind == JsonValueKind.Object
                && documento.RootElement.TryGetProperty("timestamp", out var texto) && texto.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParse(texto.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var quando)
                && quando >= de && quando < ate;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string? PrimeiraPagina(byte[] valor)
    {
        try
        {
            using var documento = JsonDocument.Parse(valor);
            var raiz = documento.RootElement;
            return raiz.ValueKind == JsonValueKind.Object && raiz.TryGetProperty("firstFapiInteractionId", out var primeira) && primeira.ValueKind == JsonValueKind.String
                && raiz.TryGetProperty("role", out var role) && role.ValueKind == JsonValueKind.String
                ? $"{role.GetString()}|{primeira.GetString()}"
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reprocessamento {Id} falhou: {Motivo}")]
    private static partial void LogFalha(ILogger logger, string id, string motivo);

    [LoggerMessage(Level = LogLevel.Information, Message = "Reprocessamento {Id} concluído: {Gravadas} respostas com a régua {Regua}")]
    private static partial void LogConcluido(ILogger logger, string id, long gravadas, string regua);
}
