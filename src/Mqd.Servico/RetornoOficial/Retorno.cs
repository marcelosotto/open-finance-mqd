using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using MongoDB.Bson;
using MongoDB.Driver;
using Mqd.Dominio.Configuracao;
using Mqd.Dominio.RetornoOficial;
using Mqd.Dominio.Validacao;
using Mqd.Servico.Avaliacao;
using Mqd.Servico.Indicadores;

namespace Mqd.Servico.RetornoOficial;

/// <summary>Os metadados de um arquivo do retorno oficial guardado como veio (research R2 da spec 009).</summary>
public sealed record RetornoGuardado(string Id, TipoDeRetorno Tipo, string Periodo, string Sha256, string NomeDoArquivo, long Tamanho, int Linhas, string RegistradoPor, DateTimeOffset Em);

/// <summary>Um ticket com o arquivo de onde veio e as chaves dos erros internos ligados (RN71).</summary>
public sealed record TicketGuardado(Ticket Ticket, string RetornoId, IReadOnlyList<string> ErrosLigados);

/// <summary>Um item de calibragem da régua (família) ou de investigação (ticket sem erro interno), aberto pela conciliação.</summary>
public sealed record ItemDaConciliacao(string Id, string Tipo, string Mes, string? Familia, string? Ticket, string Motivo, string Situacao, DateTimeOffset Em);

/// <summary>O retorno oficial, os tickets, as conciliações e os itens, sem expiração (RN44).</summary>
public interface IRepositorioDoRetorno
{
    /// <summary>Guarda o arquivo uma vez só; falso quando o mesmo SHA-256 já foi registrado.</summary>
    Task<bool> Guardar(RetornoGuardado retorno, byte[] arquivo, CancellationToken cancelamento);

    /// <summary>Do mais recente ao mais antigo, com um a mais para saber se há próxima página.</summary>
    Task<IReadOnlyList<RetornoGuardado>> Retornos(int limite, int deslocamento, CancellationToken cancelamento);

    Task<(RetornoGuardado Retorno, byte[] Arquivo)?> Arquivo(string id, CancellationToken cancelamento);

    Task SalvarTickets(IReadOnlyCollection<TicketGuardado> tickets, CancellationToken cancelamento);

    Task<IReadOnlyList<TicketGuardado>> Tickets(CancellationToken cancelamento);

    Task SalvarConciliacao(string mes, JsonObject conciliacao, CancellationToken cancelamento);

    Task<JsonObject?> Conciliacao(string mes, CancellationToken cancelamento);

    /// <summary>Abre o item; falso quando a mesma chave já está aberta.</summary>
    Task<bool> AbrirItem(ItemDaConciliacao item, CancellationToken cancelamento);

    Task<IReadOnlyList<ItemDaConciliacao>> Itens(string mes, CancellationToken cancelamento);
}

/// <summary>Em memória: para uma instância só e para os testes.</summary>
public sealed class RetornoEmMemoria : IRepositorioDoRetorno
{
    private readonly Lock _trava = new();
    private readonly List<(RetornoGuardado Retorno, byte[] Arquivo)> _retornos = [];
    private readonly Dictionary<string, TicketGuardado> _tickets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, JsonObject> _conciliacoes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ItemDaConciliacao> _itens = new(StringComparer.Ordinal);

    public Task<bool> Guardar(RetornoGuardado retorno, byte[] arquivo, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(retorno);
        lock (_trava)
        {
            if (_retornos.Any(r => r.Retorno.Sha256 == retorno.Sha256))
            {
                return Task.FromResult(false);
            }

            _retornos.Add((retorno, [.. arquivo]));
            return Task.FromResult(true);
        }
    }

    public Task<IReadOnlyList<RetornoGuardado>> Retornos(int limite, int deslocamento, CancellationToken cancelamento)
    {
        lock (_trava)
        {
            return Task.FromResult<IReadOnlyList<RetornoGuardado>>([.. _retornos.Select(r => r.Retorno).OrderByDescending(r => r.Em).Skip(deslocamento).Take(limite + 1)]);
        }
    }

    public Task<(RetornoGuardado Retorno, byte[] Arquivo)?> Arquivo(string id, CancellationToken cancelamento)
    {
        lock (_trava)
        {
            var achado = _retornos.FirstOrDefault(r => r.Retorno.Id == id);
            return Task.FromResult<(RetornoGuardado, byte[])?>(achado.Retorno is null ? null : (achado.Retorno, [.. achado.Arquivo]));
        }
    }

    public Task SalvarTickets(IReadOnlyCollection<TicketGuardado> tickets, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(tickets);
        lock (_trava)
        {
            foreach (var ticket in tickets)
            {
                _tickets[ticket.Ticket.Codigo] = ticket;
            }
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<TicketGuardado>> Tickets(CancellationToken cancelamento)
    {
        lock (_trava)
        {
            return Task.FromResult<IReadOnlyList<TicketGuardado>>([.. _tickets.Values]);
        }
    }

    public Task SalvarConciliacao(string mes, JsonObject conciliacao, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(conciliacao);
        lock (_trava)
        {
            _conciliacoes[mes] = (JsonObject)conciliacao.DeepClone();
        }

        return Task.CompletedTask;
    }

    public Task<JsonObject?> Conciliacao(string mes, CancellationToken cancelamento)
    {
        lock (_trava)
        {
            return Task.FromResult(_conciliacoes.TryGetValue(mes, out var conciliacao) ? (JsonObject?)conciliacao.DeepClone() : null);
        }
    }

    public Task<bool> AbrirItem(ItemDaConciliacao item, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(item);
        lock (_trava)
        {
            return Task.FromResult(_itens.TryAdd(item.Id, item));
        }
    }

    public Task<IReadOnlyList<ItemDaConciliacao>> Itens(string mes, CancellationToken cancelamento)
    {
        lock (_trava)
        {
            return Task.FromResult<IReadOnlyList<ItemDaConciliacao>>([.. _itens.Values.Where(i => i.Mes == mes).OrderBy(i => i.Id, StringComparer.Ordinal)]);
        }
    }
}

/// <summary>No MongoDB: <c>retornos_oficiais</c> (único por SHA-256), <c>tickets</c>, <c>conciliacoes</c> e <c>itens</c>.</summary>
public sealed class RetornoNoMongo : IRepositorioDoRetorno
{
    private readonly IMongoCollection<BsonDocument> _retornos;
    private readonly IMongoCollection<BsonDocument> _tickets;
    private readonly IMongoCollection<BsonDocument> _conciliacoes;
    private readonly IMongoCollection<BsonDocument> _itens;
    private readonly Lazy<Task> _indices;

    public RetornoNoMongo(IMongoClient cliente, OpcoesDoMqd opcoes)
    {
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(opcoes);
        var banco = cliente.GetDatabase(opcoes.Mongo.Banco);
        _retornos = banco.GetCollection<BsonDocument>("retornos_oficiais");
        _tickets = banco.GetCollection<BsonDocument>("tickets");
        _conciliacoes = banco.GetCollection<BsonDocument>("conciliacoes");
        _itens = banco.GetCollection<BsonDocument>("itens");
        _indices = new Lazy<Task>(() => _retornos.Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(
            Builders<BsonDocument>.IndexKeys.Ascending("sha256"), new CreateIndexOptions { Unique = true, Name = "um_por_arquivo" })));
    }

    public async Task<bool> Guardar(RetornoGuardado retorno, byte[] arquivo, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(retorno);
        await _indices.Value.ConfigureAwait(false);
        try
        {
            await _retornos.InsertOneAsync(
                new BsonDocument
                {
                    ["_id"] = retorno.Id,
                    ["tipo"] = Textos.De(retorno.Tipo),
                    ["periodo"] = retorno.Periodo,
                    ["sha256"] = retorno.Sha256,
                    ["nomeDoArquivo"] = retorno.NomeDoArquivo,
                    ["tamanho"] = retorno.Tamanho,
                    ["linhas"] = retorno.Linhas,
                    ["registradoPor"] = retorno.RegistradoPor,
                    ["em"] = retorno.Em.UtcDateTime,
                    ["arquivo"] = new BsonBinaryData(arquivo),
                },
                cancellationToken: cancelamento).ConfigureAwait(false);
            return true;
        }
        catch (MongoWriteException erro) when (erro.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    public async Task<IReadOnlyList<RetornoGuardado>> Retornos(int limite, int deslocamento, CancellationToken cancelamento) =>
        [.. (await _retornos.Find(FilterDefinition<BsonDocument>.Empty).Project(Builders<BsonDocument>.Projection.Exclude("arquivo"))
            .Sort(Builders<BsonDocument>.Sort.Descending("em")).Skip(deslocamento).Limit(limite + 1).ToListAsync(cancelamento).ConfigureAwait(false)).Select(Retorno)];

    public async Task<(RetornoGuardado Retorno, byte[] Arquivo)?> Arquivo(string id, CancellationToken cancelamento)
    {
        var documento = await _retornos.Find(Builders<BsonDocument>.Filter.Eq("_id", id)).FirstOrDefaultAsync(cancelamento).ConfigureAwait(false);
        return documento is null ? null : (Retorno(documento), documento["arquivo"].AsByteArray);
    }

    public async Task SalvarTickets(IReadOnlyCollection<TicketGuardado> tickets, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(tickets);
        if (tickets.Count == 0)
        {
            return;
        }

        await _tickets.BulkWriteAsync(
            tickets.Select(t => new ReplaceOneModel<BsonDocument>(Builders<BsonDocument>.Filter.Eq("_id", t.Ticket.Codigo), new BsonDocument
            {
                ["_id"] = t.Ticket.Codigo,
                ["retornoId"] = t.RetornoId,
                ["family"] = t.Ticket.Familia,
                ["endpoint"] = t.Ticket.Endpoint,
                ["campo"] = t.Ticket.Campo,
                ["tipoOficial"] = t.Ticket.TipoOficial,
                ["emitidoEm"] = t.Ticket.EmitidoEm.UtcDateTime,
                ["prazo"] = t.Ticket.Prazo.UtcDateTime,
                ["resolvidoEm"] = t.Ticket.ResolvidoEm is { } resolvido ? resolvido.UtcDateTime : BsonNull.Value,
                ["errosLigados"] = new BsonArray(t.ErrosLigados),
            })
            { IsUpsert = true }),
            cancellationToken: cancelamento).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TicketGuardado>> Tickets(CancellationToken cancelamento) =>
        [.. (await _tickets.Find(FilterDefinition<BsonDocument>.Empty).ToListAsync(cancelamento).ConfigureAwait(false)).Select(d => new TicketGuardado(
            new Ticket(
                d["_id"].AsString, d["family"].AsString, d["endpoint"].AsString, d["campo"].AsString, d["tipoOficial"].AsString,
                Instante(d["emitidoEm"]), Instante(d["prazo"]), d["resolvidoEm"].IsBsonNull ? null : Instante(d["resolvidoEm"])),
            d["retornoId"].AsString,
            [.. d["errosLigados"].AsBsonArray.Select(e => e.AsString)]))];

    public Task SalvarConciliacao(string mes, JsonObject conciliacao, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(conciliacao);
        return _conciliacoes.ReplaceOneAsync(
            Builders<BsonDocument>.Filter.Eq("_id", mes),
            new BsonDocument { ["_id"] = mes, ["json"] = conciliacao.ToJsonString() },
            new ReplaceOptions { IsUpsert = true },
            cancelamento);
    }

    public async Task<JsonObject?> Conciliacao(string mes, CancellationToken cancelamento)
    {
        var documento = await _conciliacoes.Find(Builders<BsonDocument>.Filter.Eq("_id", mes)).FirstOrDefaultAsync(cancelamento).ConfigureAwait(false);
        return documento is null ? null : JsonNode.Parse(documento["json"].AsString)!.AsObject();
    }

    public async Task<bool> AbrirItem(ItemDaConciliacao item, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(item);
        try
        {
            await _itens.InsertOneAsync(
                new BsonDocument
                {
                    ["_id"] = item.Id,
                    ["tipo"] = item.Tipo,
                    ["mes"] = item.Mes,
                    ["family"] = (BsonValue?)item.Familia ?? BsonNull.Value,
                    ["ticket"] = (BsonValue?)item.Ticket ?? BsonNull.Value,
                    ["motivo"] = item.Motivo,
                    ["situacao"] = item.Situacao,
                    ["em"] = item.Em.UtcDateTime,
                },
                cancellationToken: cancelamento).ConfigureAwait(false);
            return true;
        }
        catch (MongoWriteException erro) when (erro.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    public async Task<IReadOnlyList<ItemDaConciliacao>> Itens(string mes, CancellationToken cancelamento) =>
        [.. (await _itens.Find(Builders<BsonDocument>.Filter.Eq("mes", mes)).Sort(Builders<BsonDocument>.Sort.Ascending("_id")).ToListAsync(cancelamento).ConfigureAwait(false)).Select(d => new ItemDaConciliacao(
            d["_id"].AsString, d["tipo"].AsString, d["mes"].AsString, d["family"].IsBsonNull ? null : d["family"].AsString, d["ticket"].IsBsonNull ? null : d["ticket"].AsString,
            d["motivo"].AsString, d["situacao"].AsString, Instante(d["em"])))];

    private static RetornoGuardado Retorno(BsonDocument d) => new(
        d["_id"].AsString, Textos.Ler(d["tipo"].AsString), d["periodo"].AsString, d["sha256"].AsString, d["nomeDoArquivo"].AsString,
        d["tamanho"].ToInt64(), d["linhas"].ToInt32(), d["registradoPor"].AsString, Instante(d["em"]));

    private static DateTimeOffset Instante(BsonValue valor) => new(DateTime.SpecifyKind(valor.ToUniversalTime(), DateTimeKind.Utc));

    /// <summary>Os textos do contrato para o tipo do retorno.</summary>
    public static class Textos
    {
        public static string De(TipoDeRetorno tipo) => tipo == TipoDeRetorno.Tickets ? "tickets" : "iqd";

        public static TipoDeRetorno Ler(string texto) => texto == "tickets" ? TipoDeRetorno.Tickets : TipoDeRetorno.Iqd;
    }
}

/// <summary>O IR da prévia pelos tickets guardados (RN53, RN71).</summary>
public sealed class FonteDoIr(IRepositorioDoRetorno repositorio) : IFonteDoIr
{
    public async Task<IReadOnlyDictionary<string, double>> Ir(int ano, int mes, DateTimeOffset agora, CancellationToken cancelamento) =>
        IndiceDeResolucao.Por((await repositorio.Tickets(cancelamento).ConfigureAwait(false)).Select(t => t.Ticket), ano, mes, agora);
}

/// <summary>O que a carga de um arquivo fez.</summary>
public sealed record ResultadoDaCarga(RetornoGuardado? Retorno, IReadOnlyList<ErroDeCampo> Erros, bool Repetido, JsonObject? Resumo);

/// <summary>
/// A carga do retorno oficial (UC09) e a conciliação (UC10): confere o formato, guarda o arquivo como veio, liga cada
/// ticket aos erros internos e, com o IQD do mês, compara com a prévia e abre os itens (sequência 05).
/// </summary>
public sealed class ServicoDoRetorno(IRepositorioDoRetorno repositorio, ILeituraDeIndicadores leitura, ServicoDeIndicadores indicadores, TimeProvider tempo)
{
    public const long TamanhoMaximo = 5 * 1024 * 1024;

    public async Task<ResultadoDaCarga> Registrar(TipoDeRetorno tipo, string nomeDoArquivo, byte[] arquivo, string usuario, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(arquivo);
        if (arquivo.Length > TamanhoMaximo)
        {
            return new(null, [new ErroDeCampo("arquivo", "Acima de 5 MB.")], false, null);
        }

        string texto;
        try
        {
            texto = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(arquivo);
        }
        catch (DecoderFallbackException)
        {
            return new(null, [new ErroDeCampo("arquivo", "Texto que não é UTF-8.")], false, null);
        }

        var agora = tempo.GetUtcNow();
        var (tickets, errosDosTickets) = tipo == TipoDeRetorno.Tickets ? LeitorDoRetorno.Tickets(texto) : (null, []);
        var (iqd, errosDoIqd) = tipo == TipoDeRetorno.Iqd ? LeitorDoRetorno.Iqd(texto) : (null, []);
        if (errosDosTickets.Count > 0 || errosDoIqd.Count > 0)
        {
            return new(null, [.. errosDosTickets, .. errosDoIqd], false, null);
        }

        var periodo = iqd is not null
            ? Mes(iqd.Ano, iqd.Mes)
            : string.Create(CultureInfo.InvariantCulture, $"{tickets!.Min(t => t.EmitidoEm):yyyy-MM-dd}/{tickets!.Max(t => t.EmitidoEm):yyyy-MM-dd}");
        var retorno = new RetornoGuardado(
            Guid.NewGuid().ToString("N"), tipo, periodo, Convert.ToHexStringLower(SHA256.HashData(arquivo)), nomeDoArquivo, arquivo.Length,
            tickets?.Count ?? iqd!.Familias.Count, usuario, agora);
        if (!await repositorio.Guardar(retorno, arquivo, cancelamento).ConfigureAwait(false))
        {
            return new(null, [], true, null);
        }

        if (tickets is not null)
        {
            var ligados = await Ligar(tickets, retorno.Id, cancelamento).ConfigureAwait(false);
            return new(retorno, [], false, new JsonObject { ["tickets"] = ligados.Count, ["ligados"] = ligados.Count(t => t.ErrosLigados.Count > 0), ["semErroInterno"] = ligados.Count(t => t.ErrosLigados.Count == 0) });
        }

        return new(retorno, [], false, await Conciliar(iqd!, cancelamento).ConfigureAwait(false));
    }

    /// <summary>De novo, com o IQD oficial já registrado no mês; nulo sem ele.</summary>
    public async Task<JsonObject?> Conciliar(string mes, CancellationToken cancelamento)
    {
        if (await repositorio.Conciliacao(mes, cancelamento).ConfigureAwait(false) is not { } anterior)
        {
            return null;
        }

        var oficial = anterior["oficial"]!;
        var iqd = new IqdOficial(
            oficial["ano"]!.GetValue<int>(), oficial["mes"]!.GetValue<int>(), oficial["iqd"]!.GetValue<double>(),
            [.. oficial["familias"]!.AsArray().Select(f => new FamiliaOficial(
                f!["family"]!.GetValue<string>(), f["ic"]!.GetValue<double>(), f["ir"]!.GetValue<double>(), f["fc"]!.GetValue<double>(), f["iqf"]!.GetValue<double>(), f["ia"]!.GetValue<double>()))]);
        return await Conciliar(iqd, cancelamento).ConfigureAwait(false);
    }

    public static string Mes(int ano, int mes) => string.Create(CultureInfo.InvariantCulture, $"{ano:D4}-{mes:D2}");

    private async Task<IReadOnlyList<TicketGuardado>> Ligar(IEnumerable<Ticket> tickets, string retornoId, CancellationToken cancelamento)
    {
        var erros = (await leitura.Erros(cancelamento).ConfigureAwait(false)).Where(e => e.Role == Codigos.De(Role.Server)).ToList();
        var ligados = tickets.Select(t => new TicketGuardado(
            t, retornoId, [.. erros.Where(e => e.Endpoint == t.Endpoint && e.Campo == t.Campo && e.Tipo == t.TipoOficial).Select(e => e.Chave).Order(StringComparer.Ordinal)])).ToList();
        await repositorio.SalvarTickets(ligados, cancelamento).ConfigureAwait(false);
        return ligados;
    }

    private async Task<JsonObject> Conciliar(IqdOficial oficial, CancellationToken cancelamento)
    {
        var agora = tempo.GetUtcNow();
        var mes = Mes(oficial.Ano, oficial.Mes);
        var (previa, _) = await indicadores.Previa(oficial.Ano, oficial.Mes, agora, cancelamento).ConfigureAwait(false);
        var resultado = Dominio.RetornoOficial.Conciliacao.Comparar(oficial, previa);
        foreach (var familia in resultado.FamiliasParaCalibrar)
        {
            var diferenca = resultado.Familias.Single(f => f.Familia == familia).DiferencaDeIcEmPontos;
            var motivo = diferenca is { } d
                ? string.Create(CultureInfo.InvariantCulture, $"IC da prévia {d:+0.00;-0.00} ponto(s) contra o oficial, acima de {Dominio.RetornoOficial.Conciliacao.ToleranciaEmPontos:0.0}")
                : "Família no oficial sem tráfego na prévia";
            await repositorio.AbrirItem(new ItemDaConciliacao($"calibragem|{mes}|{familia}", "calibragem", mes, familia, null, motivo, "aberto", agora), cancelamento).ConfigureAwait(false);
        }

        // Os tickets do mês religados agora: um erro interno pode ter aparecido depois da carga.
        var doMes = (await repositorio.Tickets(cancelamento).ConfigureAwait(false)).Where(t => t.Ticket.EmitidoEm.Year == oficial.Ano && t.Ticket.EmitidoEm.Month == oficial.Mes).ToList();
        foreach (var grupo in doMes.GroupBy(t => t.RetornoId, StringComparer.Ordinal))
        {
            await Ligar(grupo.Select(t => t.Ticket), grupo.Key, cancelamento).ConfigureAwait(false);
        }

        foreach (var ticket in (await repositorio.Tickets(cancelamento).ConfigureAwait(false)).Where(t => doMes.Any(d => d.Ticket.Codigo == t.Ticket.Codigo) && t.ErrosLigados.Count == 0))
        {
            await repositorio.AbrirItem(
                new ItemDaConciliacao($"investigacao|{ticket.Ticket.Codigo}", "investigacao", mes, ticket.Ticket.Familia, ticket.Ticket.Codigo, "Ticket sem erro interno equivalente", "aberto", agora),
                cancelamento).ConfigureAwait(false);
        }

        var json = new JsonObject
        {
            ["mes"] = mes,
            ["em"] = FormatoDoAlerta.Instante(agora),
            ["iqdOficial"] = resultado.IqdOficial,
            ["iqdPrevia"] = resultado.IqdPrevia is { } p ? Math.Round(p, 4) : null,
            ["familias"] = new JsonArray([.. resultado.Familias.Select(f => (JsonNode)new JsonObject
            {
                ["family"] = f.Familia,
                ["icOficial"] = f.IcOficial,
                ["icPrevia"] = f.IcPrevia is { } ic ? Math.Round(ic, 4) : null,
                ["diferencaDeIcEmPontos"] = f.DiferencaDeIcEmPontos,
                ["iqfOficial"] = f.IqfOficial,
                ["iqfPrevia"] = f.IqfPrevia is { } iqf ? Math.Round(iqf, 4) : null,
                ["pedeCalibragem"] = f.PedeCalibragem,
            })]),
            ["oficial"] = new JsonObject
            {
                ["ano"] = oficial.Ano,
                ["mes"] = oficial.Mes,
                ["iqd"] = oficial.Iqd,
                ["familias"] = new JsonArray([.. oficial.Familias.Select(f => (JsonNode)new JsonObject { ["family"] = f.Familia, ["ic"] = f.Ic, ["ir"] = f.Ir, ["fc"] = f.Fc, ["iqf"] = f.Iqf, ["ia"] = f.Ia })]),
            },
        };
        await repositorio.SalvarConciliacao(mes, json, cancelamento).ConfigureAwait(false);
        json["itens"] = Itens(await repositorio.Itens(mes, cancelamento).ConfigureAwait(false));
        return json;
    }

    public static JsonArray Itens(IEnumerable<ItemDaConciliacao> itens) =>
        new([.. itens.Select(i => (JsonNode)new JsonObject
        {
            ["id"] = i.Id,
            ["tipo"] = i.Tipo,
            ["mes"] = i.Mes,
            ["family"] = i.Familia,
            ["ticket"] = i.Ticket,
            ["motivo"] = i.Motivo,
            ["situacao"] = i.Situacao,
            ["em"] = FormatoDoAlerta.Instante(i.Em),
        })]);
}
