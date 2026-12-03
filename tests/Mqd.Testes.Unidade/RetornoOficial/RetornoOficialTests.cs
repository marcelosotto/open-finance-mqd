using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Mqd.Dominio.Indicadores;
using Mqd.Dominio.RetornoOficial;
using Mqd.Servico.RetornoOficial;

namespace Mqd.Testes.Unidade.RetornoOficial;

public sealed class RetornoOficialTests : IDisposable
{
    private const string CabecalhoDosTickets = "codigo,family,endpoint,campo,tipoOficial,emitidoEm,prazo,resolvidoEm";
    private const string CabecalhoDoIqd = "mes,family,ic,ir,fc,iqf,ia,iqd";
    private static readonly DateTimeOffset Agora = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
    private readonly ApiEmMemoria _api = new(Agora);

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    public void Dispose() => _api.Dispose();

    private static Ticket Ticket(string codigo, string familia, DateTimeOffset emitido, DateTimeOffset prazo, DateTimeOffset? resolvido) =>
        new(codigo, familia, "/e", "c", "pattern", emitido, prazo, resolvido);

    [Fact]
    public void Le_os_tickets_com_virgula_ou_ponto_e_virgula_bom_e_crlf()
    {
        var (tickets, erros) = LeitorDoRetorno.Tickets($"﻿{CabecalhoDosTickets}\r\nTK-1,accounts,/e,data.x,pattern,2026-10-10,2026-10-24,2026-10-20\r\n\r\nTK-2,accounts,/e,data.y,enum,2026-10-11T09:00:00Z,2026-10-25,\r\n");
        Assert.Empty(erros);
        Assert.Equal(["TK-1", "TK-2"], tickets!.Select(t => t.Codigo));
        Assert.True(tickets![0].NoPrazo);
        Assert.Null(tickets![1].ResolvidoEm);
        var (comPontoEVirgula, _) = LeitorDoRetorno.Tickets(CabecalhoDosTickets.Replace(',', ';') + "\nTK-3;accounts;/e;c;pattern;2026-10-10;2026-10-24;");
        Assert.Single(comPontoEVirgula!);
    }

    public static TheoryData<string, string> TicketsErrados => new()
    {
        { "codigo,family\nTK-1,accounts", "cabecalho" },
        { CabecalhoDosTickets, "arquivo" },
        { $"{CabecalhoDosTickets}\nTK-1,accounts,/e,c,pattern,2026-10-10", "linha 2" },
        { $"{CabecalhoDosTickets}\n,accounts,/e,c,pattern,2026-10-10,2026-10-24,", "linha 2: coluna 1" },
        { $"{CabecalhoDosTickets}\nTK-1,accounts,/e,c,pattern,ontem,2026-10-24,", "linha 2: coluna 6" },
        { $"{CabecalhoDosTickets}\nTK-1,accounts,/e,c,pattern,2026-10-10,depois,", "linha 2: coluna 7" },
        { $"{CabecalhoDosTickets}\nTK-1,accounts,/e,c,pattern,2026-10-10,2026-10-24,quando", "linha 2: coluna 8" },
        { $"{CabecalhoDosTickets}\nTK-1,accounts,/e,c,pattern,2026-10-10,2026-10-24,\nTK-1,accounts,/e,c,pattern,2026-10-10,2026-10-24,", "codigo" },
    };

    [Theory]
    [MemberData(nameof(TicketsErrados))]
    public void Ticket_fora_do_formato_aponta_a_linha_e_a_coluna(string texto, string campo)
    {
        var (tickets, erros) = LeitorDoRetorno.Tickets(texto);
        Assert.Null(tickets);
        Assert.Equal(campo, erros[0].Campo);
    }

    [Fact]
    public void Le_o_iqd_do_mes_com_virgula_decimal_no_ponto_e_virgula()
    {
        var (iqd, erros) = LeitorDoRetorno.Iqd($"{CabecalhoDoIqd}\n2026-10,accounts,0.962,1,1,0.9715,0.6,0.97\n2026-10,credit-cards-accounts,0.94,0.5,1,0.83,0.4,0.97\n");
        Assert.Empty(erros);
        Assert.Equal((2026, 10, 0.97, 2), (iqd!.Ano, iqd.Mes, iqd.Iqd, iqd.Familias.Count));
        Assert.Equal(new FamiliaOficial("accounts", 0.962, 1, 1, 0.9715, 0.6), iqd.Familias[0]);
        var (comVirgula, _) = LeitorDoRetorno.Iqd(CabecalhoDoIqd.Replace(',', ';') + "\n2026-10;accounts;0,962;1;1;0,9715;1;0,97");
        Assert.Equal(0.962, comVirgula!.Familias[0].Ic);
    }

    public static TheoryData<string, string> IqdErrados => new()
    {
        { "mes,family\n2026-10,accounts", "cabecalho" },
        { $"{CabecalhoDoIqd}\noutubro,accounts,0.9,1,1,0.9,1,0.9", "linha 2: mes" },
        { $"{CabecalhoDoIqd}\n2026-10,accounts,alto,1,1,0.9,1,0.9", "linha 2: coluna 3" },
        { $"{CabecalhoDoIqd}\n2026-10,,0.9,1,1,0.9,1,0.9", "linha 2: coluna 2" },
        { $"{CabecalhoDoIqd}\n2026-10,accounts,0.9,1,1,0.9,0.5,0.9\n2026-09,cards,0.9,1,1,0.9,0.5,0.9", "mes" },
        { $"{CabecalhoDoIqd}\n2026-10,accounts,0.9,1,1,0.9,0.5,0.9\n2026-10,cards,0.9,1,1,0.9,0.5,0.8", "mes" },
    };

    [Theory]
    [MemberData(nameof(IqdErrados))]
    public void Iqd_fora_do_formato_e_recusado(string texto, string campo)
    {
        var (iqd, erros) = LeitorDoRetorno.Iqd(texto);
        Assert.Null(iqd);
        Assert.Equal(campo, erros[0].Campo);
    }

    [Fact]
    public void O_ir_conta_so_os_tickets_decididos_do_mes()
    {
        var outubro = new DateTimeOffset(2026, 10, 10, 0, 0, 0, TimeSpan.Zero);
        var tickets = new[]
        {
            Ticket("1", "cartoes", outubro, outubro.AddDays(14), outubro.AddDays(3)),
            Ticket("2", "cartoes", outubro, outubro.AddDays(14), null),
            Ticket("3", "cartoes", outubro, outubro.AddDays(14), outubro.AddDays(20)),
            Ticket("4", "contas", outubro, Agora.AddDays(5), null),
            Ticket("5", "cartoes", outubro.AddMonths(-1), outubro, outubro),
        };
        var ir = IndiceDeResolucao.Por(tickets, 2026, 10, Agora);
        Assert.Equal(1.0 / 3, ir["cartoes"], 6);
        Assert.False(ir.ContainsKey("contas"));
        Assert.True(tickets[3].Decidido(Agora.AddDays(6)));
        Assert.False(tickets[2].NoPrazo);
    }

    [Fact]
    public void A_conciliacao_compara_por_familia_com_a_tolerancia_de_um_ponto()
    {
        var oficial = new IqdOficial(2026, 10, 0.95, [new FamiliaOficial("contas", 0.962, 1, 1, 0.97, 0.5), new FamiliaOficial("cartoes", 0.94, 1, 1, 0.95, 0.3), new FamiliaOficial("seguros", 0.9, 1, 1, 0.9, 0.2)]);
        var previa = PreviaDoIqd.Calcular([new FamiliaDoMes("contas", new Contagem(1000, 1000, 32, 32, 0), null, null), new FamiliaDoMes("cartoes", new Contagem(1000, 1000, 35, 35, 0), null, null)]);
        var resultado = Conciliacao.Comparar(oficial, previa);
        Assert.Equal([2.5, 0.6, null], resultado.Familias.Select(f => f.DiferencaDeIcEmPontos));
        Assert.Equal(["cartoes", "seguros"], resultado.FamiliasParaCalibrar);
        Assert.Equal((0.95, previa.Iqd), (resultado.IqdOficial, resultado.IqdPrevia));
        Assert.Null(resultado.Familias[2].IqfPrevia);
    }

    [Fact]
    public async Task O_ir_dos_tickets_entra_na_previa_sem_o_aviso()
    {
        _api.Avaliacao.Volume("SERVER", EventosDeTeste.Receptora, "credit-cards-accounts", "/bills", 100, 0, Agora.AddDays(-2));
        var tickets = $"{CabecalhoDosTickets}\nTK-1,credit-cards-accounts,/bills,c,pattern,2026-11-02,2026-11-09,2026-11-05\nTK-2,credit-cards-accounts,/bills,c,pattern,2026-11-02,2026-11-09,\n";
        Assert.Equal(HttpStatusCode.Created, (await _api.EnviarArquivo("tickets", Encoding.UTF8.GetBytes(tickets))).Status);
        var (_, previa, _) = await _api.Pedir(HttpMethod.Get, "/api/v1/indicadores/previa-iqd?mes=2026-11");
        var familia = previa!["familias"]![0]!;
        Assert.Equal((0.5, false), (familia["ir"]!.GetValue<double>(), familia["irNaoInformado"]!.GetValue<bool>()));
        Assert.DoesNotContain(PreviaDoIqd.AvisoIr, previa["avisos"]!.AsArray().Select(a => a!.GetValue<string>()));
    }

    [Fact]
    public async Task Cargas_recusadas_e_lista_paginada()
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _api.EnviarArquivo("outro", [1])).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _api.EnviarArquivo("tickets", [0xC3, 0x28])).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _api.EnviarArquivo("iqd", new byte[ServicoDoRetorno.TamanhoMaximo + 1])).Status);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await _api.Pedir(HttpMethod.Post, "/api/v1/retornos-oficiais", new JsonObject(), new Dictionary<string, string> { ["X-Motivo"] = "m" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.Pedir(HttpMethod.Post, "/api/v1/retornos-oficiais", new JsonObject())).Status);
        Assert.Equal((false, 1), await ServicoDireto());

        var iqd = $"{CabecalhoDoIqd}\n2026-10,accounts,0.962,1,1,0.97,1,0.97\n";
        Assert.Equal(HttpStatusCode.Created, (await _api.EnviarArquivo("iqd", Encoding.UTF8.GetBytes(iqd))).Status);
        _api.Tempo.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.Created, (await _api.EnviarArquivo("tickets", Encoding.UTF8.GetBytes($"{CabecalhoDosTickets}\nTK-1,accounts,/e,c,pattern,2026-10-10,2026-10-24,\n"))).Status);
        var (_, primeira, _) = await _api.Pedir(HttpMethod.Get, "/api/v1/retornos-oficiais?limite=1");
        Assert.Equal("tickets", Assert.Single(primeira!["itens"]!.AsArray())!["tipo"]!.GetValue<string>());
        Assert.NotNull(primeira["proximoCursor"]);
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.Pedir(HttpMethod.Get, "/api/v1/retornos-oficiais?limite=0")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Pedir(HttpMethod.Get, "/api/v1/retornos-oficiais/nenhum/arquivo")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.Pedir(HttpMethod.Get, "/api/v1/conciliacoes/outubro")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Pedir(HttpMethod.Get, "/api/v1/conciliacoes/2026-09")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Pedir(HttpMethod.Post, "/api/v1/conciliacoes/2026-09", null, new Dictionary<string, string> { ["X-Motivo"] = "m" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.Pedir(HttpMethod.Post, "/api/v1/conciliacoes/2026-10")).Status);
        var (_, historico, _) = await _api.Pedir(HttpMethod.Get, "/api/v1/configuracao/historico");
        Assert.Equal(2, historico!["itens"]!.AsArray().Count(i => i!["tipo"]!.GetValue<string>() == "retorno-oficial"));
    }

    [Fact]
    public async Task A_evidencia_traz_os_tickets_ligados()
    {
        var evento = EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido(), role: "SERVER");
        evento["source"] = "trafego";
        evento["environment"] = "producao";
        await _api.Gravar(Agora.AddDays(-2), evento);
        var tickets = $"{CabecalhoDosTickets}\nTK-1,accounts,{EventosDeTeste.Transacoes},data.transactionAmount.amount,pattern,2026-11-14,2026-11-28,\n";
        Assert.Equal(HttpStatusCode.Created, (await _api.EnviarArquivo("tickets", Encoding.UTF8.GetBytes(tickets))).Status);
        var (_, evidencia, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/evidencias?family=accounts&de={Uri.EscapeDataString("2026-11-01T00:00:00Z")}&ate={Uri.EscapeDataString("2026-11-21T00:00:00Z")}");
        var ticket = Assert.Single(evidencia!["tickets"]!.AsArray())!;
        Assert.Equal(("TK-1", false), (ticket["codigo"]!.GetValue<string>(), ticket["noPrazo"]!.GetValue<bool>()));
        Assert.Empty(evidencia["avisos"]!.AsArray());
    }

    private async Task<(bool Repetido, int Erros)> ServicoDireto()
    {
        var servico = new ServicoDoRetorno(new RetornoEmMemoria(), _api.Avaliacao.Leitura, _api.Avaliacao.Indicadores, _api.Tempo);
        var resultado = await servico.Registrar(TipoDeRetorno.Iqd, "x.csv", Encoding.UTF8.GetBytes("vazio"), "u", Cancelamento);
        Assert.Null(await servico.Conciliar("2026-01", Cancelamento));
        return (resultado.Repetido, resultado.Erros.Count);
    }
}
