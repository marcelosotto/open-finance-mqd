using Mqd.Dominio.Ciclo;
using Mqd.Dominio.Indicadores;

namespace Mqd.Testes.Unidade.Indicadores;

public sealed class IndicadoresTests
{
    [Fact]
    public void Ic_cobertura_e_conformidade_ampliada()
    {
        var contagem = new Contagem(1000, 900, 9, 30, 100);
        Assert.Equal(0.99, contagem.Ic!.Value, 6);
        Assert.Equal(0.90, contagem.Cobertura!.Value, 6);
        Assert.Equal(870.0 / 900, contagem.ConformidadeAmpliada!.Value, 6);
        Assert.Null(Contagem.Vazia.Ic);
        Assert.Null(Contagem.Vazia.Cobertura);
        Assert.Equal(new Contagem(1001, 901, 9, 30, 100), contagem.Somar(new Contagem(1, 1, 0, 0, 0)));
        Assert.Throws<ArgumentNullException>(() => contagem.Somar(null!));
    }

    [Fact]
    public void Semaforo_e_amostra_insuficiente()
    {
        var limiares = Limiares.Padrao;
        Assert.Equal(Semaforo.Verde, limiares.Cor(new Contagem(100, 100, 0, 0, 0)));
        Assert.Equal(Semaforo.Amarelo, limiares.Cor(new Contagem(100, 100, 3, 3, 0)));
        Assert.Equal(Semaforo.Vermelho, limiares.Cor(new Contagem(100, 100, 7, 7, 0)));
        Assert.Equal(Semaforo.Cinza, limiares.Cor(Contagem.Vazia));
        Assert.Equal(Semaforo.Cinza, limiares.Cor(new Contagem(12, 12, 0, 0, 0)));
        Assert.Equal(Semaforo.Vermelho, limiares.Cor(new Contagem(12, 12, 6, 6, 0)));
        Assert.True(limiares.AmostraInsuficiente(new Contagem(100, 70, 0, 0, 30)));
        Assert.False(limiares.AmostraInsuficiente(new Contagem(100, 90, 0, 0, 10)));
        Assert.Null(limiares.IcAbaixoDoAmarelo(new Contagem(12, 12, 6, 6, 0)));
        Assert.True(limiares.IcAbaixoDoAmarelo(new Contagem(400, 400, 28, 28, 0)));
        Assert.False(limiares.IcAbaixoDoAmarelo(new Contagem(400, 400, 0, 0, 0)));
        Assert.Throws<ArgumentNullException>(() => limiares.Cor(null!));
        Assert.Throws<ArgumentNullException>(() => limiares.AmostraInsuficiente(null!));
    }

    [Fact]
    public void Limiares_nunca_abaixo_do_oficial()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Limiares(amarelo: 0.94));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Limiares(verde: 0.96, amarelo: 0.97));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Limiares(verde: 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Limiares(coberturaMinima: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Limiares(validadasMinimas: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Limiares(limiarDoA3: 0.9));
        Assert.Equal((0.99, 0.95, 0.80, 30L, 0.95), (Limiares.Padrao.Verde, Limiares.Padrao.Amarelo, Limiares.Padrao.CoberturaMinima, Limiares.Padrao.ValidadasMinimas, Limiares.Padrao.LimiarDoA3));
    }

    [Fact]
    public void Previa_do_iqd_com_as_formulas_oficiais()
    {
        var previa = PreviaDoIqd.Calcular(
        [
            new FamiliaDoMes("accounts", new Contagem(600, 600, 12, 12, 0), 1, 1),
            new FamiliaDoMes("credit-cards-accounts", new Contagem(400, 400, 40, 40, 0), 0.5, 1),
            new FamiliaDoMes("loans", Contagem.Vazia, null, null),
        ]);

        Assert.Equal(0.911, previa.Iqd!.Value, 3);
        Assert.Equal(Classificacao.NaoConforme, previa.Classificacao);
        Assert.Equal(["accounts", "credit-cards-accounts"], previa.Familias.Select(f => f.Familia));
        Assert.Equal(0.985, previa.Familias[0].Iqf, 3);
        Assert.Equal(0.800, previa.Familias[1].Iqf, 3);
        Assert.Equal((0.6, 0.4), (previa.Familias[0].Ia, previa.Familias[1].Ia));
        Assert.Equal(Classificacao.Conforme, previa.Familias[0].Classificacao);
        Assert.Empty(previa.Avisos);
    }

    [Fact]
    public void Ir_e_fc_nao_informados_valem_1_com_aviso_e_mes_vazio()
    {
        var previa = PreviaDoIqd.Calcular([new FamiliaDoMes("accounts", new Contagem(10, 10, 0, 0, 0), null, null)]);
        Assert.Equal(1, previa.Iqd);
        Assert.Equal([PreviaDoIqd.AvisoIr, PreviaDoIqd.AvisoFc], previa.Avisos);
        Assert.True(previa.Familias[0].IrNaoInformado && previa.Familias[0].FcNaoInformado);
        var vazia = PreviaDoIqd.Calcular([]);
        Assert.Equal((null, null), (vazia.Iqd, vazia.Classificacao));
        Assert.Throws<ArgumentNullException>(() => PreviaDoIqd.Calcular(null!));
    }

    [Fact]
    public void Saude_do_cliente_oficial_e_fc()
    {
        var semMetricas = SaudeDoClienteOficial.Indisponivel(10);
        Assert.Equal((null, null, false), (semMetricas.Fc, semMetricas.DiasSemRelatorio, semMetricas.EmRisco));
        var quatroSem = new SaudeDoClienteOficial(true, 10, 6, 1);
        Assert.Equal((0.6, 4, true), (quatroSem.Fc, quatroSem.DiasSemRelatorio, quatroSem.EmRisco));
        Assert.True(new SaudeDoClienteOficial(true, 10, 10, 0.85).EmRisco);
        Assert.False(new SaudeDoClienteOficial(true, 10, 9, 0.99).EmRisco);
        Assert.Equal(1, new SaudeDoClienteOficial(true, 0, 0, null).Fc);
        Assert.Equal(1, SaudeDoClienteOficial.DiasFechadosAte(2026, 12, new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero)));
        Assert.Equal(0, SaudeDoClienteOficial.DiasFechadosAte(2026, 12, new DateTimeOffset(2026, 11, 2, 10, 0, 0, TimeSpan.Zero)));
        Assert.Equal(30, SaudeDoClienteOficial.DiasFechadosAte(2026, 11, new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void Ciclo_do_erro_novo_ativo_resolvido_e_reaberto()
    {
        var inicio = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        var regras = RegrasDoCiclo.Padrao;
        var observacao = new ObservacaoDoErro("k", inicio, inicio.AddHours(1), "p1");

        var novo = CicloDoErro.Avaliar(null, observacao, 0, inicio.AddHours(2), regras);
        Assert.Equal((EstadoDoErro.Novo, "p1", true), (novo.Estado, novo.PrimeiraEvidencia, novo.EmAberto));

        // Ficar sem tráfego não resolve.
        var semTrafego = CicloDoErro.Avaliar(novo, observacao, 0, inicio.AddHours(30), regras);
        Assert.Equal(EstadoDoErro.Ativo, semTrafego.Estado);
        Assert.True(CicloDoErro.PodeResolver(semTrafego, observacao, inicio.AddHours(30), regras));

        var resolvido = CicloDoErro.Avaliar(semTrafego, observacao, 200, inicio.AddHours(26), regras);
        Assert.Equal((EstadoDoErro.Resolvido, inicio.AddHours(26), false), (resolvido.Estado, resolvido.ResolvidoEm, resolvido.EmAberto));
        Assert.False(CicloDoErro.PodeResolver(resolvido, observacao, inicio.AddHours(30), regras));
        Assert.Equal(EstadoDoErro.Resolvido, CicloDoErro.Avaliar(resolvido, observacao, 0, inicio.AddHours(40), regras).Estado);

        var reaberto = CicloDoErro.Avaliar(resolvido, observacao with { PrimeiraVez = inicio.AddHours(-5), PrimeiraEvidencia = "p0", UltimaVez = inicio.AddHours(41) }, 0, inicio.AddHours(42), regras);
        Assert.Equal((EstadoDoErro.Reaberto, (DateTimeOffset?)null, "p0", inicio.AddHours(-5)), (reaberto.Estado, reaberto.ResolvidoEm, reaberto.PrimeiraEvidencia, reaberto.PrimeiraVez));
        Assert.Equal(EstadoDoErro.Reaberto, CicloDoErro.Avaliar(reaberto, observacao, 0, inicio.AddHours(90), regras).Estado);
        Assert.Equal(EstadoDoErro.Ativo, CicloDoErro.Avaliar(null, observacao, 0, inicio.AddHours(25), regras).Estado);
        Assert.False(CicloDoErro.PodeResolver(null, observacao, inicio.AddHours(2), regras));
    }

    [Fact]
    public void Regras_do_ciclo_e_guardas()
    {
        Assert.Equal((TimeSpan.FromHours(24), 30L), (RegrasDoCiclo.Padrao.JanelaSemOcorrencia, RegrasDoCiclo.Padrao.ValidadasParaResolver));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RegrasDoCiclo(TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RegrasDoCiclo(validadasParaResolver: -1));
        var observacao = new ObservacaoDoErro("k", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, "p");
        Assert.Throws<ArgumentNullException>(() => CicloDoErro.Avaliar(null, null!, 0, DateTimeOffset.UnixEpoch, RegrasDoCiclo.Padrao));
        Assert.Throws<ArgumentNullException>(() => CicloDoErro.Avaliar(null, observacao, 0, DateTimeOffset.UnixEpoch, null!));
        Assert.Throws<ArgumentNullException>(() => CicloDoErro.PodeResolver(null, null!, DateTimeOffset.UnixEpoch, RegrasDoCiclo.Padrao));
        Assert.Throws<ArgumentNullException>(() => CicloDoErro.PodeResolver(null, observacao, DateTimeOffset.UnixEpoch, null!));
    }
}
