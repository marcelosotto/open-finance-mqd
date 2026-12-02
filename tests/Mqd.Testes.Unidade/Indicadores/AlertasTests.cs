using System.Text.Json.Nodes;
using Mqd.Dominio.Alertas;
using Mqd.Dominio.Indicadores;
using Mqd.Dominio.Validacao;

namespace Mqd.Testes.Unidade.Indicadores;

public sealed class AlertasTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 2, 14, 5, 0, TimeSpan.Zero);

    private static Disparo DisparoA1(Nivel nivel = Nivel.Amarelo) => new(Gatilho.A1, Role.Server, "", "bills", nivel, false, new JsonObject { ["ic"] = 0.93 });

    [Fact]
    public void Niveis_e_destinos()
    {
        var politica = PoliticaDeAlertas.Padrao;
        Assert.Equal([Nivel.Amarelo, Nivel.Amarelo, Nivel.Vermelho, Nivel.Informativo, Nivel.Amarelo], Enum.GetValues<Gatilho>().Select(g => politica.NivelDe(g)));
        Assert.Equal(Nivel.Vermelho, politica.NivelDe(Gatilho.A5, vermelhoPorPrazo: true));
        Assert.Equal(Nivel.Vermelho, new PoliticaDeAlertas(new Dictionary<Gatilho, Nivel> { [Gatilho.A1] = Nivel.Vermelho }).NivelDe(Gatilho.A1));
        Assert.Throws<ArgumentException>(() => new PoliticaDeAlertas(new Dictionary<Gatilho, Nivel> { [Gatilho.A3] = Nivel.Amarelo }));
        Assert.Equal([Destino.Painel], PoliticaDeAlertas.Destinos(Nivel.Informativo, true));
        Assert.Equal([Destino.Painel, Destino.Chat], PoliticaDeAlertas.Destinos(Nivel.Amarelo, true));
        Assert.Equal([Destino.Painel, Destino.Chat, Destino.Incidentes], PoliticaDeAlertas.Destinos(Nivel.Vermelho, false));
        Assert.Equal([Destino.Painel, Destino.Chat, Destino.Incidentes, Destino.Conformidade], PoliticaDeAlertas.Destinos(Nivel.Vermelho, true));
    }

    [Fact]
    public void Um_aberto_por_chave_atualiza_e_encerra_em_duas_janelas_normais()
    {
        var (aberto, abriu) = CicloDoAlerta.Aplicar(null, DisparoA1(), Agora, () => "al-1");
        Assert.Equal((Mudanca.Aberto, "al-1", EstadoDoAlerta.Aberto, 1L, "A1|SERVER||bills"), (abriu, aberto!.Id, aberto.Estado, aberto.Versao, aberto.Chave));
        Assert.Equal([Destino.Painel, Destino.Chat], aberto.Destinos);

        var (atualizado, mudou) = CicloDoAlerta.Aplicar(aberto with { JanelasNormais = 1 }, DisparoA1(), Agora.AddHours(1), () => "outro");
        Assert.Equal((Mudanca.Atualizado, "al-1", 0, 2L), (mudou, atualizado!.Id, atualizado.JanelasNormais, atualizado.Versao));

        var (subiu, mudanca) = CicloDoAlerta.Aplicar(atualizado, DisparoA1(Nivel.Vermelho), Agora.AddHours(2), () => "outro");
        Assert.Equal((Mudanca.SubiuDeNivel, Nivel.Vermelho, 3), (mudanca, subiu!.Nivel, subiu.Destinos.Count));

        var (reconhecido, resultado) = CicloDoAlerta.Reconhecer(subiu, 3, Agora.AddHours(2));
        Assert.Equal((ResultadoDoReconhecimento.Reconhecido, EstadoDoAlerta.Reconhecido), (resultado, reconhecido.Estado));
        Assert.Equal(ResultadoDoReconhecimento.VersaoDiferente, CicloDoAlerta.Reconhecer(reconhecido, 3, Agora).Resultado);
        Assert.Equal(ResultadoDoReconhecimento.EstadoInvalido, CicloDoAlerta.Reconhecer(reconhecido, 4, Agora).Resultado);

        var (umaNormal, primeira) = CicloDoAlerta.Aplicar(reconhecido, null, Agora.AddHours(3), () => "x");
        Assert.Equal((Mudanca.JanelaNormal, EstadoDoAlerta.Reconhecido, true), (primeira, umaNormal!.Estado, umaNormal.EmAberto));
        var (encerrado, segunda) = CicloDoAlerta.Aplicar(umaNormal, null, Agora.AddHours(4), () => "x");
        Assert.Equal((Mudanca.Encerrado, EstadoDoAlerta.Encerrado, false), (segunda, encerrado!.Estado, encerrado.EmAberto));

        Assert.Equal((null, Mudanca.Nenhuma), CicloDoAlerta.Aplicar(null, null, Agora, () => "x"));
        Assert.Throws<ArgumentException>(() => CicloDoAlerta.Aplicar(encerrado, null, Agora, () => "x"));
        Assert.Throws<ArgumentNullException>(() => CicloDoAlerta.Aplicar(null, null, Agora, null!));
        Assert.Throws<ArgumentNullException>(() => CicloDoAlerta.Reconhecer(null!, 1, Agora));
    }

    [Fact]
    public void A1_e_a4_pelo_ic_com_amostra_suficiente()
    {
        var a1 = Gatilhos.A1(new Dictionary<string, Contagem>
        {
            ["/bills"] = new(400, 400, 28, 28, 0),
            ["/accounts"] = new(400, 400, 0, 0, 0),
            ["/poucas"] = new(12, 12, 6, 6, 0),
        }, Limiares.Padrao, PoliticaDeAlertas.Padrao);
        var disparo = Assert.Single(a1.Disparos);
        Assert.Equal(("A1|SERVER||/bills", Nivel.Amarelo, 0.93, "/bills"), (disparo.Chave, disparo.Nivel, disparo.Evidencia["ic"]!.GetValue<double>(), disparo.Evidencia["endpoint"]!.GetValue<string>()));
        Assert.Equal(["A1|SERVER||/accounts"], a1.Normais);

        var a4 = Gatilhos.A4(new Dictionary<string, Contagem> { ["beta"] = new(100, 100, 10, 10, 0) }, Limiares.Padrao, PoliticaDeAlertas.Padrao);
        Assert.Equal(("A4|CLIENT|beta|", Nivel.Informativo, "beta"), (a4.Disparos[0].Chave, a4.Disparos[0].Nivel, a4.Disparos[0].Evidencia["contraparte"]!.GetValue<string>()));
        Assert.Equal([Destino.Painel], CicloDoAlerta.Aplicar(null, a4.Disparos[0], Agora, () => "a").Alerta!.Destinos);
        Assert.Throws<ArgumentNullException>(() => Gatilhos.A1(null!, Limiares.Padrao, PoliticaDeAlertas.Padrao));
        Assert.Throws<ArgumentNullException>(() => Gatilhos.A1(new Dictionary<string, Contagem>(), null!, PoliticaDeAlertas.Padrao));
        Assert.Throws<ArgumentNullException>(() => Gatilhos.A1(new Dictionary<string, Contagem>(), Limiares.Padrao, null!));
    }

    [Fact]
    public void A2_dispara_no_erro_novo_e_normaliza_sem_erro_em_aberto()
    {
        var evidencia = new JsonObject { ["campo"] = "data.transactionDateTime", ["tipoOficial"] = "pattern" };
        var a2 = Gatilhos.A2(
        [
            new ErroParaAlerta("/transacoes", true, true, evidencia),
            new ErroParaAlerta("/transacoes", false, true, new JsonObject()),
            new ErroParaAlerta("/contas", false, true, new JsonObject()),
            new ErroParaAlerta("/faturas", false, false, new JsonObject()),
        ], PoliticaDeAlertas.Padrao);
        var disparo = Assert.Single(a2.Disparos);
        Assert.Equal(("/transacoes", "pattern", Nivel.Amarelo), (disparo.Alvo, disparo.Evidencia["erros"]![0]!["tipoOficial"]!.GetValue<string>(), disparo.Nivel));
        Assert.Equal(["A2|SERVER||/faturas"], a2.Normais);
        Assert.Throws<ArgumentNullException>(() => Gatilhos.A2(null!, PoliticaDeAlertas.Padrao));
        Assert.Throws<ArgumentNullException>(() => Gatilhos.A2([], null!));
    }

    [Fact]
    public void A3_vermelho_com_copia_para_conformidade()
    {
        var previa = PreviaDoIqd.Calcular(
        [
            new FamiliaDoMes("credit-cards-accounts", new Contagem(100, 100, 27, 27, 0), 1, null),
            new FamiliaDoMes("accounts", new Contagem(100, 100, 0, 0, 0), 1, null),
        ]);
        var a3 = Gatilhos.A3(previa, "2026-12", Limiares.Padrao, PoliticaDeAlertas.Padrao);
        var disparo = Assert.Single(a3.Disparos);
        Assert.Equal(("credit-cards-accounts", Nivel.Vermelho, true), (disparo.Alvo, disparo.Nivel, disparo.ImpactoRegulatorio));
        Assert.Contains(Destino.Conformidade, CicloDoAlerta.Aplicar(null, disparo, Agora, () => "a").Alerta!.Destinos);
        Assert.Equal(["A3|SERVER||accounts"], a3.Normais);
        Assert.Throws<ArgumentNullException>(() => Gatilhos.A3(null!, "m", Limiares.Padrao, PoliticaDeAlertas.Padrao));
        Assert.Throws<ArgumentNullException>(() => Gatilhos.A3(previa, "m", null!, PoliticaDeAlertas.Padrao));
        Assert.Throws<ArgumentNullException>(() => Gatilhos.A3(previa, "m", Limiares.Padrao, null!));
    }

    [Fact]
    public void A5_cliente_oficial_cobertura_e_atraso()
    {
        var maximo = TimeSpan.FromMinutes(15);
        var tudo = Gatilhos.A5(new SaudeDoClienteOficial(true, 10, 6, 1), new Contagem(100, 70, 0, 0, 30), TimeSpan.FromMinutes(20), maximo, Limiares.Padrao, PoliticaDeAlertas.Padrao);
        Assert.Equal(
            [("cliente-oficial", Nivel.Vermelho, true), ("cobertura", Nivel.Amarelo, false), ("atraso", Nivel.Amarelo, false)],
            tudo.Disparos.Select(d => (d.Alvo, d.Nivel, d.ImpactoRegulatorio)));
        Assert.Equal(4, tudo.Disparos[0].Evidencia["diasSemRelatorio"]!.GetValue<int>());

        var umDia = Gatilhos.A5(new SaudeDoClienteOficial(true, 10, 9, 1), new Contagem(100, 100, 0, 0, 0), TimeSpan.FromMinutes(1), maximo, Limiares.Padrao, PoliticaDeAlertas.Padrao);
        Assert.Equal(("cliente-oficial", Nivel.Amarelo), (Assert.Single(umDia.Disparos).Alvo, umDia.Disparos[0].Nivel));
        Assert.Equal(["A5|SERVER||cobertura", "A5|SERVER||atraso"], umDia.Normais.Order(StringComparer.Ordinal).Reverse());

        var semDado = Gatilhos.A5(SaudeDoClienteOficial.Indisponivel(10), new Contagem(10, 1, 0, 0, 9), null, maximo, Limiares.Padrao, PoliticaDeAlertas.Padrao);
        Assert.Empty(semDado.Disparos);
        Assert.Empty(semDado.Normais);
        Assert.Equal(["A5|SERVER||cliente-oficial"], Gatilhos.A5(new SaudeDoClienteOficial(true, 3, 3, 1), Contagem.Vazia, null, maximo, Limiares.Padrao, PoliticaDeAlertas.Padrao).Normais);

        Assert.Throws<ArgumentNullException>(() => Gatilhos.A5(null!, Contagem.Vazia, null, maximo, Limiares.Padrao, PoliticaDeAlertas.Padrao));
        Assert.Throws<ArgumentNullException>(() => Gatilhos.A5(SaudeDoClienteOficial.Indisponivel(1), null!, null, maximo, Limiares.Padrao, PoliticaDeAlertas.Padrao));
        Assert.Throws<ArgumentNullException>(() => Gatilhos.A5(SaudeDoClienteOficial.Indisponivel(1), Contagem.Vazia, null, maximo, null!, PoliticaDeAlertas.Padrao));
        Assert.Throws<ArgumentNullException>(() => Gatilhos.A5(SaudeDoClienteOficial.Indisponivel(1), Contagem.Vazia, null, maximo, Limiares.Padrao, null!));
    }

    [Fact]
    public void Juntar_resultados()
    {
        var junto = ResultadoDosGatilhos.Juntar(
            new ResultadoDosGatilhos([DisparoA1()], new HashSet<string> { "a" }),
            new ResultadoDosGatilhos([], new HashSet<string> { "b" }));
        Assert.Single(junto.Disparos);
        Assert.Equal(2, junto.Normais.Count);
    }
}
