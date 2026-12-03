using Confluent.Kafka;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Mqd.Dominio.Validacao;
using Mqd.Regua.Geracao;
using Mqd.Servico.Api;
using Mqd.Servico.Armazenamento;
using Mqd.Servico.Avaliacao;
using Mqd.Servico.Configuracao;
using Mqd.Servico.Estado;
using Mqd.Servico.Indicadores;
using Mqd.Servico.Ingestao;
using Mqd.Servico.Ingestor;
using Mqd.Validacao;

namespace Mqd.Servico;

/// <summary>Liga os papéis do processo: <c>ingestor</c>, <c>worker</c> e <c>api</c>, da mesma imagem.</summary>
public static class Composicao
{
    public static OpcoesDoMqd Adicionar(WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var opcoes = builder.Configuration.GetSection(OpcoesDoMqd.Secao).Get<OpcoesDoMqd>() ?? new OpcoesDoMqd();
        var servicos = builder.Services;
        servicos.AddSingleton(opcoes);
        servicos.TryAddSingleton(TimeProvider.System);
        servicos.AddProblemDetails();

        if (opcoes.Tem("ingestor"))
        {
            servicos.TryAddSingleton<ILogDeEventos, LogKafka>();
            servicos.AddHostedService<CriacaoDosTopicos>();
            servicos.AddSingleton(sp => new Dominio.Ingestao.LimiteDeTaxa(opcoes.Ingestor.EventosPorSegundo, opcoes.Ingestor.Rajada, sp.GetRequiredService<TimeProvider>()));
        }

        if (opcoes.Tem("worker") || opcoes.Tem("api") || opcoes.Tem("avaliador"))
        {
            servicos.AddHttpClient<ClienteClickHouse>(c => c.Timeout = TimeSpan.FromSeconds(30));
            servicos.TryAddSingleton<IGravadorDeLinhas>(sp => sp.GetRequiredService<ClienteClickHouse>());
            AdicionarConfiguracao(servicos, opcoes);
        }

        if (opcoes.Tem("worker"))
        {
            servicos.AddSingleton(sp => new AplicacaoDasMigracoes(sp.GetRequiredService<ClienteClickHouse>(), opcoes, sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<AplicacaoDasMigracoes>>()));
            servicos.AddHostedService(sp => sp.GetRequiredService<AplicacaoDasMigracoes>());
            servicos.AddSingleton<ILeituraDaPrimeiraPagina, LeituraDaPrimeiraPagina>();
            servicos.AddSingleton<ValidacaoVigente>();
            AdicionarEstado(servicos, opcoes);
            servicos.AddSingleton<MetricasDoWorker>();
            servicos.AddSingleton(sp => new GravacaoDoLote(
                opcoes, sp.GetRequiredService<ValidacaoVigente>(), sp.GetRequiredService<IDeduplicacao>(), sp.GetRequiredService<ICotaPorHora>(),
                sp.GetRequiredService<IGravadorDeLinhas>(), sp.GetRequiredService<MetricasDoWorker>()));
            servicos.AddHostedService<WorkerDeValidacao>();
            servicos.TryAddSingleton<Reprocessamento.ILeituraDoPeriodo, Reprocessamento.LeituraDoPeriodoNoKafka>();
            servicos.TryAddSingleton<Reprocessamento.ISubstituicaoDeResultados, Reprocessamento.SubstituicaoNoClickHouse>();
            servicos.AddSingleton<Reprocessamento.ExecutorDeReprocessamentos>();
            servicos.AddHostedService(sp => sp.GetRequiredService<Reprocessamento.ExecutorDeReprocessamentos>());
        }

        if (opcoes.Tem("api") || opcoes.Tem("avaliador") || opcoes.Tem("worker"))
        {
            AdicionarIndicadores(servicos, opcoes);
        }

        if (opcoes.Tem("api"))
        {
            servicos.TryAddSingleton<ILeituraDeResultados, LeituraDeResultados>();
            servicos.TryAddSingleton<ILeituraDaInvestigacao, LeituraDaInvestigacao>();
            servicos.TryAddSingleton<ILeituraDoLog, LeituraDoLogNoKafka>();
        }

        if (opcoes.Tem("avaliador"))
        {
            servicos.AddHttpClient<INotificador, NotificadorPorWebhook>(c => c.Timeout = TimeSpan.FromSeconds(10));
            servicos.AddSingleton<Avaliador>();
            servicos.AddHostedService(sp => sp.GetRequiredService<Avaliador>());
        }

        return opcoes;
    }

    /// <summary>A configuração editável e a régua ativa no MongoDB (sem conexão, em memória), relidas no intervalo (RN80).</summary>
    private static void AdicionarConfiguracao(IServiceCollection servicos, OpcoesDoMqd opcoes)
    {
        servicos.TryAddSingleton(_ => new CatalogoDeReguas(opcoes));
        if (opcoes.Mongo.Conexao.Length == 0)
        {
            servicos.TryAddSingleton<IRepositorioDeConfiguracao, ConfiguracaoEmMemoria>();
            servicos.TryAddSingleton<Reprocessamento.IRepositorioDeReprocessamentos, Reprocessamento.ReprocessamentosEmMemoria>();
            servicos.TryAddSingleton<RetornoOficial.IRepositorioDoRetorno, RetornoOficial.RetornoEmMemoria>();
        }
        else
        {
            servicos.TryAddSingleton<MongoDB.Driver.IMongoClient>(_ => new MongoDB.Driver.MongoClient(opcoes.Mongo.Conexao));
            servicos.TryAddSingleton<IRepositorioDeConfiguracao, ConfiguracaoNoMongo>();
            servicos.TryAddSingleton<Reprocessamento.IRepositorioDeReprocessamentos, Reprocessamento.ReprocessamentosNoMongo>();
            servicos.TryAddSingleton<RetornoOficial.IRepositorioDoRetorno, RetornoOficial.RetornoNoMongo>();
        }

        servicos.TryAddSingleton<ConfiguracaoVigente>();
        servicos.AddHostedService<ReleituraDaConfiguracao>();
    }

    /// <summary>As leituras dos indicadores, o cliente oficial, o lag do log e o estado no MongoDB (sem conexão, em memória).</summary>
    private static void AdicionarIndicadores(IServiceCollection servicos, OpcoesDoMqd opcoes)
    {
        servicos.TryAddSingleton<ILeituraDeIndicadores, LeituraDeIndicadores>();
        servicos.AddHttpClient<IClienteOficial, ClienteOficialNoPrometheus>(c => c.Timeout = TimeSpan.FromSeconds(5));
        servicos.TryAddSingleton<ILagDoLog, LagNoKafka>();
        servicos.TryAddSingleton<IFonteDoIr, RetornoOficial.FonteDoIr>();
        servicos.TryAddSingleton<ServicoDeIndicadores>();
        servicos.TryAddSingleton<RetornoOficial.ServicoDoRetorno>();
        if (opcoes.Mongo.Conexao.Length == 0)
        {
            servicos.TryAddSingleton<IRepositorioDeEstado, RepositorioEmMemoria>();
        }
        else
        {
            servicos.TryAddSingleton<MongoDB.Driver.IMongoClient>(_ => new MongoDB.Driver.MongoClient(opcoes.Mongo.Conexao));
            servicos.TryAddSingleton<IRepositorioDeEstado, RepositorioNoMongo>();
        }
    }

    /// <summary>A idempotência e a cota no Redis (ADR-004); sem conexão, na memória da instância, com aviso.</summary>
    private static void AdicionarEstado(IServiceCollection servicos, OpcoesDoMqd opcoes)
    {
        if (opcoes.Redis.Conexao.Length == 0)
        {
            servicos.TryAddSingleton<EstadoEmMemoria>();
        }
        else
        {
            servicos.TryAddSingleton<StackExchange.Redis.IConnectionMultiplexer>(_ =>
            {
                var configuracao = StackExchange.Redis.ConfigurationOptions.Parse(opcoes.Redis.Conexao);
                configuracao.AbortOnConnectFail = false;
                return StackExchange.Redis.ConnectionMultiplexer.Connect(configuracao);
            });
            servicos.TryAddSingleton<EstadoNoRedis>();
        }

        servicos.TryAddSingleton<IDeduplicacao>(sp => (IDeduplicacao?)sp.GetService<EstadoNoRedis>() ?? sp.GetRequiredService<EstadoEmMemoria>());
        servicos.TryAddSingleton<ICotaPorHora>(sp => (ICotaPorHora?)sp.GetService<EstadoNoRedis>() ?? sp.GetRequiredService<EstadoEmMemoria>());
    }

    public static void Mapear(WebApplication app, OpcoesDoMqd opcoes)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(opcoes);
        if (opcoes.Tem("ingestor"))
        {
            RotasDoIngestor.Mapear(app);
        }

        if (opcoes.Tem("api"))
        {
            RotasDaApi.Mapear(app, cancelamento => LogPronto(opcoes, cancelamento));
            Contrato.Publicar(app);
        }
        else
        {
            app.MapGet("/saude/vivo", () => Microsoft.AspNetCore.Http.Results.Ok(new { estado = "vivo" }));
        }
    }

    /// <summary>O Kafka responde aos metadados em até 2 s.</summary>
    private static Task<bool> LogPronto(OpcoesDoMqd opcoes, CancellationToken cancelamento) => Task.Run(
        () =>
        {
            try
            {
                using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = opcoes.Kafka.Servidores }).Build();
                return admin.GetMetadata(TimeSpan.FromSeconds(2)).Brokers.Count > 0;
            }
            catch (KafkaException)
            {
                return false;
            }
        },
        cancelamento);
}
