using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using Mqd.Dominio.Configuracao;
using Mqd.Regua.Geracao;

namespace Mqd.Servico.Configuracao;

/// <summary>Uma seção gravada pelo back-office: o JSON, a versão (o <c>ETag</c>) e quando mudou.</summary>
public sealed record SecaoGuardada(string Secao, string Valor, long Versao, DateTimeOffset Em);

/// <summary>A régua ativa gravada (RN08); sem registro, vale a embutida com a versão 0.</summary>
public sealed record AtivacaoDaRegua(string ReguaId, long Versao, DateTimeOffset Em);

/// <summary>A configuração editável e a régua ativa (research R2 da spec 007).</summary>
public interface IRepositorioDeConfiguracao
{
    Task<IReadOnlyDictionary<string, SecaoGuardada>> Secoes(CancellationToken cancelamento);

    /// <summary>Grava a versão seguinte à do <c>If-Match</c>; falso quando a guardada já mudou (RN83).</summary>
    Task<bool> Gravar(SecaoGuardada secao, CancellationToken cancelamento);

    Task<AtivacaoDaRegua?> ReguaAtiva(CancellationToken cancelamento);

    /// <summary>Grava a ativação seguinte à do <c>If-Match</c>; falso quando a guardada já mudou.</summary>
    Task<bool> Ativar(AtivacaoDaRegua ativacao, CancellationToken cancelamento);
}

/// <summary>Em memória: para uma instância só e para os testes.</summary>
public sealed class ConfiguracaoEmMemoria : IRepositorioDeConfiguracao
{
    private readonly Lock _trava = new();
    private readonly Dictionary<string, SecaoGuardada> _secoes = new(StringComparer.Ordinal);
    private AtivacaoDaRegua? _ativa;

    public Task<IReadOnlyDictionary<string, SecaoGuardada>> Secoes(CancellationToken cancelamento)
    {
        lock (_trava)
        {
            return Task.FromResult<IReadOnlyDictionary<string, SecaoGuardada>>(new Dictionary<string, SecaoGuardada>(_secoes, StringComparer.Ordinal));
        }
    }

    public Task<bool> Gravar(SecaoGuardada secao, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(secao);
        lock (_trava)
        {
            if ((_secoes.TryGetValue(secao.Secao, out var guardada) ? guardada.Versao : 0) != secao.Versao - 1)
            {
                return Task.FromResult(false);
            }

            _secoes[secao.Secao] = secao;
            return Task.FromResult(true);
        }
    }

    public Task<AtivacaoDaRegua?> ReguaAtiva(CancellationToken cancelamento)
    {
        lock (_trava)
        {
            return Task.FromResult(_ativa);
        }
    }

    public Task<bool> Ativar(AtivacaoDaRegua ativacao, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(ativacao);
        lock (_trava)
        {
            if ((_ativa?.Versao ?? 0) != ativacao.Versao - 1)
            {
                return Task.FromResult(false);
            }

            _ativa = ativacao;
            return Task.FromResult(true);
        }
    }
}

/// <summary>No MongoDB, na coleção <c>configuracao</c>: um documento por seção e o <c>regua-ativa</c>, com a versão.</summary>
public sealed class ConfiguracaoNoMongo(IMongoClient cliente, OpcoesDoMqd opcoes) : IRepositorioDeConfiguracao
{
    public const string IdDaReguaAtiva = "regua-ativa";

    private readonly IMongoCollection<BsonDocument> _colecao = cliente.GetDatabase(opcoes.Mongo.Banco).GetCollection<BsonDocument>("configuracao");

    public async Task<IReadOnlyDictionary<string, SecaoGuardada>> Secoes(CancellationToken cancelamento)
    {
        var documentos = await _colecao.Find(Builders<BsonDocument>.Filter.Ne("_id", IdDaReguaAtiva)).ToListAsync(cancelamento).ConfigureAwait(false);
        return documentos.ToDictionary(
            d => d["_id"].AsString,
            d => new SecaoGuardada(d["_id"].AsString, d["valor"].AsString, d["versao"].ToInt64(), Instante(d["em"])),
            StringComparer.Ordinal);
    }

    public Task<bool> Gravar(SecaoGuardada secao, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(secao);
        return Trocar(secao.Secao, secao.Valor, secao.Versao, secao.Em, cancelamento);
    }

    public async Task<AtivacaoDaRegua?> ReguaAtiva(CancellationToken cancelamento)
    {
        var documento = await _colecao.Find(Builders<BsonDocument>.Filter.Eq("_id", IdDaReguaAtiva)).FirstOrDefaultAsync(cancelamento).ConfigureAwait(false);
        return documento is null ? null : new AtivacaoDaRegua(documento["valor"].AsString, documento["versao"].ToInt64(), Instante(documento["em"]));
    }

    public Task<bool> Ativar(AtivacaoDaRegua ativacao, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(ativacao);
        return Trocar(IdDaReguaAtiva, ativacao.ReguaId, ativacao.Versao, ativacao.Em, cancelamento);
    }

    /// <summary>A versão 1 entra por insert, que falha se outro gravou antes; as seguintes, pelo filtro da versão anterior.</summary>
    private async Task<bool> Trocar(string id, string valor, long versao, DateTimeOffset em, CancellationToken cancelamento)
    {
        var documento = new BsonDocument { ["_id"] = id, ["valor"] = valor, ["versao"] = versao, ["em"] = em.UtcDateTime };
        try
        {
            if (versao == 1)
            {
                await _colecao.InsertOneAsync(documento, cancellationToken: cancelamento).ConfigureAwait(false);
                return true;
            }

            var filtro = Builders<BsonDocument>.Filter.Eq("_id", id) & Builders<BsonDocument>.Filter.Eq("versao", versao - 1);
            return (await _colecao.ReplaceOneAsync(filtro, documento, cancellationToken: cancelamento).ConfigureAwait(false)).ModifiedCount == 1;
        }
        catch (MongoWriteException erro) when (erro.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    private static DateTimeOffset Instante(BsonValue valor) => new(DateTime.SpecifyKind(valor.ToUniversalTime(), DateTimeKind.Utc));
}

/// <summary>As réguas que podem ser ativadas: a embutida mais as geradas na pasta da implantação (research R4 da spec 007).</summary>
public sealed class CatalogoDeReguas
{
    private readonly Dictionary<string, Dominio.Regua.Regua> _reguas;

    public CatalogoDeReguas(OpcoesDoMqd opcoes)
        : this(Ler(opcoes))
    {
    }

    public CatalogoDeReguas(IEnumerable<Dominio.Regua.Regua> reguas)
    {
        ArgumentNullException.ThrowIfNull(reguas);
        var lista = reguas.ToList();
        Embutida = lista[0];
        _reguas = lista.DistinctBy(r => r.ReguaId, StringComparer.Ordinal).ToDictionary(r => r.ReguaId, StringComparer.Ordinal);
    }

    /// <summary>A régua que vale sem ativação gravada.</summary>
    public Dominio.Regua.Regua Embutida { get; }

    public IReadOnlyCollection<Dominio.Regua.Regua> Todas => _reguas.Values;

    public Dominio.Regua.Regua? Buscar(string reguaId) => _reguas.GetValueOrDefault(reguaId);

    private static List<Dominio.Regua.Regua> Ler(OpcoesDoMqd opcoes)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        var reguas = new List<Dominio.Regua.Regua> { FormatoDaRegua.Embutida() };
        if (opcoes.Reguas.Pasta.Length > 0 && Directory.Exists(opcoes.Reguas.Pasta))
        {
            reguas.AddRange(Directory.EnumerateFiles(opcoes.Reguas.Pasta, "*.json").Order(StringComparer.Ordinal).Select(a => FormatoDaRegua.Ler(File.ReadAllText(a))));
        }

        return reguas;
    }
}

/// <summary>
/// A configuração e a régua ativa que valem agora em todos os papéis, relidas a cada <c>Mqd:Configuracao:Intervalo</c>
/// (30 s), para que uma mudança valha em até 1 minuto sem reiniciar (RN80).
/// </summary>
public sealed class ConfiguracaoVigente
{
    private readonly Dominio.Configuracao.Configuracao _daImplantacao;
    private volatile Estado _estado;

    public ConfiguracaoVigente(OpcoesDoMqd opcoes, CatalogoDeReguas catalogo, IRepositorioDeConfiguracao repositorio)
    {
        ArgumentNullException.ThrowIfNull(catalogo);
        _daImplantacao = FormatoDaConfiguracao.DaImplantacao(opcoes);
        Catalogo = catalogo;
        Repositorio = repositorio;
        _estado = new Estado(_daImplantacao, new Dictionary<string, SecaoGuardada>(StringComparer.Ordinal), null, catalogo.Embutida);
    }

    public CatalogoDeReguas Catalogo { get; }

    public IRepositorioDeConfiguracao Repositorio { get; }

    public Dominio.Configuracao.Configuracao Atual => _estado.Configuracao;

    public Dominio.Regua.Regua Regua => _estado.Regua;

    public AtivacaoDaRegua? Ativacao => _estado.Ativacao;

    public long Versao(string secao) => _estado.Secoes.TryGetValue(secao, out var guardada) ? guardada.Versao : 0;

    public static string Etag(long versao) => string.Create(CultureInfo.InvariantCulture, $"\"v{versao}\"");

    /// <summary>Relê as seções e a régua ativa. Uma seção ou régua que não dá para ler fica com o valor anterior.</summary>
    public async Task Atualizar(CancellationToken cancelamento)
    {
        var secoes = await Repositorio.Secoes(cancelamento).ConfigureAwait(false);
        var ativacao = await Repositorio.ReguaAtiva(cancelamento).ConfigureAwait(false);
        var configuracao = _daImplantacao;
        foreach (var secao in Secoes.Todas.Where(Secoes.Editavel))
        {
            if (secoes.TryGetValue(secao, out var guardada) && JsonNode.Parse(guardada.Valor) is JsonObject corpo
                && FormatoDaConfiguracao.Ler(secao, corpo, configuracao).Nova is { } nova)
            {
                configuracao = nova;
            }
        }

        var regua = ativacao is null ? Catalogo.Embutida : Catalogo.Buscar(ativacao.ReguaId) ?? _estado.Regua;
        _estado = new Estado(configuracao, secoes, ativacao, regua);
    }

    private sealed record Estado(Dominio.Configuracao.Configuracao Configuracao, IReadOnlyDictionary<string, SecaoGuardada> Secoes, AtivacaoDaRegua? Ativacao, Dominio.Regua.Regua Regua);
}

/// <summary>Relê a configuração vigente no intervalo; uma falha do banco fica no log e mantém a anterior.</summary>
public sealed partial class ReleituraDaConfiguracao(ConfiguracaoVigente vigente, OpcoesDoMqd opcoes, TimeProvider tempo, ILogger<ReleituraDaConfiguracao> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var relogio = new PeriodicTimer(opcoes.Configuracao.Intervalo, tempo);
        try
        {
            do
            {
                try
                {
                    await vigente.Atualizar(stoppingToken).ConfigureAwait(false);
                }
                catch (Exception erro) when (erro is MongoException or TimeoutException or System.Text.Json.JsonException)
                {
                    LogFalha(log, erro.Message);
                }
            }
            while (await relogio.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Releitura da configuração falhou; segue a anterior: {Motivo}")]
    private static partial void LogFalha(ILogger logger, string motivo);
}
