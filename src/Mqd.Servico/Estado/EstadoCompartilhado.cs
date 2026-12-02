using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Mqd.Servico.Estado;

/// <summary>Os <c>eventId</c> já gravados (RN13), compartilhados entre as instâncias do worker (ADR-004).</summary>
public interface IDeduplicacao
{
    /// <summary>Os ids já vistos. Sem o Redis, nenhum: o lote segue, e a tabela deduplica pelo <c>trace_id</c>.</summary>
    Task<IReadOnlySet<string>> Vistos(IReadOnlyCollection<string> ids, CancellationToken cancelamento);

    /// <summary>Marca os ids depois da gravação, com a validade da retenção do log + 1 dia.</summary>
    Task Marcar(IReadOnlyCollection<string> ids, CancellationToken cancelamento);
}

/// <summary>Uma cota por chave e hora, atômica no ambiente (RN29, RN43).</summary>
public interface ICotaPorHora
{
    /// <summary>Verdadeiro quando a reserva coube no limite. Sem o Redis, falso: a cota falha fechada.</summary>
    Task<bool> Reservar(string chave, int limite, CancellationToken cancelamento);
}

/// <summary>Em memória: para uma instância só e para os testes.</summary>
public sealed class EstadoEmMemoria : IDeduplicacao, ICotaPorHora
{
    private readonly ConcurrentDictionary<string, byte> _vistos = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, int> _cotas = new(StringComparer.Ordinal);

    public Task<IReadOnlySet<string>> Vistos(IReadOnlyCollection<string> ids, CancellationToken cancelamento) =>
        Task.FromResult<IReadOnlySet<string>>(ids.Where(_vistos.ContainsKey).ToHashSet(StringComparer.Ordinal));

    public Task Marcar(IReadOnlyCollection<string> ids, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(ids);
        foreach (var id in ids)
        {
            _vistos.TryAdd(id, 0);
        }

        return Task.CompletedTask;
    }

    public Task<bool> Reservar(string chave, int limite, CancellationToken cancelamento) =>
        Task.FromResult(_cotas.AddOrUpdate(chave, 1, (_, n) => n + 1) <= limite);
}

/// <summary>No Redis, com o prefixo do ambiente (modelo de dados, Redis).</summary>
public sealed partial class EstadoNoRedis(IConnectionMultiplexer redis, OpcoesDoMqd opcoes, ILogger<EstadoNoRedis> log) : IDeduplicacao, ICotaPorHora
{
    public static readonly TimeSpan ValidadeDaCota = TimeSpan.FromHours(2);

    private string Prefixo => opcoes.Redis.Prefixo;

    public async Task<IReadOnlySet<string>> Vistos(IReadOnlyCollection<string> ids, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return new HashSet<string>();
        }

        try
        {
            var lista = ids.ToList();
            var valores = await redis.GetDatabase().StringGetAsync(lista.Select(id => (RedisKey)$"{Prefixo}evento:{id}").ToArray()).ConfigureAwait(false);
            return lista.Where((_, i) => valores[i].HasValue).ToHashSet(StringComparer.Ordinal);
        }
        catch (Exception erro) when (erro is RedisException or TimeoutException)
        {
            LogSemRedis(log, "deduplicação", erro.Message);
            return new HashSet<string>();
        }
    }

    public async Task Marcar(IReadOnlyCollection<string> ids, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var validade = TimeSpan.FromDays(opcoes.Kafka.RetencaoEmDias + 1);
        try
        {
            var banco = redis.GetDatabase();
            await Task.WhenAll(ids.Select(id => banco.StringSetAsync($"{Prefixo}evento:{id}", 1, validade))).ConfigureAwait(false);
        }
        catch (Exception erro) when (erro is RedisException or TimeoutException)
        {
            LogSemRedis(log, "marcação", erro.Message);
        }
    }

    public async Task<bool> Reservar(string chave, int limite, CancellationToken cancelamento)
    {
        try
        {
            var banco = redis.GetDatabase();
            var chaveCompleta = $"{Prefixo}{chave}";
            var valor = await banco.StringIncrementAsync(chaveCompleta).ConfigureAwait(false);
            if (valor == 1)
            {
                await banco.KeyExpireAsync(chaveCompleta, ValidadeDaCota).ConfigureAwait(false);
            }

            return valor <= limite;
        }
        catch (Exception erro) when (erro is RedisException or TimeoutException)
        {
            LogSemRedis(log, "cota", erro.Message);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Redis indisponível na {Uso}: {Motivo}")]
    private static partial void LogSemRedis(ILogger logger, string uso, string motivo);
}
