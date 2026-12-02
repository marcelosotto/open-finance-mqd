using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Mqd.Servico;
using Mqd.Servico.Armazenamento;
using Mqd.Servico.Estado;
using Mqd.Servico.Ingestao;
using StackExchange.Redis;

namespace Mqd.Testes.Integracao;

/// <summary>Spec 005 de ponta a ponta: deduplicação, amostras e log de ingestão, com o Redis de verdade.</summary>
public sealed class IngestaoEGravacaoTests(Infraestrutura infra)
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    private static async Task<long> Contar(ClienteClickHouse clickHouse, string sql, Dictionary<string, string> parametros, long esperado)
    {
        var limite = DateTime.UtcNow.AddSeconds(90);
        while (true)
        {
            var linhas = await clickHouse.Consultar(sql, parametros, Cancelamento);
            var total = ClienteClickHouse.Inteiro(linhas[0]["total"]);
            if (total >= esperado || DateTime.UtcNow > limite)
            {
                return total;
            }

            await Task.Delay(500, Cancelamento);
        }
    }

    [Fact]
    public async Task Evento_repetido_gera_um_resultado_com_amostra_e_dois_registros_de_ingestao()
    {
        await using var fabrica = new FabricaCompleta(infra, "mqd_repetido");
        using var cliente = fabrica.Cliente();
        var evento = EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido());
        var id = new Dictionary<string, string> { ["id"] = evento["fapiInteractionId"]!.GetValue<string>() };
        var clickHouse = fabrica.Services.GetRequiredService<ClienteClickHouse>();
        var metricas = fabrica.Services.GetRequiredService<MetricasDoWorker>();

        using var primeiro = await cliente.PostAsync(new Uri("/ingestao/v1/resposta.capturada", UriKind.Relative), EventosDeTeste.Lote(evento), Cancelamento);
        Assert.Equal(1, await Contar(clickHouse, "SELECT count() AS total FROM mqd_repetido.validacoes WHERE trace_id = {id:String}", id, 1));
        using var segundo = await cliente.PostAsync(new Uri("/ingestao/v1/resposta.capturada", UriKind.Relative), EventosDeTeste.Lote(evento), Cancelamento);
        Assert.Equal((HttpStatusCode.Accepted, HttpStatusCode.Accepted), (primeiro.StatusCode, segundo.StatusCode));

        var limite = DateTime.UtcNow.AddSeconds(90);
        while (metricas.Repetidos < 1 && DateTime.UtcNow < limite)
        {
            await Task.Delay(200, Cancelamento);
        }

        Assert.Equal(1, metricas.Repetidos);
        Assert.Equal(1, await Contar(clickHouse, "SELECT count() AS total FROM mqd_repetido.validacoes WHERE trace_id = {id:String}", id, 1));
        Assert.Equal(1, await Contar(clickHouse, "SELECT count() AS total FROM mqd_repetido.amostras WHERE trace_id = {id:String}", id, 1));
        Assert.Equal(1, await Contar(clickHouse, "SELECT count() AS total FROM mqd_repetido.xfapi_por_erro WHERE trace_id = {id:String}", id, 1));
        var porEvento = new Dictionary<string, string> { ["evento"] = evento["eventId"]!.GetValue<string>() };
        Assert.Equal(2, await Contar(clickHouse, "SELECT count() AS total FROM mqd_repetido.log_ingestao WHERE event_id = {evento:String} AND aceito = 1", porEvento, 2));
    }

    [Fact]
    public async Task Cota_no_redis_vale_para_duas_instancias_e_marca_os_eventos()
    {
        var opcoes = new OpcoesDoMqd { Redis = new OpcoesDoRedis { Prefixo = $"cota-{Guid.NewGuid():N}:" } };
        await using var redisA = await ConnectionMultiplexer.ConnectAsync(infra.Redis.GetConnectionString());
        await using var redisB = await ConnectionMultiplexer.ConnectAsync(infra.Redis.GetConnectionString());
        var instancias = new[] { new EstadoNoRedis(redisA, opcoes, NullLogger<EstadoNoRedis>.Instance), new EstadoNoRedis(redisB, opcoes, NullLogger<EstadoNoRedis>.Instance) };

        var reservas = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => instancias[i % 2].Reservar("amostra:erro:hora", 5, Cancelamento)));
        Assert.Equal(5, reservas.Count(r => r));
        var validade = await redisA.GetDatabase().KeyTimeToLiveAsync($"{opcoes.Redis.Prefixo}amostra:erro:hora");
        Assert.InRange(validade!.Value, TimeSpan.FromMinutes(119), EstadoNoRedis.ValidadeDaCota);

        Assert.Empty(await instancias[0].Vistos([], Cancelamento));
        await instancias[0].Marcar(["e-1", "e-2"], Cancelamento);
        Assert.Equal(["e-2"], await instancias[1].Vistos(["e-2", "e-3"], Cancelamento));
        Assert.True(await redisB.GetDatabase().KeyTimeToLiveAsync($"{opcoes.Redis.Prefixo}evento:e-1") > TimeSpan.FromDays(7));
    }

    [Fact]
    public async Task Redis_fora_do_ar_nao_deduplica_e_fecha_a_cota()
    {
        var configuracao = ConfigurationOptions.Parse("127.0.0.1:1");
        configuracao.AbortOnConnectFail = false;
        configuracao.ConnectTimeout = 200;
        await using var redis = await ConnectionMultiplexer.ConnectAsync(configuracao);
        var estado = new EstadoNoRedis(redis, new OpcoesDoMqd(), NullLogger<EstadoNoRedis>.Instance);

        Assert.Empty(await estado.Vistos(["e-1"], Cancelamento));
        await estado.Marcar(["e-1"], Cancelamento);
        Assert.False(await estado.Reservar("k", 5, Cancelamento));
    }
}
