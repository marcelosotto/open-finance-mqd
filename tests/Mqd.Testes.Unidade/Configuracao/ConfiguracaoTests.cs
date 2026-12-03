using System.Text.Json.Nodes;
using Microsoft.Extensions.Time.Testing;
using Mqd.Dominio.Alertas;
using Mqd.Dominio.Configuracao;
using Mqd.Dominio.Validacao;
using Mqd.Regua.Geracao;
using Mqd.Servico;
using Mqd.Servico.Configuracao;
using Mqd.Servico.Estado;
using Mqd.Servico.Ingestao;

namespace Mqd.Testes.Unidade.Configuracao;

public sealed class ConfiguracaoTests
{
    private static readonly Mqd.Dominio.Configuracao.Configuracao Padrao = FormatoDaConfiguracao.DaImplantacao(new OpcoesDoMqd());

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public void A_configuracao_da_implantacao_vale_e_alimenta_os_limiares()
    {
        Assert.Empty(Padrao.Conferir());
        Assert.Equal((0.99, 0.95, 30L), (Padrao.Limiares().Verde, Padrao.Limiares().Amarelo, Padrao.Limiares().ValidadasMinimas));
        Assert.Equal((TimeSpan.FromHours(24), 30L), (Padrao.Ciclo().JanelaSemOcorrencia, Padrao.Ciclo().ValidadasParaResolver));
        Assert.Equal(Nivel.Vermelho, Padrao.Politica().NivelDe(Gatilho.A3));
        Assert.Equal(100m, Padrao.Amostragens().Percentual(Role.Server, "alta"));
        Assert.Contains(ConfiguracaoDaMascara.CompanyCnpj, (IReadOnlySet<string>)Padrao.Mascaras().Atributos);
        Assert.Equal((5, 50), (Padrao.Amostras().PorErro, Padrao.Amostras().InteracoesPorErro));
        Assert.Equal((7, 7, 30, 90), (Padrao.Retencao.CorpoNoLogDias, Padrao.Retencao.AmostrasDias, Padrao.Retencao.LogDeIngestaoDias, Padrao.Retencao.ResultadosDias));
    }

    public static TheoryData<string, string> Recusadas => new()
    {
        { "amarelo", "semaforo:0.99:0.90:0.8:30" },
        { "amarelo", "semaforo:1:1.01:0.8:30" },
        { "verde", "semaforo:0.96:0.97:0.8:30" },
        { "verde", "semaforo:1.1:0.97:0.8:30" },
        { "coberturaMinima", "semaforo:0.99:0.95:1.5:30" },
        { "coberturaMinima", "semaforo:0.99:0.95:-0.1:30" },
        { "validadasMinimas", "semaforo:0.99:0.95:0.8:0" },
        { "limiarDoA3", "gatilhos:0.94:15:24:30" },
        { "limiarDoA3", "gatilhos:1.2:15:24:30" },
        { "atrasoMaximoMinutos", "gatilhos:0.95:0:24:30" },
        { "janelaSemOcorrenciaHoras", "gatilhos:0.95:15:0:30" },
        { "validadasParaResolver", "gatilhos:0.95:15:24:0" },
    };

    [Theory]
    [MemberData(nameof(Recusadas))]
    public void Limiar_abaixo_do_oficial_ou_fora_da_faixa_e_recusado(string campo, string valores)
    {
        var partes = valores.Split(':');
        var n = partes[1..].Select(p => double.Parse(p, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var configuracao = partes[0] == "semaforo"
            ? Padrao with { Semaforo = new(n[0], n[1], n[2], (long)n[3]) }
            : Padrao with { Gatilhos = new(n[0], (int)n[1], (int)n[2], (long)n[3]) };
        Assert.Contains(configuracao.Conferir(), e => e.Campo == campo);
    }

    [Fact]
    public void A3_abaixo_de_vermelho_amostragem_mascara_e_limites_sao_recusados()
    {
        Assert.Contains((Padrao with { Niveis = new Dictionary<Gatilho, Nivel> { [Gatilho.A3] = Nivel.Amarelo } }).Conferir(), e => e.Campo == "niveis.A3");
        Assert.Empty((Padrao with { Niveis = new Dictionary<Gatilho, Nivel> { [Gatilho.A1] = Nivel.Vermelho } }).Conferir());
        var regras = new[] { new RegraDeAmostragem(Role.Server, null, 50m), new RegraDeAmostragem(Role.Server, null, 60m), new RegraDeAmostragem(Role.Client, "alta", 101m), new RegraDeAmostragem(Role.Client, null, -1m) };
        var erros = (Padrao with { Amostragem = regras, AmostrasPorErro = 11 }).Conferir();
        Assert.Equal(["regras[1]", "regras[2].percentual", "regras[3].percentual", "amostrasPorErro"], erros.Select(e => e.Campo));
        Assert.Contains((Padrao with { AmostrasPorErro = 0 }).Conferir(), e => e.Campo == "amostrasPorErro");
        Assert.Contains((Padrao with { Mascara = ["cpfNumber"] }).Conferir(), e => e.Mensagem.Contains("companyCnpj", StringComparison.Ordinal));
        Assert.Contains((Padrao with { Mascara = [ConfiguracaoDaMascara.CompanyCnpj, ""] }).Conferir(), e => e.Mensagem == "Atributo vazio.");
        Assert.Contains((Padrao with { Limites = new(0, 50) }).Conferir(), e => e.Campo == "limiteDoCorpoEmBytes");
        Assert.Contains((Padrao with { Limites = new(ConfiguracaoDosLimites.QuatroMegabytes + 1, 50) }).Conferir(), e => e.Campo == "limiteDoCorpoEmBytes");
        Assert.Contains((Padrao with { Limites = new(1024, 0) }).Conferir(), e => e.Campo == "interacoesPorErro");
        Assert.Contains((Padrao with { Limites = new(1024, 51) }).Conferir(), e => e.Campo == "interacoesPorErro");
    }

    [Fact]
    public void So_a_retencao_nao_se_edita()
    {
        Assert.Equal(7, Secoes.Todas.Count);
        Assert.All(Secoes.Todas.Where(s => s != Secoes.Retencao), s => Assert.True(Secoes.Editavel(s)));
        Assert.False(Secoes.Editavel(Secoes.Retencao));
        Assert.False(Secoes.Editavel("outra"));
    }

    [Theory]
    [InlineData(Secoes.Semaforo)]
    [InlineData(Secoes.Gatilhos)]
    [InlineData(Secoes.Destinos)]
    [InlineData(Secoes.Amostragem)]
    [InlineData(Secoes.Mascara)]
    [InlineData(Secoes.Limites)]
    public void Cada_secao_editavel_volta_igual_depois_de_escrita_e_lida(string secao)
    {
        var comRegra = Padrao with { Amostragem = [new RegraDeAmostragem(Role.Client, "alta", 25m), new RegraDeAmostragem(Role.Server, null, 80m)] };
        var json = FormatoDaConfiguracao.Escrever(secao, comRegra);
        var (nova, erros) = FormatoDaConfiguracao.Ler(secao, json, comRegra);
        Assert.Empty(erros);
        Assert.Equal(json.ToJsonString(), FormatoDaConfiguracao.Escrever(secao, nova!).ToJsonString());
    }

    [Fact]
    public void A_retencao_e_escrita_e_secao_desconhecida_e_recusada()
    {
        Assert.Equal(7, FormatoDaConfiguracao.Escrever(Secoes.Retencao, Padrao)["corpoNoLogDias"]!.GetValue<int>());
        Assert.Throws<ArgumentException>(() => FormatoDaConfiguracao.Escrever("outra", Padrao));
        Assert.Throws<ArgumentException>(() => FormatoDaConfiguracao.Ler(Secoes.Retencao, [], Padrao));
    }

    public static TheoryData<string, string, string> FormatosErrados => new()
    {
        { Secoes.Semaforo, """{"verde":"alto","amarelo":0.95,"coberturaMinima":0.8,"validadasMinimas":30}""", "verde" },
        { Secoes.Semaforo, """{"verde":0.99,"amarelo":0.95,"coberturaMinima":0.8,"validadasMinimas":30.5}""", "validadasMinimas" },
        { Secoes.Semaforo, """{"verde":0.99,"amarelo":0.95,"coberturaMinima":0.8}""", "validadasMinimas" },
        { Secoes.Destinos, """{"niveis":[]}""", "niveis" },
        { Secoes.Destinos, """{"niveis":{"A9":"amarelo"}}""", "niveis.A9" },
        { Secoes.Destinos, """{"niveis":{"A1":"roxo"}}""", "niveis.A1" },
        { Secoes.Amostragem, """{"regras":{},"amostrasPorErro":5}""", "regras" },
        { Secoes.Amostragem, """{"regras":[{"role":"OUTRO","percentual":10}],"amostrasPorErro":5}""", "regras[0]" },
        { Secoes.Amostragem, """{"regras":[{"role":"CLIENT"}],"amostrasPorErro":5}""", "regras[0]" },
        { Secoes.Amostragem, """{"regras":[{"role":"CLIENT","frequencyClass":3,"percentual":10}],"amostrasPorErro":5}""", "regras[0]" },
        { Secoes.Amostragem, """{"regras":[5],"amostrasPorErro":5}""", "regras[0]" },
        { Secoes.Mascara, """{"atributos":"companyCnpj"}""", "atributos" },
        { Secoes.Mascara, """{"atributos":["companyCnpj",3]}""", "atributos" },
        { Secoes.Limites, """{"limiteDoCorpoEmBytes":1024,"interacoesPorErro":"muitas"}""", "interacoesPorErro" },
    };

    [Theory]
    [MemberData(nameof(FormatosErrados))]
    public void Formato_errado_aponta_o_campo(string secao, string corpo, string campo)
    {
        var (nova, erros) = FormatoDaConfiguracao.Ler(secao, JsonNode.Parse(corpo)!.AsObject(), Padrao);
        Assert.Null(nova);
        Assert.Contains(erros, e => e.Campo == campo);
    }

    [Fact]
    public void Inteiro_vindo_como_numero_com_ponto_zero_e_aceito_e_atributos_repetidos_somem()
    {
        var (nova, _) = FormatoDaConfiguracao.Ler(Secoes.Semaforo, JsonNode.Parse("""{"verde":0.98,"amarelo":0.95,"coberturaMinima":0.8,"validadasMinimas":40.0}""")!.AsObject(), Padrao);
        Assert.Equal(40, nova!.Semaforo.ValidadasMinimas);
        var (mascara, _) = FormatoDaConfiguracao.Ler(Secoes.Mascara, JsonNode.Parse("""{"atributos":["companyCnpj","email","email"]}""")!.AsObject(), Padrao);
        Assert.Equal(["companyCnpj", "email"], mascara!.Mascara);
        var (abaixo, erros) = FormatoDaConfiguracao.Ler(Secoes.Semaforo, JsonNode.Parse("""{"verde":0.99,"amarelo":0.90,"coberturaMinima":0.8,"validadasMinimas":30}""")!.AsObject(), Padrao);
        Assert.Null(abaixo);
        Assert.Equal("amarelo", Assert.Single(erros).Campo);
    }

    [Fact]
    public async Task Repositorio_em_memoria_grava_so_a_versao_seguinte()
    {
        var repositorio = new ConfiguracaoEmMemoria();
        var agora = DateTimeOffset.UnixEpoch;
        Assert.False(await repositorio.Gravar(new SecaoGuardada(Secoes.Semaforo, "{}", 2, agora), Cancelamento));
        Assert.True(await repositorio.Gravar(new SecaoGuardada(Secoes.Semaforo, "{}", 1, agora), Cancelamento));
        Assert.False(await repositorio.Gravar(new SecaoGuardada(Secoes.Semaforo, "{}", 1, agora), Cancelamento));
        Assert.True(await repositorio.Gravar(new SecaoGuardada(Secoes.Semaforo, "{}", 2, agora), Cancelamento));
        Assert.Equal(2, (await repositorio.Secoes(Cancelamento))[Secoes.Semaforo].Versao);
        Assert.Null(await repositorio.ReguaAtiva(Cancelamento));
        Assert.False(await repositorio.Ativar(new AtivacaoDaRegua("r", 2, agora), Cancelamento));
        Assert.True(await repositorio.Ativar(new AtivacaoDaRegua("r", 1, agora), Cancelamento));
        Assert.Equal("r", (await repositorio.ReguaAtiva(Cancelamento))!.ReguaId);
    }

    [Fact]
    public async Task A_vigente_rele_as_secoes_e_a_regua_e_ignora_o_que_nao_vale()
    {
        var embutida = FormatoDaRegua.Embutida();
        var outra = ReguaComId(embutida, "e5f6a7b8");
        var repositorio = new ConfiguracaoEmMemoria();
        var vigente = new ConfiguracaoVigente(new OpcoesDoMqd(), new CatalogoDeReguas([embutida, outra]), repositorio);
        Assert.Same(embutida, vigente.Regua);
        Assert.Equal((0L, "\"v0\""), (vigente.Versao(Secoes.Semaforo), ConfiguracaoVigente.Etag(0)));

        await repositorio.Gravar(new SecaoGuardada(Secoes.Semaforo, """{"verde":0.98,"amarelo":0.96,"coberturaMinima":0.8,"validadasMinimas":30}""", 1, DateTimeOffset.UnixEpoch), Cancelamento);
        await repositorio.Gravar(new SecaoGuardada(Secoes.Limites, """{"limiteDoCorpoEmBytes":0,"interacoesPorErro":50}""", 1, DateTimeOffset.UnixEpoch), Cancelamento);
        await repositorio.Gravar(new SecaoGuardada(Secoes.Mascara, "[]", 1, DateTimeOffset.UnixEpoch), Cancelamento);
        await repositorio.Ativar(new AtivacaoDaRegua("e5f6a7b8", 1, DateTimeOffset.UnixEpoch), Cancelamento);
        await vigente.Atualizar(Cancelamento);
        Assert.Equal((0.98, 0.96), (vigente.Atual.Semaforo.Verde, vigente.Atual.Semaforo.Amarelo));
        Assert.Equal(Padrao.Limites, vigente.Atual.Limites);
        Assert.Equal(Padrao.Mascara, vigente.Atual.Mascara);
        Assert.Equal((1L, "e5f6a7b8"), (vigente.Versao(Secoes.Semaforo), vigente.Regua.ReguaId));

        await repositorio.Ativar(new AtivacaoDaRegua("sumiu", 2, DateTimeOffset.UnixEpoch), Cancelamento);
        await vigente.Atualizar(Cancelamento);
        Assert.Equal("e5f6a7b8", vigente.Regua.ReguaId);
    }

    [Fact]
    public void O_catalogo_le_as_reguas_da_pasta()
    {
        using var pasta = new PastaTemporaria();
        var embutida = FormatoDaRegua.Embutida();
        File.WriteAllText(Path.Combine(pasta.Caminho, "e5f6a7b8.json"), FormatoDaRegua.Escrever(ReguaComId(embutida, "e5f6a7b8")));
        var catalogo = new CatalogoDeReguas(new OpcoesDoMqd { Reguas = { Pasta = pasta.Caminho } });
        Assert.Equal(2, catalogo.Todas.Count);
        Assert.Equal(embutida.ReguaId, catalogo.Embutida.ReguaId);
        Assert.NotNull(catalogo.Buscar("e5f6a7b8"));
        Assert.Null(catalogo.Buscar("nenhuma"));
        Assert.Single(new CatalogoDeReguas(new OpcoesDoMqd { Reguas = { Pasta = Path.Combine(pasta.Caminho, "nao-existe") } }).Todas);
    }

    [Fact]
    public async Task O_worker_troca_a_regua_e_a_configuracao_no_lote_seguinte()
    {
        var embutida = FormatoDaRegua.Embutida();
        var repositorio = new ConfiguracaoEmMemoria();
        var opcoes = new OpcoesDoMqd();
        var vigente = new ConfiguracaoVigente(opcoes, new CatalogoDeReguas([embutida, ReguaComId(embutida, "e5f6a7b8")]), repositorio);
        var gravador = new GravadorEmMemoria();
        var validacao = new ValidacaoVigente(vigente, gravador, opcoes, new FakeTimeProvider(DateTimeOffset.UnixEpoch));
        Assert.Same(validacao.Atuais(), validacao.Atuais());
        var estado = new EstadoEmMemoria();
        var worker = new GravacaoDoLote(opcoes, validacao, estado, estado, gravador, new MetricasDoWorker());

        await worker.Gravar([InstanciaDoWorker.Mensagem(EventosDeTeste.Resposta(), offset: 1)], Cancelamento);
        await repositorio.Ativar(new AtivacaoDaRegua("e5f6a7b8", 1, DateTimeOffset.UnixEpoch), Cancelamento);
        await repositorio.Gravar(new SecaoGuardada(Secoes.Amostragem, """{"regras":[],"amostrasPorErro":1}""", 1, DateTimeOffset.UnixEpoch), Cancelamento);
        await vigente.Atualizar(Cancelamento);
        await worker.Gravar([InstanciaDoWorker.Mensagem(EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido()), offset: 2), InstanciaDoWorker.Mensagem(EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido()), offset: 3)], Cancelamento);

        Assert.Equal([embutida.ReguaId, "e5f6a7b8", "e5f6a7b8"], gravador.Linhas("validacoes").Select(l => l["regua_id"]!.GetValue<string>()));
        Assert.Single(gravador.Linhas("amostras"));
        Assert.Throws<ArgumentNullException>(() => new GravacaoDoLote(opcoes, (ValidacaoVigente)null!, estado, estado, gravador, new MetricasDoWorker()));
    }

    internal static Mqd.Dominio.Regua.Regua ReguaComId(Mqd.Dominio.Regua.Regua regua, string id) =>
        new(id, regua.Repositorio, regua.CommitDasSpecs, regua.VersaoClienteOficial, regua.Avisos, regua.Schemas);
}
