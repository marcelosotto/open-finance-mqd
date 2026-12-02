using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Mqd.Servico.Ingestor;

namespace Mqd.Testes;

/// <summary>Um log em memória, que pode estar fora do ar ou recusar mensagens grandes.</summary>
internal sealed class LogEmMemoria : ILogDeEventos
{
    public List<(string Topico, EventoParaOLog Evento)> Gravados { get; } = [];

    public bool ForaDoAr { get; set; }

    public int? LimiteDeBytes { get; set; }

    public Task<IReadOnlyList<int>> Gravar(string topico, IReadOnlyList<EventoParaOLog> eventos, CancellationToken cancelamento)
    {
        if (ForaDoAr)
        {
            throw new LogIndisponivelException("fora do ar");
        }

        var grandes = eventos.Where(e => e.Valor.Length > LimiteDeBytes).Select(e => e.Posicao).ToList();
        Gravados.AddRange(eventos.Where(e => !grandes.Contains(e.Posicao)).Select(e => (topico, e)));
        return Task.FromResult<IReadOnlyList<int>>(grandes);
    }
}

/// <summary>O ingestor sozinho, com o log em memória.</summary>
internal sealed class FabricaDoIngestor : WebApplicationFactory<Mqd.Host.MarcaDoHost>
{
    public LogEmMemoria Log { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Mqd:Papeis", "ingestor");
        builder.UseSetting("Mqd:TokenDeServico", EventosDeTeste.Token);
        builder.UseSetting("Mqd:Kafka:CriarTopicos", "false");
        builder.ConfigureServices(s => s.AddSingleton<ILogDeEventos>(Log));
    }

    public HttpClient Cliente(bool comToken = true)
    {
        var cliente = CreateClient();
        if (comToken)
        {
            cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", EventosDeTeste.Token);
        }

        return cliente;
    }
}
