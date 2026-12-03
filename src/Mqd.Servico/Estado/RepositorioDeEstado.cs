using System.Text.Json.Nodes;
using MongoDB.Bson;
using MongoDB.Driver;
using Mqd.Dominio.Alertas;
using Mqd.Dominio.Ciclo;
using Mqd.Dominio.Validacao;

namespace Mqd.Servico.Estado;

/// <summary>Uma mudança no histórico (RN67, RN82): quem, quando, o quê, antes e depois.</summary>
public sealed record EntradaDoHistorico(
    DateTimeOffset Quando, string Entidade, string EntidadeId, string Acao, string? Antes, string? Depois,
    string Usuario, string Perfil, string Motivo, string CorrelationId, string? Secao = null, string? Aprovador = null, string? PropostaId = null);

/// <summary>O estado dos erros de qualidade e dos alertas (ADR-004).</summary>
public interface IRepositorioDeEstado
{
    Task<IReadOnlyDictionary<string, SituacaoDoErro>> Erros(CancellationToken cancelamento);

    Task SalvarErros(IReadOnlyCollection<SituacaoDoErro> erros, CancellationToken cancelamento);

    Task<IReadOnlyList<Alerta>> AlertasEmAberto(CancellationToken cancelamento);

    Task<Alerta?> Alerta(string id, CancellationToken cancelamento);

    /// <summary>Os alertas do filtro, do mais recente ao mais antigo, com um a mais para saber se há próxima página.</summary>
    Task<IReadOnlyList<Alerta>> Alertas(EstadoDoAlerta? estado, Nivel? nivel, int limite, int deslocamento, CancellationToken cancelamento, string? contraparte = null);

    /// <summary>
    /// Grava o alerta novo (versão 1) ou a versão seguinte à guardada. Falso em conflito: outra instância abriu a mesma
    /// chave ou mudou o alerta antes (RN66).
    /// </summary>
    Task<bool> Salvar(Alerta alerta, CancellationToken cancelamento);

    Task Registrar(EntradaDoHistorico entrada, CancellationToken cancelamento);

    Task<IReadOnlyList<EntradaDoHistorico>> Historico(string entidadeId, CancellationToken cancelamento);

    /// <summary>As entradas das entidades, da mais recente à mais antiga, com uma a mais para saber se há próxima página.</summary>
    Task<IReadOnlyList<EntradaDoHistorico>> Historico(IReadOnlyCollection<string> entidades, string? secao, int limite, int deslocamento, CancellationToken cancelamento);
}

/// <summary>Os textos do contrato para os enums dos alertas e erros.</summary>
public static class TextosDoEstado
{
    public static string De<T>(T valor)
        where T : struct, Enum => valor.ToString().ToLowerInvariant();

    public static T Ler<T>(string texto)
        where T : struct, Enum => Enum.Parse<T>(texto, ignoreCase: true);
}

/// <summary>Em memória: para uma instância só e para os testes.</summary>
public sealed class RepositorioEmMemoria : IRepositorioDeEstado
{
    private readonly Lock _trava = new();
    private readonly Dictionary<string, SituacaoDoErro> _erros = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Alerta> _alertas = new(StringComparer.Ordinal);
    private readonly List<EntradaDoHistorico> _historico = [];

    public Task<IReadOnlyDictionary<string, SituacaoDoErro>> Erros(CancellationToken cancelamento)
    {
        lock (_trava)
        {
            return Task.FromResult<IReadOnlyDictionary<string, SituacaoDoErro>>(new Dictionary<string, SituacaoDoErro>(_erros, StringComparer.Ordinal));
        }
    }

    public Task SalvarErros(IReadOnlyCollection<SituacaoDoErro> erros, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(erros);
        lock (_trava)
        {
            foreach (var erro in erros)
            {
                _erros[erro.Chave] = erro;
            }
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Alerta>> AlertasEmAberto(CancellationToken cancelamento)
    {
        lock (_trava)
        {
            return Task.FromResult<IReadOnlyList<Alerta>>([.. _alertas.Values.Where(a => a.EmAberto)]);
        }
    }

    public Task<Alerta?> Alerta(string id, CancellationToken cancelamento)
    {
        lock (_trava)
        {
            return Task.FromResult(_alertas.GetValueOrDefault(id));
        }
    }

    public Task<IReadOnlyList<Alerta>> Alertas(EstadoDoAlerta? estado, Nivel? nivel, int limite, int deslocamento, CancellationToken cancelamento, string? contraparte = null)
    {
        lock (_trava)
        {
            return Task.FromResult<IReadOnlyList<Alerta>>([.. _alertas.Values
                .Where(a => (estado is null || a.Estado == estado) && (nivel is null || a.Nivel == nivel) && (contraparte is null || a.Contraparte == contraparte))
                .OrderByDescending(a => a.AtualizadoEm).ThenBy(a => a.Id, StringComparer.Ordinal)
                .Skip(deslocamento).Take(limite + 1)]);
        }
    }

    public Task<bool> Salvar(Alerta alerta, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(alerta);
        lock (_trava)
        {
            var guardado = _alertas.GetValueOrDefault(alerta.Id);
            var versaoCerta = guardado is null ? alerta.Versao == 1 : guardado.Versao == alerta.Versao - 1;
            var chaveLivre = !alerta.EmAberto || !_alertas.Values.Any(a => a.Id != alerta.Id && a.EmAberto && a.Chave == alerta.Chave);
            if (!versaoCerta || !chaveLivre)
            {
                return Task.FromResult(false);
            }

            _alertas[alerta.Id] = alerta;
            return Task.FromResult(true);
        }
    }

    public Task Registrar(EntradaDoHistorico entrada, CancellationToken cancelamento)
    {
        lock (_trava)
        {
            _historico.Add(entrada);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<EntradaDoHistorico>> Historico(string entidadeId, CancellationToken cancelamento)
    {
        lock (_trava)
        {
            return Task.FromResult<IReadOnlyList<EntradaDoHistorico>>([.. _historico.Where(h => h.EntidadeId == entidadeId)]);
        }
    }

    public Task<IReadOnlyList<EntradaDoHistorico>> Historico(IReadOnlyCollection<string> entidades, string? secao, int limite, int deslocamento, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(entidades);
        lock (_trava)
        {
            return Task.FromResult<IReadOnlyList<EntradaDoHistorico>>([.. _historico
                .Where(h => entidades.Contains(h.Entidade) && (secao is null || h.Secao == secao))
                .Reverse().Skip(deslocamento).Take(limite + 1)]);
        }
    }
}

/// <summary>
/// No MongoDB (banco <c>mqd</c>): <c>erros_qualidade</c>, <c>alertas</c> e <c>historico</c>. Um índice único parcial em
/// <c>chaveAberta</c> garante um alerta aberto por chave entre instâncias (research R6 da spec 006).
/// </summary>
public sealed class RepositorioNoMongo : IRepositorioDeEstado
{
    private readonly IMongoCollection<BsonDocument> _erros;
    private readonly IMongoCollection<BsonDocument> _alertas;
    private readonly IMongoCollection<BsonDocument> _historico;
    private readonly Lazy<Task> _indices;

    public RepositorioNoMongo(IMongoClient cliente, OpcoesDoMqd opcoes)
    {
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(opcoes);
        var banco = cliente.GetDatabase(opcoes.Mongo.Banco);
        _erros = banco.GetCollection<BsonDocument>("erros_qualidade");
        _alertas = banco.GetCollection<BsonDocument>("alertas");
        _historico = banco.GetCollection<BsonDocument>("historico");
        _indices = new Lazy<Task>(CriarIndices);
    }

    public async Task<IReadOnlyDictionary<string, SituacaoDoErro>> Erros(CancellationToken cancelamento)
    {
        var documentos = await _erros.Find(FilterDefinition<BsonDocument>.Empty).ToListAsync(cancelamento).ConfigureAwait(false);
        return documentos.Select(d => new SituacaoDoErro(
            d["_id"].AsString,
            TextosDoEstado.Ler<EstadoDoErro>(d["estado"].AsString),
            Instante(d["primeiraVez"]),
            Instante(d["ultimaVez"]),
            d["primeiraEvidencia"].AsString,
            d["resolvidoEm"].IsBsonNull ? null : Instante(d["resolvidoEm"]))).ToDictionary(e => e.Chave, StringComparer.Ordinal);
    }

    public async Task SalvarErros(IReadOnlyCollection<SituacaoDoErro> erros, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(erros);
        if (erros.Count == 0)
        {
            return;
        }

        var escritas = erros.Select(e => new ReplaceOneModel<BsonDocument>(
            Builders<BsonDocument>.Filter.Eq("_id", e.Chave),
            new BsonDocument
            {
                ["_id"] = e.Chave,
                ["estado"] = TextosDoEstado.De(e.Estado),
                ["primeiraVez"] = e.PrimeiraVez.UtcDateTime,
                ["ultimaVez"] = e.UltimaVez.UtcDateTime,
                ["primeiraEvidencia"] = e.PrimeiraEvidencia,
                ["resolvidoEm"] = e.ResolvidoEm is { } resolvido ? resolvido.UtcDateTime : BsonNull.Value,
            })
        { IsUpsert = true }).ToList();
        await _erros.BulkWriteAsync(escritas, cancellationToken: cancelamento).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Alerta>> AlertasEmAberto(CancellationToken cancelamento) =>
        [.. (await _alertas.Find(Builders<BsonDocument>.Filter.Exists("chaveAberta")).ToListAsync(cancelamento).ConfigureAwait(false)).Select(Alerta)];

    public async Task<Alerta?> Alerta(string id, CancellationToken cancelamento)
    {
        var documento = await _alertas.Find(Builders<BsonDocument>.Filter.Eq("_id", id)).FirstOrDefaultAsync(cancelamento).ConfigureAwait(false);
        return documento is null ? null : Alerta(documento);
    }

    public async Task<IReadOnlyList<Alerta>> Alertas(EstadoDoAlerta? estado, Nivel? nivel, int limite, int deslocamento, CancellationToken cancelamento, string? contraparte = null)
    {
        var filtro = Builders<BsonDocument>.Filter.Empty;
        if (contraparte is not null)
        {
            filtro &= Builders<BsonDocument>.Filter.Eq("contraparte", contraparte);
        }

        if (estado is { } e)
        {
            filtro &= Builders<BsonDocument>.Filter.Eq("estado", TextosDoEstado.De(e));
        }

        if (nivel is { } n)
        {
            filtro &= Builders<BsonDocument>.Filter.Eq("nivel", TextosDoEstado.De(n));
        }

        var documentos = await _alertas.Find(filtro).Sort(Builders<BsonDocument>.Sort.Descending("atualizadoEm").Ascending("_id"))
            .Skip(deslocamento).Limit(limite + 1).ToListAsync(cancelamento).ConfigureAwait(false);
        return [.. documentos.Select(Alerta)];
    }

    public async Task<bool> Salvar(Alerta alerta, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(alerta);
        await _indices.Value.ConfigureAwait(false);
        var documento = Documento(alerta);
        try
        {
            if (alerta.Versao == 1)
            {
                await _alertas.InsertOneAsync(documento, cancellationToken: cancelamento).ConfigureAwait(false);
                return true;
            }

            var filtro = Builders<BsonDocument>.Filter.Eq("_id", alerta.Id) & Builders<BsonDocument>.Filter.Eq("versao", alerta.Versao - 1);
            var resultado = await _alertas.ReplaceOneAsync(filtro, documento, cancellationToken: cancelamento).ConfigureAwait(false);
            return resultado.ModifiedCount == 1;
        }
        catch (MongoWriteException erro) when (erro.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    public async Task Registrar(EntradaDoHistorico entrada, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        await _historico.InsertOneAsync(
            new BsonDocument
            {
                ["quando"] = entrada.Quando.UtcDateTime,
                ["entidade"] = entrada.Entidade,
                ["entidadeId"] = entrada.EntidadeId,
                ["acao"] = entrada.Acao,
                ["antes"] = (BsonValue?)entrada.Antes ?? BsonNull.Value,
                ["depois"] = (BsonValue?)entrada.Depois ?? BsonNull.Value,
                ["usuario"] = entrada.Usuario,
                ["perfil"] = entrada.Perfil,
                ["motivo"] = entrada.Motivo,
                ["correlationId"] = entrada.CorrelationId,
                ["secao"] = (BsonValue?)entrada.Secao ?? BsonNull.Value,
                ["aprovador"] = (BsonValue?)entrada.Aprovador ?? BsonNull.Value,
                ["propostaId"] = (BsonValue?)entrada.PropostaId ?? BsonNull.Value,
            },
            cancellationToken: cancelamento).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<EntradaDoHistorico>> Historico(string entidadeId, CancellationToken cancelamento)
    {
        var documentos = await _historico.Find(Builders<BsonDocument>.Filter.Eq("entidadeId", entidadeId)).Sort(Builders<BsonDocument>.Sort.Ascending("quando"))
            .ToListAsync(cancelamento).ConfigureAwait(false);
        return [.. documentos.Select(Entrada)];
    }

    public async Task<IReadOnlyList<EntradaDoHistorico>> Historico(IReadOnlyCollection<string> entidades, string? secao, int limite, int deslocamento, CancellationToken cancelamento)
    {
        var filtro = Builders<BsonDocument>.Filter.In("entidade", entidades);
        if (secao is not null)
        {
            filtro &= Builders<BsonDocument>.Filter.Eq("secao", secao);
        }

        var documentos = await _historico.Find(filtro).Sort(Builders<BsonDocument>.Sort.Descending("quando").Descending("_id"))
            .Skip(deslocamento).Limit(limite + 1).ToListAsync(cancelamento).ConfigureAwait(false);
        return [.. documentos.Select(Entrada)];
    }

    private static EntradaDoHistorico Entrada(BsonDocument d) => new(
        Instante(d["quando"]), d["entidade"].AsString, d["entidadeId"].AsString, d["acao"].AsString,
        Texto(d, "antes"), Texto(d, "depois"), d["usuario"].AsString, d["perfil"].AsString, d["motivo"].AsString, d["correlationId"].AsString,
        Texto(d, "secao"), Texto(d, "aprovador"), Texto(d, "propostaId"));

    private static string? Texto(BsonDocument d, string campo) => d.TryGetValue(campo, out var valor) && !valor.IsBsonNull ? valor.AsString : null;

    private async Task CriarIndices()
    {
        await _alertas.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending("chaveAberta"),
                new CreateIndexOptions<BsonDocument> { Unique = true, Name = "um_aberto_por_chave", PartialFilterExpression = Builders<BsonDocument>.Filter.Exists("chaveAberta") }),
            new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending("estado").Descending("atualizadoEm")),
        ]).ConfigureAwait(false);
        await _historico.Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending("entidadeId").Ascending("quando"))).ConfigureAwait(false);
        await _historico.Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending("entidade").Descending("quando"))).ConfigureAwait(false);
    }

    private static BsonDocument Documento(Alerta alerta)
    {
        var documento = new BsonDocument
        {
            ["_id"] = alerta.Id,
            ["gatilho"] = alerta.Gatilho.ToString(),
            ["nivel"] = TextosDoEstado.De(alerta.Nivel),
            ["estado"] = TextosDoEstado.De(alerta.Estado),
            ["role"] = Codigos.De(alerta.Role),
            ["contraparte"] = alerta.Contraparte,
            ["alvo"] = alerta.Alvo,
            ["chave"] = alerta.Chave,
            ["abertoEm"] = alerta.AbertoEm.UtcDateTime,
            ["atualizadoEm"] = alerta.AtualizadoEm.UtcDateTime,
            ["evidencia"] = BsonDocument.Parse(alerta.Evidencia.ToJsonString()),
            ["destinos"] = new BsonArray(alerta.Destinos.Select(TextosDoEstado.De)),
            ["janelasNormais"] = alerta.JanelasNormais,
            ["versao"] = alerta.Versao,
        };
        if (alerta.EmAberto)
        {
            documento["chaveAberta"] = alerta.Chave;
        }

        return documento;
    }

    private static Alerta Alerta(BsonDocument d) => new(
        d["_id"].AsString,
        Enum.Parse<Gatilho>(d["gatilho"].AsString),
        TextosDoEstado.Ler<Nivel>(d["nivel"].AsString),
        TextosDoEstado.Ler<EstadoDoAlerta>(d["estado"].AsString),
        Codigos.RoleDe(d["role"].AsString),
        d["contraparte"].AsString,
        d["alvo"].AsString,
        Instante(d["abertoEm"]),
        Instante(d["atualizadoEm"]),
        JsonNode.Parse(d["evidencia"].AsBsonDocument.ToJson(new MongoDB.Bson.IO.JsonWriterSettings { OutputMode = MongoDB.Bson.IO.JsonOutputMode.RelaxedExtendedJson }))!.AsObject(),
        [.. d["destinos"].AsBsonArray.Select(v => TextosDoEstado.Ler<Destino>(v.AsString))],
        d["janelasNormais"].AsInt32,
        d["versao"].ToInt64());

    private static DateTimeOffset Instante(BsonValue valor) => new(DateTime.SpecifyKind(valor.ToUniversalTime(), DateTimeKind.Utc));
}
