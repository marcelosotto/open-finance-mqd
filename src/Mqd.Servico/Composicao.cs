using Confluent.Kafka;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Mqd.Dominio.Validacao;
using Mqd.Regua.Geracao;
using Mqd.Servico.Api;
using Mqd.Servico.Armazenamento;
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
        }

        if (opcoes.Tem("worker") || opcoes.Tem("api"))
        {
            servicos.AddHttpClient<ClienteClickHouse>(c => c.Timeout = TimeSpan.FromSeconds(30));
        }

        if (opcoes.Tem("worker"))
        {
            var regua = FormatoDaRegua.Embutida();
            servicos.AddSingleton(sp => new AplicacaoDasMigracoes(sp.GetRequiredService<ClienteClickHouse>(), opcoes, sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<AplicacaoDasMigracoes>>()));
            servicos.AddHostedService(sp => sp.GetRequiredService<AplicacaoDasMigracoes>());
            servicos.AddSingleton(sp => new ValidadorDeResposta(
                regua,
                new ConfiguracaoDaValidacao(opcoes.LimiteDoCorpoEmBytes, ConfiguracaoDaAmostragem.Padrao, ConfiguracaoDaMascara.Padrao),
                sp.GetRequiredService<TimeProvider>()));
            servicos.AddSingleton(sp => new ProcessadorDeLote(regua, regua.CommitDasSpecs, sp.GetRequiredService<ValidadorDeResposta>(), opcoes, sp.GetRequiredService<TimeProvider>()));
            servicos.AddSingleton<ILeituraDaPrimeiraPagina, LeituraDaPrimeiraPagina>();
            servicos.AddSingleton(sp => new ProcessadorDePaginacoes(regua, sp.GetRequiredService<ILeituraDaPrimeiraPagina>(), sp.GetRequiredService<TimeProvider>()));
            servicos.AddHostedService<WorkerDeValidacao>();
        }

        if (opcoes.Tem("api"))
        {
            servicos.AddSingleton<LeituraDeResultados>();
        }

        return opcoes;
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
