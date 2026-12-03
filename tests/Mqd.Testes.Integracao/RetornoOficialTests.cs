using System.Text.Json.Nodes;
using MongoDB.Driver;
using Mqd.Dominio.RetornoOficial;
using Mqd.Servico;
using Mqd.Servico.RetornoOficial;

namespace Mqd.Testes.Integracao;

/// <summary>Spec 009 no MongoDB de verdade: o arquivo imutável e único por SHA-256, os tickets, a conciliação e os itens.</summary>
public sealed class RetornoOficialTests(Infraestrutura infra)
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Retorno_tickets_conciliacao_e_itens_no_mongo()
    {
        var opcoes = new OpcoesDoMqd { Mongo = new OpcoesDoMongo { Banco = $"mqd_retorno_{Guid.NewGuid():N}" } };
        var cliente = new MongoClient(infra.Mongo.GetConnectionString());
        var (primeiro, segundo) = (new RetornoNoMongo(cliente, opcoes), new RetornoNoMongo(cliente, opcoes));
        byte[] arquivo = [1, 2, 3, 0xFF];
        var retorno = new RetornoGuardado("r-1", TipoDeRetorno.Iqd, "2026-10", "abc", "iqd.csv", 4, 1, "silvia", Agora);
        Assert.True(await primeiro.Guardar(retorno, arquivo, Cancelamento));
        Assert.False(await segundo.Guardar(retorno with { Id = "r-2" }, arquivo, Cancelamento));
        Assert.True(await segundo.Guardar(retorno with { Id = "r-3", Sha256 = "def", Tipo = TipoDeRetorno.Tickets, Em = Agora.AddMinutes(1) }, [9], Cancelamento));
        Assert.Equal(["r-3", "r-1"], (await primeiro.Retornos(10, 0, Cancelamento)).Select(r => r.Id));
        var (lido, bytes) = (await segundo.Arquivo("r-1", Cancelamento))!.Value;
        Assert.Equal(retorno, lido);
        Assert.Equal(arquivo, bytes);
        Assert.Null(await primeiro.Arquivo("nenhum", Cancelamento));

        var ticket = new Ticket("TK-1", "accounts", "/e", "c", "pattern", Agora.AddDays(-10), Agora.AddDays(-3), null);
        await primeiro.SalvarTickets([new TicketGuardado(ticket, "r-3", [])], Cancelamento);
        await primeiro.SalvarTickets([], Cancelamento);
        await segundo.SalvarTickets([new TicketGuardado(ticket with { ResolvidoEm = Agora.AddDays(-5) }, "r-3", ["k1"])], Cancelamento);
        var guardado = Assert.Single(await primeiro.Tickets(Cancelamento));
        Assert.Equal((Agora.AddDays(-5), "k1", true), (guardado.Ticket.ResolvidoEm!.Value, guardado.ErrosLigados.Single(), guardado.Ticket.NoPrazo));

        await primeiro.SalvarConciliacao("2026-10", new JsonObject { ["iqdOficial"] = 0.97 }, Cancelamento);
        await segundo.SalvarConciliacao("2026-10", new JsonObject { ["iqdOficial"] = 0.96 }, Cancelamento);
        Assert.Equal(0.96, (await primeiro.Conciliacao("2026-10", Cancelamento))!["iqdOficial"]!.GetValue<double>());
        Assert.Null(await primeiro.Conciliacao("2026-09", Cancelamento));

        var item = new ItemDaConciliacao("calibragem|2026-10|accounts", "calibragem", "2026-10", "accounts", null, "acima", "aberto", Agora);
        Assert.True(await primeiro.AbrirItem(item, Cancelamento));
        Assert.False(await segundo.AbrirItem(item, Cancelamento));
        Assert.True(await segundo.AbrirItem(item with { Id = "investigacao|TK-1", Tipo = "investigacao", Familia = null, Ticket = "TK-1" }, Cancelamento));
        Assert.Equal(["calibragem|2026-10|accounts", "investigacao|TK-1"], (await primeiro.Itens("2026-10", Cancelamento)).Select(i => i.Id));
        Assert.Empty(await primeiro.Itens("2026-09", Cancelamento));
    }
}
