using System.Net;
using System.Text.Json.Nodes;
using Mqd.Dominio.Ciclo;
using Mqd.Dominio.Reprocessamento;
using Mqd.Regua.Geracao;
using Mqd.Servico.Configuracao;
using Mqd.Servico.Reprocessamento;

namespace Mqd.Testes.Unidade.Reprocessamento;

public sealed class ReprocessamentoTests : IDisposable
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 12, 0, 0, TimeSpan.Zero);
    private readonly ApiEmMemoria _api = new(Agora, Configuracao.ConfiguracaoTests.ReguaComId(FormatoDaRegua.Embutida(), "e5f6a7b8"));

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    public void Dispose() => _api.Dispose();

    private static Dictionary<string, string> ComMotivo => new() { ["X-Motivo"] = "régua nova" };

    private static JsonObject Pedido(DateTimeOffset de, DateTimeOffset ate, string regua = "e5f6a7b8") => new() { ["de"] = de.ToString("O"), ["ate"] = ate.ToString("O"), ["reguaId"] = regua };

    [Fact]
    public void O_pedido_fica_na_retencao_com_periodo_fechado_e_regua_do_catalogo()
    {
        Assert.Empty(PedidoDeReprocessamento.Conferir(Agora.AddDays(-2), Agora.AddDays(-1), Agora, 7, reguaNoCatalogo: true));
        Assert.Equal(["ate"], PedidoDeReprocessamento.Conferir(Agora.AddDays(-1), Agora.AddDays(-2), Agora, 7, true).Select(e => e.Campo));
        Assert.Equal(["ate"], PedidoDeReprocessamento.Conferir(Agora.AddHours(-1), Agora.AddHours(1), Agora, 7, true).Select(e => e.Campo));
        Assert.Equal(["de"], PedidoDeReprocessamento.Conferir(Agora.AddDays(-20), Agora.AddDays(-19), Agora, 7, true).Select(e => e.Campo));
        Assert.Equal(["reguaId"], PedidoDeReprocessamento.Conferir(Agora.AddDays(-2), Agora.AddDays(-1), Agora, 7, false).Select(e => e.Campo));
    }

    [Fact]
    public void Erro_visto_so_pelo_reprocessamento_nasce_ativo()
    {
        var observacao = new ObservacaoDoErro("k", Agora.AddHours(-1), Agora, "p1", SoDoReprocessamento: true);
        Assert.Equal(EstadoDoErro.Ativo, CicloDoErro.Avaliar(null, observacao, 0, Agora, RegrasDoCiclo.Padrao).Estado);
        Assert.Equal(EstadoDoErro.Novo, CicloDoErro.Avaliar(null, observacao with { SoDoReprocessamento = false }, 0, Agora, RegrasDoCiclo.Padrao).Estado);
    }

    [Theory]
    [InlineData(EstadoDoReprocessamento.Pendente, "pendente")]
    [InlineData(EstadoDoReprocessamento.EmAndamento, "em_andamento")]
    [InlineData(EstadoDoReprocessamento.Concluido, "concluido")]
    [InlineData(EstadoDoReprocessamento.Falhou, "falhou")]
    public void Os_textos_da_situacao_vao_e_voltam(EstadoDoReprocessamento estado, string texto)
    {
        Assert.Equal(texto, TextosDoReprocessamento.De(estado));
        Assert.Equal(estado, TextosDoReprocessamento.Ler(texto));
    }

    [Fact]
    public async Task O_pedido_aceito_fica_pendente_no_historico_e_e_acompanhado()
    {
        var (status, pedido, _) = await _api.Pedir(HttpMethod.Post, "/api/v1/reprocessamentos", Pedido(Agora.AddDays(-2), Agora.AddDays(-1)), ComMotivo);
        Assert.Equal((HttpStatusCode.Accepted, "pendente"), (status, pedido!["estado"]!.GetValue<string>()));
        var id = pedido["id"]!.GetValue<string>();
        var (_, lido, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/reprocessamentos/{id}");
        Assert.Equal(("tiago", "e5f6a7b8"), (lido!["usuario"]!.GetValue<string>(), lido["reguaId"]!.GetValue<string>()));
        Assert.Null(lido["icAntes"]);
        var (_, historico, _) = await _api.Pedir(HttpMethod.Get, "/api/v1/configuracao/historico");
        var item = Assert.Single(historico!["itens"]!.AsArray())!;
        Assert.Equal(("reprocessamento", "e5f6a7b8"), (item["tipo"]!.GetValue<string>(), item["depois"]!["reguaId"]!.GetValue<string>()));
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Pedir(HttpMethod.Get, "/api/v1/reprocessamentos/nenhum")).Status);
    }

    [Fact]
    public async Task Pedidos_recusados()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.Pedir(HttpMethod.Post, "/api/v1/reprocessamentos", Pedido(Agora.AddDays(-2), Agora.AddDays(-1)))).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _api.Pedir(HttpMethod.Post, "/api/v1/reprocessamentos", new JsonArray(), ComMotivo)).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _api.Pedir(HttpMethod.Post, "/api/v1/reprocessamentos", new JsonObject { ["de"] = "ontem" }, ComMotivo)).Status);
        var (status, problema, _) = await _api.Pedir(HttpMethod.Post, "/api/v1/reprocessamentos", Pedido(Agora.AddDays(-2), Agora.AddDays(-1), "nenhuma"), ComMotivo);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "reguaId"), (status, problema!["errors"]![0]!["campo"]!.GetValue<string>()));
        Assert.Null(await _api.Reprocessamentos.Tomar(Agora, Cancelamento));
    }

    [Fact]
    public async Task Sem_pedido_nada_executa_e_regua_que_sumiu_falha()
    {
        Assert.Null(await _api.Executor.ExecutarUm(Cancelamento));
        await _api.Reprocessamentos.Criar(new PedidoGuardado("p-1", Agora.AddDays(-1), Agora, "sumiu", EstadoDoReprocessamento.Pendente, Agora, "tiago"), Cancelamento);
        var falho = await _api.Executor.ExecutarUm(Cancelamento);
        Assert.Equal(EstadoDoReprocessamento.Falhou, falho!.Estado);
        Assert.Contains("sumiu", falho.Erro, StringComparison.Ordinal);
        Assert.NotNull(falho.ConcluidoEm);
    }

    [Fact]
    public async Task Reprocessa_a_primeira_pagina_e_a_paginacao_e_pula_o_que_esta_fora_do_periodo()
    {
        var primeira = EventosDeTeste.Resposta();
        var paginacao = EventosDeTeste.Paginacao();
        paginacao["firstFapiInteractionId"] = primeira["fapiInteractionId"]!.DeepClone();
        paginacao["pages"]![0]!["totalRecordsDeclared"] = 61;
        var outraPaginacao = EventosDeTeste.Paginacao();
        await _api.Gravar(Agora.AddDays(-1), primeira, paginacao, outraPaginacao);
        await _api.Gravar(Agora.AddDays(-3), EventosDeTeste.Resposta());
        var malformado = new JsonObject { ["eventType"] = "resposta.capturada", ["timestamp"] = 3 };
        await _api.Gravar(Agora.AddDays(-1), malformado);
        Assert.Contains(_api.Gravador.Linhas("erros_validacao"), e => e["campo"]!.GetValue<string>() == "meta.totalRecords");

        await _api.Reprocessamentos.Criar(new PedidoGuardado("p-1", Agora.AddDays(-2), Agora, "e5f6a7b8", EstadoDoReprocessamento.Pendente, Agora, "tiago"), Cancelamento);
        var pedido = await _api.Executor.ExecutarUm(Cancelamento);
        Assert.Equal((EstadoDoReprocessamento.Concluido, 1L), (pedido!.Estado, pedido.Gravadas));
        Assert.Equal(5, pedido.Lidas);
        var paginas = _api.Gravador.Linhas("erros_validacao").Where(e => e["campo"]!.GetValue<string>() == "meta.totalRecords").ToList();
        Assert.Contains(paginas, e => e["reprocessamento_id"]?.GetValue<string>() == "p-1");
        Assert.Equal("e5f6a7b8", LinhasEmMemoria.Finais(_api.Gravador, "validacoes", "role", "trace_id").Single(l => l["trace_id"]!.GetValue<string>() == primeira["fapiInteractionId"]!.GetValue<string>())["regua_id"]!.GetValue<string>());
        Assert.Equal(1, (await _api.Pedir(HttpMethod.Get, "/api/v1/reprocessamentos/p-1")).Corpo!["gravadas"]!.GetValue<int>());
    }

    [Fact]
    public async Task So_um_toma_o_pedido_pendente()
    {
        var pedidos = new ReprocessamentosEmMemoria();
        await pedidos.Criar(new PedidoGuardado("b", Agora.AddDays(-1), Agora, "r", EstadoDoReprocessamento.Pendente, Agora.AddMinutes(1), "u"), Cancelamento);
        await pedidos.Criar(new PedidoGuardado("a", Agora.AddDays(-1), Agora, "r", EstadoDoReprocessamento.Pendente, Agora, "u"), Cancelamento);
        var tomados = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => pedidos.Tomar(Agora, Cancelamento)));
        Assert.Equal(["a", "b"], tomados.OfType<PedidoGuardado>().Select(p => p.Id).Order(StringComparer.Ordinal));
        Assert.All(tomados.OfType<PedidoGuardado>(), p => Assert.Equal((EstadoDoReprocessamento.EmAndamento, Agora), (p.Estado, p.IniciadoEm!.Value)));
    }
}
