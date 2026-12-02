using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.Logging;
using Mqd.Dominio.Indicadores;

namespace Mqd.Servico.Indicadores;

/// <summary>A saúde do cliente oficial no mês (RN73). O Validador MQD só lê: não encaminha nada ao cliente oficial.</summary>
public interface IClienteOficial
{
    Task<SaudeDoClienteOficial> Saude(int ano, int mes, DateTimeOffset agora, CancellationToken cancelamento);
}

/// <summary>
/// Pelo Prometheus do cliente oficial: a série diária de relatórios enviados (<c>query_range</c> com passo de 1 dia) e a
/// disponibilidade. Sem URL ou sem resposta, as métricas ficam indisponíveis, e o FC, não informado (research R5).
/// </summary>
public sealed partial class ClienteOficialNoPrometheus(HttpClient http, OpcoesDoMqd opcoes, ILogger<ClienteOficialNoPrometheus> log) : IClienteOficial
{
    public async Task<SaudeDoClienteOficial> Saude(int ano, int mes, DateTimeOffset agora, CancellationToken cancelamento)
    {
        var fechados = SaudeDoClienteOficial.DiasFechadosAte(ano, mes, agora);
        if (opcoes.ClienteOficial.Prometheus is not { } prometheus)
        {
            return SaudeDoClienteOficial.Indisponivel(fechados);
        }

        try
        {
            var inicio = new DateTimeOffset(ano, mes, 1, 0, 0, 0, TimeSpan.Zero);
            var dias = 0;
            if (fechados > 0)
            {
                var fim = inicio.AddDays(fechados - 1);
                var serie = await Consultar(prometheus, $"api/v1/query_range?query={Uri.EscapeDataString(opcoes.ClienteOficial.ConsultaDeRelatorios)}&start={Unix(inicio.AddDays(1))}&end={Unix(fim.AddDays(1))}&step=86400", cancelamento).ConfigureAwait(false);
                dias = serie.EnumerateArray().SelectMany(s => s.GetProperty("values").EnumerateArray()).Count(v => Numero(v[1]) > 0);
            }

            var disponibilidade = await Consultar(prometheus, $"api/v1/query?query={Uri.EscapeDataString(opcoes.ClienteOficial.ConsultaDeDisponibilidade)}&time={Unix(agora)}", cancelamento).ConfigureAwait(false);
            var valor = disponibilidade.EnumerateArray().Select(s => (double?)Numero(s.GetProperty("value")[1])).FirstOrDefault();
            return new SaudeDoClienteOficial(true, fechados, Math.Min(dias, fechados), valor);
        }
        catch (Exception erro) when (erro is HttpRequestException or JsonException or TaskCanceledException or KeyNotFoundException or InvalidOperationException)
        {
            LogIndisponivel(log, erro.Message);
            return SaudeDoClienteOficial.Indisponivel(fechados);
        }
    }

    private async Task<JsonElement> Consultar(Uri prometheus, string caminho, CancellationToken cancelamento)
    {
        var resposta = await http.GetFromJsonAsync<JsonElement>(new Uri(prometheus, caminho), cancelamento).ConfigureAwait(false);
        return resposta.GetProperty("data").GetProperty("result");
    }

    private static double Numero(JsonElement valor) => double.Parse(valor.GetString()!, CultureInfo.InvariantCulture);

    private static string Unix(DateTimeOffset instante) => instante.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Métricas do cliente oficial indisponíveis: {Motivo}")]
    private static partial void LogIndisponivel(ILogger logger, string motivo);
}

/// <summary>O lag do grupo de validação no log: o que falta ler, somado nas partições (ADR-003, UC14).</summary>
public interface ILagDoLog
{
    Task<long?> Lag(CancellationToken cancelamento);
}

/// <summary>Pelo Kafka: o fim de cada partição menos o offset confirmado do grupo.</summary>
public sealed class LagNoKafka(OpcoesDoMqd opcoes) : ILagDoLog
{
    public Task<long?> Lag(CancellationToken cancelamento) => Task.Run<long?>(
        () =>
        {
            try
            {
                using var consumidor = new ConsumerBuilder<Ignore, Ignore>(new ConsumerConfig { BootstrapServers = opcoes.Kafka.Servidores, GroupId = opcoes.Kafka.Grupo }).Build();
                using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = opcoes.Kafka.Servidores }).Build();
                var metadados = admin.GetMetadata(TimeSpan.FromSeconds(2));
                var particoes = metadados.Topics
                    .Where(t => t.Topic == opcoes.Kafka.TopicoDeRespostas || t.Topic == opcoes.Kafka.TopicoDePaginacoes)
                    .SelectMany(t => t.Partitions.Select(p => new TopicPartition(t.Topic, p.PartitionId))).ToList();
                var confirmados = consumidor.Committed(particoes, TimeSpan.FromSeconds(2));
                return confirmados.Sum(c =>
                {
                    var limites = consumidor.QueryWatermarkOffsets(c.TopicPartition, TimeSpan.FromSeconds(2));
                    var lido = c.Offset == Offset.Unset ? limites.Low.Value : c.Offset.Value;
                    return Math.Max(0, limites.High.Value - lido);
                });
            }
            catch (KafkaException)
            {
                return null;
            }
        },
        cancelamento);
}
