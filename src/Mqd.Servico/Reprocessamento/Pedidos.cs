using MongoDB.Bson;
using MongoDB.Driver;
using Mqd.Dominio.Reprocessamento;
using Mqd.Servico.Estado;

namespace Mqd.Servico.Reprocessamento;

/// <summary>Um pedido de reprocessamento (UC11), com o progresso e o IC por endpoint antes e depois (research R5 da spec 008).</summary>
public sealed record PedidoGuardado(
    string Id,
    DateTimeOffset De,
    DateTimeOffset Ate,
    string ReguaId,
    EstadoDoReprocessamento Estado,
    DateTimeOffset PedidoEm,
    string Usuario,
    DateTimeOffset? IniciadoEm = null,
    DateTimeOffset? ConcluidoEm = null,
    long Lidas = 0,
    long Gravadas = 0,
    IReadOnlyDictionary<string, double?>? Antes = null,
    IReadOnlyDictionary<string, double?>? Depois = null,
    string? Erro = null);

/// <summary>Os pedidos de reprocessamento (research R3 da spec 008).</summary>
public interface IRepositorioDeReprocessamentos
{
    Task Criar(PedidoGuardado pedido, CancellationToken cancelamento);

    Task<PedidoGuardado?> Obter(string id, CancellationToken cancelamento);

    /// <summary>Toma o pendente mais antigo, numa troca atômica para em andamento: duas instâncias nunca pegam o mesmo.</summary>
    Task<PedidoGuardado?> Tomar(DateTimeOffset agora, CancellationToken cancelamento);

    Task Atualizar(PedidoGuardado pedido, CancellationToken cancelamento);
}

/// <summary>Em memória: para uma instância só e para os testes.</summary>
public sealed class ReprocessamentosEmMemoria : IRepositorioDeReprocessamentos
{
    private readonly Lock _trava = new();
    private readonly Dictionary<string, PedidoGuardado> _pedidos = new(StringComparer.Ordinal);

    public Task Criar(PedidoGuardado pedido, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        lock (_trava)
        {
            _pedidos.Add(pedido.Id, pedido);
        }

        return Task.CompletedTask;
    }

    public Task<PedidoGuardado?> Obter(string id, CancellationToken cancelamento)
    {
        lock (_trava)
        {
            return Task.FromResult(_pedidos.GetValueOrDefault(id));
        }
    }

    public Task<PedidoGuardado?> Tomar(DateTimeOffset agora, CancellationToken cancelamento)
    {
        lock (_trava)
        {
            if (_pedidos.Values.Where(p => p.Estado == EstadoDoReprocessamento.Pendente).OrderBy(p => p.PedidoEm).FirstOrDefault() is not { } pendente)
            {
                return Task.FromResult<PedidoGuardado?>(null);
            }

            var tomado = pendente with { Estado = EstadoDoReprocessamento.EmAndamento, IniciadoEm = agora };
            _pedidos[tomado.Id] = tomado;
            return Task.FromResult<PedidoGuardado?>(tomado);
        }
    }

    public Task Atualizar(PedidoGuardado pedido, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        lock (_trava)
        {
            _pedidos[pedido.Id] = pedido;
        }

        return Task.CompletedTask;
    }
}

/// <summary>No MongoDB, na coleção <c>reprocessamentos</c>, com a tomada por <c>FindOneAndUpdate</c>.</summary>
public sealed class ReprocessamentosNoMongo(IMongoClient cliente, OpcoesDoMqd opcoes) : IRepositorioDeReprocessamentos
{
    private readonly IMongoCollection<BsonDocument> _colecao = cliente.GetDatabase(opcoes.Mongo.Banco).GetCollection<BsonDocument>("reprocessamentos");

    public Task Criar(PedidoGuardado pedido, CancellationToken cancelamento) =>
        _colecao.InsertOneAsync(Documento(pedido), cancellationToken: cancelamento);

    public async Task<PedidoGuardado?> Obter(string id, CancellationToken cancelamento)
    {
        var documento = await _colecao.Find(Builders<BsonDocument>.Filter.Eq("_id", id)).FirstOrDefaultAsync(cancelamento).ConfigureAwait(false);
        return documento is null ? null : Pedido(documento);
    }

    public async Task<PedidoGuardado?> Tomar(DateTimeOffset agora, CancellationToken cancelamento)
    {
        var documento = await _colecao.FindOneAndUpdateAsync(
            Builders<BsonDocument>.Filter.Eq("estado", TextosDoReprocessamento.De(EstadoDoReprocessamento.Pendente)),
            Builders<BsonDocument>.Update.Set("estado", TextosDoReprocessamento.De(EstadoDoReprocessamento.EmAndamento)).Set("iniciadoEm", agora.UtcDateTime),
            new FindOneAndUpdateOptions<BsonDocument> { Sort = Builders<BsonDocument>.Sort.Ascending("pedidoEm"), ReturnDocument = ReturnDocument.After },
            cancelamento).ConfigureAwait(false);
        return documento is null ? null : Pedido(documento);
    }

    public Task Atualizar(PedidoGuardado pedido, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return _colecao.ReplaceOneAsync(Builders<BsonDocument>.Filter.Eq("_id", pedido.Id), Documento(pedido), cancellationToken: cancelamento);
    }

    private static BsonDocument Documento(PedidoGuardado pedido)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return new BsonDocument
        {
            ["_id"] = pedido.Id,
            ["de"] = pedido.De.UtcDateTime,
            ["ate"] = pedido.Ate.UtcDateTime,
            ["reguaId"] = pedido.ReguaId,
            ["estado"] = TextosDoReprocessamento.De(pedido.Estado),
            ["pedidoEm"] = pedido.PedidoEm.UtcDateTime,
            ["usuario"] = pedido.Usuario,
            ["iniciadoEm"] = pedido.IniciadoEm is { } inicio ? inicio.UtcDateTime : BsonNull.Value,
            ["concluidoEm"] = pedido.ConcluidoEm is { } fim ? fim.UtcDateTime : BsonNull.Value,
            ["lidas"] = pedido.Lidas,
            ["gravadas"] = pedido.Gravadas,
            ["antes"] = Indices(pedido.Antes),
            ["depois"] = Indices(pedido.Depois),
            ["erro"] = (BsonValue?)pedido.Erro ?? BsonNull.Value,
        };
    }

    private static BsonValue Indices(IReadOnlyDictionary<string, double?>? indices) =>
        indices is null ? BsonNull.Value : new BsonArray(indices.Select(i => new BsonDocument { ["endpoint"] = i.Key, ["ic"] = i.Value is { } ic ? ic : BsonNull.Value }));

    private static Dictionary<string, double?>? Indices(BsonValue valor) =>
        valor.IsBsonNull ? null : valor.AsBsonArray.Select(i => i.AsBsonDocument).ToDictionary(i => i["endpoint"].AsString, i => i["ic"].IsBsonNull ? (double?)null : i["ic"].ToDouble(), StringComparer.Ordinal);

    private static PedidoGuardado Pedido(BsonDocument d) => new(
        d["_id"].AsString,
        Instante(d["de"]),
        Instante(d["ate"]),
        d["reguaId"].AsString,
        TextosDoReprocessamento.Ler(d["estado"].AsString),
        Instante(d["pedidoEm"]),
        d["usuario"].AsString,
        d["iniciadoEm"].IsBsonNull ? null : Instante(d["iniciadoEm"]),
        d["concluidoEm"].IsBsonNull ? null : Instante(d["concluidoEm"]),
        d["lidas"].ToInt64(),
        d["gravadas"].ToInt64(),
        Indices(d["antes"]),
        Indices(d["depois"]),
        d["erro"].IsBsonNull ? null : d["erro"].AsString);

    private static DateTimeOffset Instante(BsonValue valor) => new(DateTime.SpecifyKind(valor.ToUniversalTime(), DateTimeKind.Utc));
}

/// <summary>Os textos do contrato para a situação do pedido.</summary>
public static class TextosDoReprocessamento
{
    public static string De(EstadoDoReprocessamento estado) => estado switch
    {
        EstadoDoReprocessamento.Pendente => "pendente",
        EstadoDoReprocessamento.EmAndamento => "em_andamento",
        EstadoDoReprocessamento.Concluido => "concluido",
        _ => "falhou",
    };

    public static EstadoDoReprocessamento Ler(string texto) => texto switch
    {
        "pendente" => EstadoDoReprocessamento.Pendente,
        "em_andamento" => EstadoDoReprocessamento.EmAndamento,
        "concluido" => EstadoDoReprocessamento.Concluido,
        _ => EstadoDoReprocessamento.Falhou,
    };

    /// <summary>Para o histórico (RN82): uma entrada por pedido aceito.</summary>
    public static EntradaDoHistorico Entrada(PedidoGuardado pedido, string perfil, string motivo, string correlationId, string? aprovador, string? propostaId)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var depois = new System.Text.Json.Nodes.JsonObject { ["de"] = Avaliacao.FormatoDoAlerta.Instante(pedido.De), ["ate"] = Avaliacao.FormatoDoAlerta.Instante(pedido.Ate), ["reguaId"] = pedido.ReguaId };
        return new EntradaDoHistorico(pedido.PedidoEm, "reprocessamento", pedido.Id, "pedido", null, depois.ToJsonString(), pedido.Usuario, perfil, motivo, correlationId, null, aprovador, propostaId);
    }
}
