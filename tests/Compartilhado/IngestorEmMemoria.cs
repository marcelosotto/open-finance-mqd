using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Mqd.Servico.Ingestor;

namespace Mqd.Testes;

/// <summary>Um log em memória, que pode estar fora do ar ou recusar mensagens grandes.</summary>
internal sealed class LogEmMemoria : ILogDeEventos
{
    public const string TopicoDoLogDeIngestao = "mqd.log-ingestao";

    /// <summary>Os eventos gravados nos tópicos de respostas e paginações.</summary>
    public List<(string Topico, EventoParaOLog Evento)> Gravados { get; } = [];

    /// <summary>Os registros do log de ingestão (RN44), um por evento recebido.</summary>
    public List<System.Text.Json.Nodes.JsonObject> Registros { get; } = [];

    public bool ForaDoAr { get; set; }

    public int? LimiteDeBytes { get; set; }

    public Task<IReadOnlyList<int>> Gravar(string topico, IReadOnlyList<EventoParaOLog> eventos, CancellationToken cancelamento)
    {
        if (ForaDoAr)
        {
            throw new LogIndisponivelException("fora do ar");
        }

        if (topico == TopicoDoLogDeIngestao)
        {
            Registros.AddRange(eventos.Select(e => System.Text.Json.Nodes.JsonNode.Parse(e.Valor)!.AsObject()));
            return Task.FromResult<IReadOnlyList<int>>([]);
        }

        var grandes = eventos.Where(e => e.Valor.Length > LimiteDeBytes).Select(e => e.Posicao).ToList();
        Gravados.AddRange(eventos.Where(e => !grandes.Contains(e.Posicao)).Select(e => (topico, e)));
        return Task.FromResult<IReadOnlyList<int>>(grandes);
    }
}

/// <summary>O ingestor sozinho, com o log em memória.</summary>
internal sealed class FabricaDoIngestor(IReadOnlyDictionary<string, string>? configuracao = null) : WebApplicationFactory<Mqd.Host.MarcaDoHost>
{
    public LogEmMemoria Log { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        foreach (var (chave, valor) in configuracao ?? new Dictionary<string, string>())
        {
            builder.UseSetting(chave, valor);
        }

        builder.UseSetting("Mqd:Papeis", "ingestor");
        builder.UseSetting("Mqd:TokenDeServico", EventosDeTeste.Token);
        builder.UseSetting("Mqd:Kafka:CriarTopicos", "false");
        builder.ConfigureServices(s => s.AddSingleton<ILogDeEventos>(Log));
    }

    public HttpClient Cliente(bool comToken = true, string token = EventosDeTeste.Token)
    {
        var cliente = CreateClient();
        if (comToken)
        {
            cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return cliente;
    }
}
