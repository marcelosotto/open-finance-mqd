using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Mqd.Servico.Ingestor;

/// <summary>Um evento aceito para gravar no log: a posição no lote, a chave de partição e os bytes como chegaram.</summary>
public sealed record EventoParaOLog(int Posicao, string Chave, byte[] Valor);

/// <summary>O log indisponível: o ingestor responde 503 com <c>Retry-After</c> (RNF04).</summary>
public sealed class LogIndisponivelException(string mensagem, Exception? causa = null) : Exception(mensagem, causa);

/// <summary>O log durável com releitura (ADR-003). Só volta depois da confirmação de todos os eventos.</summary>
public interface ILogDeEventos
{
    /// <summary>Grava os eventos e devolve as posições recusadas pelo próprio log (mensagem grande demais).</summary>
    /// <exception cref="LogIndisponivelException">O log não confirmou a gravação.</exception>
    Task<IReadOnlyList<int>> Gravar(string topico, IReadOnlyList<EventoParaOLog> eventos, CancellationToken cancelamento);
}

/// <summary>O log no Kafka ou Redpanda, com <c>acks=all</c> e produtor idempotente.</summary>
public sealed partial class LogKafka : ILogDeEventos, IDisposable
{
    private readonly IProducer<string, byte[]> _produtor;
    private readonly ILogger<LogKafka> _log;

    public LogKafka(OpcoesDoMqd opcoes, ILogger<LogKafka> log)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        _log = log;
        _produtor = new ProducerBuilder<string, byte[]>(new ProducerConfig
        {
            BootstrapServers = opcoes.Kafka.Servidores,
            Acks = Acks.All,
            EnableIdempotence = true,
            MessageMaxBytes = opcoes.Kafka.MaxBytesDaMensagem + 64 * 1024,
            MessageTimeoutMs = opcoes.Kafka.TempoDeEntregaMs,
            CompressionType = CompressionType.Lz4,
            LingerMs = 5,
        }).Build();
    }

    public async Task<IReadOnlyList<int>> Gravar(string topico, IReadOnlyList<EventoParaOLog> eventos, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(eventos);
        var envios = eventos.Select(async e =>
        {
            try
            {
                await _produtor.ProduceAsync(topico, new Message<string, byte[]> { Key = e.Chave, Value = e.Valor }, cancelamento).ConfigureAwait(false);
                return (int?)null;
            }
            catch (ProduceException<string, byte[]> erro) when (erro.Error.Code is ErrorCode.MsgSizeTooLarge)
            {
                return e.Posicao;
            }
            catch (ProduceException<string, byte[]> erro)
            {
                LogFalhou(_log, topico, erro.Error.Reason);
                throw new LogIndisponivelException($"O log não confirmou: {erro.Error.Reason}", erro);
            }
            catch (KafkaException erro)
            {
                LogFalhou(_log, topico, erro.Error.Reason);
                throw new LogIndisponivelException($"O log não confirmou: {erro.Error.Reason}", erro);
            }
        }).ToList();
        var recusadas = await Task.WhenAll(envios).ConfigureAwait(false);
        return recusadas.OfType<int>().ToList();
    }

    public void Dispose() => _produtor.Dispose();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Gravação no tópico {Topico} falhou: {Motivo}")]
    private static partial void LogFalhou(ILogger logger, string topico, string motivo);
}

/// <summary>Cria os tópicos do MQD na subida, quando configurado (ambiente local).</summary>
public sealed partial class CriacaoDosTopicos(OpcoesDoMqd opcoes, ILogger<CriacaoDosTopicos> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!opcoes.Kafka.CriarTopicos)
        {
            return;
        }

        using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = opcoes.Kafka.Servidores }).Build();
        var kafka = opcoes.Kafka;
        var topicos = new[]
        {
            (kafka.TopicoDeRespostas, kafka.RetencaoEmDias),
            (kafka.TopicoDePaginacoes, kafka.RetencaoEmDias),
            (kafka.TopicoDoLogDeIngestao, kafka.RetencaoDoLogDeIngestaoEmDias),
        }.Select(t => new TopicSpecification
        {
            Name = t.Item1,
            NumPartitions = kafka.Particoes,
            ReplicationFactor = 1,
            Configs = new Dictionary<string, string>
            {
                ["max.message.bytes"] = (kafka.MaxBytesDaMensagem + 64 * 1024).ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["retention.ms"] = TimeSpan.FromDays(t.Item2).TotalMilliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
            },
        }).ToList();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await admin.CreateTopicsAsync(topicos).ConfigureAwait(false);
                return;
            }
            catch (CreateTopicsException erro) when (erro.Results.All(r => r.Error.Code is ErrorCode.NoError or ErrorCode.TopicAlreadyExists))
            {
                return;
            }
            catch (KafkaException erro)
            {
                LogTentativa(log, erro.Message);
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken).ConfigureAwait(false);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Criação dos tópicos falhou, nova tentativa: {Motivo}")]
    private static partial void LogTentativa(ILogger logger, string motivo);
}
