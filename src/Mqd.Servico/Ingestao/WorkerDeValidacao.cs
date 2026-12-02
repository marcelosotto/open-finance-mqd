using Confluent.Kafka;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Mqd.Servico.Armazenamento;

namespace Mqd.Servico.Ingestao;

/// <summary>
/// O worker de validação (C2): lê os tópicos do MQD no grupo <c>mqd-validacao</c> em lote, entrega o lote à
/// <see cref="GravacaoDoLote"/> e só então confirma o offset. Se a gravação falha, volta ao início do lote e tenta de
/// novo (RNF04).
/// </summary>
public sealed partial class WorkerDeValidacao(
    OpcoesDoMqd opcoes, GravacaoDoLote gravacao, AplicacaoDasMigracoes migracoes, ILogger<WorkerDeValidacao> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await migracoes.Pronto.WaitAsync(stoppingToken).ConfigureAwait(false);
        await Task.Yield();
        using var consumidor = new ConsumerBuilder<string, byte[]>(new ConsumerConfig
        {
            BootstrapServers = opcoes.Kafka.Servidores,
            GroupId = opcoes.Kafka.Grupo,
            EnableAutoCommit = false,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            MaxPartitionFetchBytes = opcoes.Kafka.MaxBytesDaMensagem + 64 * 1024,
            FetchMaxBytes = Math.Max(52_428_800, opcoes.Kafka.MaxBytesDaMensagem * 2),
        }).Build();
        consumidor.Subscribe([opcoes.Kafka.TopicoDeRespostas, opcoes.Kafka.TopicoDePaginacoes, opcoes.Kafka.TopicoDoLogDeIngestao]);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var lote = Ler(consumidor, stoppingToken);
                if (lote.Count == 0)
                {
                    continue;
                }

                try
                {
                    var mensagens = lote.Select(m => new MensagemDoLog(m.Topic, m.Partition.Value, m.Offset.Value, m.Message.Value)).ToList();
                    var resumo = await gravacao.Gravar(mensagens, stoppingToken).ConfigureAwait(false);
                    consumidor.Commit(lote.GroupBy(m => m.TopicPartition).Select(g => new TopicPartitionOffset(g.Key, g.Max(m => m.Offset.Value) + 1)));
                    LogLote(log, resumo.Respostas, resumo.Erros, resumo.Malformados, resumo.Repetidos, resumo.Amostras);
                }
                catch (Exception erro) when (erro is HttpRequestException or ClickHouseException or KafkaException or TaskCanceledException && !stoppingToken.IsCancellationRequested)
                {
                    LogFalha(log, erro.Message);
                    foreach (var inicio in lote.GroupBy(m => m.TopicPartition).Select(g => g.MinBy(m => m.Offset.Value)!))
                    {
                        consumidor.Seek(new TopicPartitionOffset(inicio.TopicPartition, inicio.Offset));
                    }

                    await Task.Delay(opcoes.Worker.EsperaDepoisDeFalha, stoppingToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            consumidor.Close();
        }
    }

    private List<ConsumeResult<string, byte[]>> Ler(IConsumer<string, byte[]> consumidor, CancellationToken cancelamento)
    {
        var lote = new List<ConsumeResult<string, byte[]>>();
        var limite = DateTime.UtcNow + opcoes.Worker.EsperaMaxima;
        while (lote.Count < opcoes.Worker.TamanhoDoLote && DateTime.UtcNow < limite && !cancelamento.IsCancellationRequested)
        {
            var restante = limite - DateTime.UtcNow;
            var resultado = consumidor.Consume(restante > TimeSpan.Zero ? restante : TimeSpan.Zero);
            if (resultado is null)
            {
                break;
            }

            if (!resultado.IsPartitionEOF)
            {
                lote.Add(resultado);
            }
        }

        return lote;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Lote gravado: {Respostas} respostas, {Erros} linhas de erro, {Malformados} malformados pulados, {Repetidos} repetidos descartados, {Amostras} amostras")]
    private static partial void LogLote(ILogger logger, int respostas, int erros, int malformados, int repetidos, int amostras);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Gravação do lote falhou, o lote volta ao início: {Motivo}")]
    private static partial void LogFalha(ILogger logger, string motivo);
}
