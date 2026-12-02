using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Mqd.Dominio.Alertas;
using Mqd.Dominio.Indicadores;
using Mqd.Servico;
using Mqd.Servico.Avaliacao;
using Mqd.Servico.Estado;
using Mqd.Servico.Indicadores;

namespace Mqd.Testes;

/// <summary>A saúde do cliente oficial que o cenário pede.</summary>
internal sealed class ClienteOficialFixo : IClienteOficial
{
    public Func<int, int, DateTimeOffset, SaudeDoClienteOficial> Saude { get; set; } = (ano, mes, agora) => SaudeDoClienteOficial.Indisponivel(SaudeDoClienteOficial.DiasFechadosAte(ano, mes, agora));

    Task<SaudeDoClienteOficial> IClienteOficial.Saude(int ano, int mes, DateTimeOffset agora, CancellationToken cancelamento) => Task.FromResult(Saude(ano, mes, agora));
}

/// <summary>Os alertas que iriam aos destinos.</summary>
internal sealed class NotificadorEmMemoria : INotificador
{
    public List<Alerta> Enviados { get; } = [];

    public Task Notificar(Alerta alerta, CancellationToken cancelamento)
    {
        lock (Enviados)
        {
            Enviados.Add(alerta);
        }

        return Task.CompletedTask;
    }
}

/// <summary>O avaliador sobre o gravador em memória, com relógio, cliente oficial e destinos de teste.</summary>
internal sealed class AvaliacaoEmMemoria
{
    public AvaliacaoEmMemoria(DateTimeOffset agora, GravadorEmMemoria? gravador = null, OpcoesDoMqd? opcoes = null, IRepositorioDeEstado? repositorio = null)
    {
        Tempo = new FakeTimeProvider(agora);
        Gravador = gravador ?? new GravadorEmMemoria();
        Opcoes = opcoes ?? new OpcoesDoMqd();
        Repositorio = repositorio ?? new RepositorioEmMemoria();
        Leitura = new LeituraEmMemoria(Gravador, Opcoes.Indicadores.AmbienteDaPrevia);
        Indicadores = new ServicoDeIndicadores(Leitura, Cliente);
        Avaliador = new Avaliador(Opcoes, Leitura, Indicadores, Cliente, Repositorio, Notificador, Tempo, NullLogger<Avaliador>.Instance);
    }

    public FakeTimeProvider Tempo { get; }

    public GravadorEmMemoria Gravador { get; }

    public OpcoesDoMqd Opcoes { get; }

    public IRepositorioDeEstado Repositorio { get; }

    public LeituraEmMemoria Leitura { get; }

    public ClienteOficialFixo Cliente { get; } = new();

    public NotificadorEmMemoria Notificador { get; } = new();

    public ServicoDeIndicadores Indicadores { get; }

    public Avaliador Avaliador { get; }

    public async Task<IReadOnlyList<Alerta>> Alertas() => await Repositorio.Alertas(null, null, 100, 0, CancellationToken.None);

    /// <summary>Linhas de volume no gravador: <paramref name="total"/> validações, <paramref name="comErro"/> delas com erro de schema.</summary>
    public void Volume(string role, string contraparte, string familia, string endpoint, int total, int comErro, DateTimeOffset quando)
    {
        var linhas = Enumerable.Range(0, total).Select(i => LeituraEmMemoria.Linha(role, contraparte, familia, endpoint, quando, i < comErro ? "invalid" : "valid", i < comErro ? 1 : 0)).ToList();
        Gravador.Inserir("validacoes", linhas, CancellationToken.None).GetAwaiter().GetResult();
    }
}
