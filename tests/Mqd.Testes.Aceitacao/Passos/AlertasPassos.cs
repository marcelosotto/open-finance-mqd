using System.Globalization;
using Mqd.Dominio.Alertas;
using Mqd.Dominio.Indicadores;
using Mqd.Servico.Estado;
using Reqnroll;

namespace Mqd.Testes.Aceitacao.Passos;

/// <summary>
/// Passos de alertas.feature (spec 006), com o avaliador de verdade sobre o leitor e o estado em memória. O A2 parte de
/// respostas validadas pelo worker; os demais, de linhas de volume. O reprocessamento é da spec 008.
/// </summary>
[Binding]
public sealed class AlertasPassos
{
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    private const string Bills = "/open-banking/credit-cards-accounts/v2/accounts/{creditCardAccountId}/bills";

    private AvaliacaoEmMemoria _avaliacao = new(new DateTimeOffset(2026, 12, 10, 14, 5, 0, TimeSpan.Zero));
    private bool _avaliado;
    private Alerta? _inicial;
    private int _alertasAntes;

    private DateTimeOffset Agora => _avaliacao.Tempo.GetUtcNow();

    private async Task Avaliar()
    {
        await _avaliacao.Avaliador.AvaliarRitmoCurto(CancellationToken.None);
        await _avaliacao.Avaliador.AvaliarRitmoLongo(CancellationToken.None);
        _avaliado = true;
    }

    private async Task<Alerta> Alerta(string gatilho)
    {
        if (!_avaliado)
        {
            await Avaliar();
        }

        return (await _avaliacao.Alertas()).Single(a => a.Gatilho.ToString() == gatilho);
    }

    /// <summary>Volume do endpoint na última hora com o IC pedido: IC = 1 − comErro ÷ validadas.</summary>
    private void ComIc(string role, string contraparte, string familia, string endpoint, double ic, int validadas, DateTimeOffset quando) =>
        _avaliacao.Volume(role, contraparte, familia, endpoint, validadas, (int)Math.Round((1 - ic) * validadas), quando);

    [Given("que um deploy da Instituição A faz {string} sair sem milissegundos")]
    public async Task DadoUmDeploySemMilissegundos(string campo)
    {
        // As respostas são de agora, como o worker as grava: o avaliador usa o relógio de agora.
        _avaliacao = new AvaliacaoEmMemoria(DateTimeOffset.UtcNow);
        using var metricas = new Mqd.Servico.Ingestao.MetricasDoWorker();
        var worker = InstanciaDoWorker.Criar(new EstadoEmMemoria(), _avaliacao.Gravador, metricas);
        for (var i = 0; i < 8; i++)
        {
            var corpo = ExemplosDaRegua.De(EventosDeTeste.Transacoes);
            corpo["data"]![0]![campo] = "2026-12-02T14:00:00Z";
            await worker.Gravar([InstanciaDoWorker.Mensagem(EventosDeTeste.Resposta(corpo, role: "SERVER"))], CancellationToken.None);
        }

        Assert.Contains(_avaliacao.Gravador.Linhas("erros_validacao"), e => e["campo"]!.GetValue<string>() == $"data.{campo}" && e["tipo_oficial"]!.GetValue<string>() == "pattern");
    }

    [When("a avaliação de {int} minutos encontra o erro pela primeira vez")]
    public async Task QuandoAAvaliacaoCurtaEncontra(int minutos)
    {
        Assert.Equal(_avaliacao.Opcoes.Alertas.RitmoCurto, TimeSpan.FromMinutes(minutos));
        Assert.Empty(await _avaliacao.Alertas());
        await _avaliacao.Avaliador.AvaliarRitmoCurto(CancellationToken.None);
        _avaliado = true;
    }

    [Then("deve abrir um alerta {string} de nível {string}")]
    public async Task EntaoDeveAbrirUmAlerta(string gatilho, string nivel)
    {
        var alerta = await Alerta(gatilho);
        Assert.Equal((nivel, EstadoDoAlerta.Aberto), (TextosDoEstado.De(alerta.Nivel), alerta.Estado));
    }

    [Then("deve abrir um alerta {string} de nível {string}, com cópia para conformidade")]
    public async Task EntaoDeveAbrirComCopia(string gatilho, string nivel)
    {
        await EntaoDeveAbrirUmAlerta(gatilho, nivel);
        Assert.Contains(Destino.Conformidade, (await Alerta(gatilho)).Destinos);
    }

    [Then("o alerta deve ir para o painel e para o chat do time")]
    public async Task EntaoVaiParaPainelEChat()
    {
        Assert.Equal([Destino.Painel, Destino.Chat], (await Alerta("A2")).Destinos);
        Assert.Single(_avaliacao.Notificador.Enviados);
    }

    [Then("o alerta deve ter o campo, o tipo {string}, o esperado e até {int} {string}")]
    public async Task EntaoOAlertaTemAEvidencia(string tipo, int maximo, string cabecalho)
    {
        Assert.Equal("x-fapi-interaction-id", cabecalho);
        var erro = (await Alerta("A2")).Evidencia["erros"]![0]!;
        Assert.Equal("data.transactionDateTime", erro["campo"]!.GetValue<string>());
        Assert.Equal(tipo, erro["tipoOficial"]!.GetValue<string>());
        Assert.NotEmpty(erro["esperado"]!.GetValue<string>());
        Assert.InRange(erro["fapiInteractionIds"]!.AsArray().Count, 1, maximo);
    }

    [Given(@"^o endpoint ""bills"" com IC de (.*) na última hora e (\d+) respostas validadas$")]
    public void DadoOEndpointComIc(string ic, int validadas) =>
        ComIc("SERVER", EventosDeTeste.Receptora, "credit-cards-accounts", Bills, double.Parse(ic, Pt), validadas, Agora.AddMinutes(-20));

    [Given(@"^que a prévia do IQF da família ""(.*)"" está em (.*) no acumulado do mês$")]
    public async Task DadoAPreviaDoIqf(string familia, string iqf)
    {
        // Com IR e FC iguais a 1, IQF = 0,25 + 0,75 × IC.
        var ic = (double.Parse(iqf, Pt) - 0.25) / 0.75;
        ComIc("SERVER", EventosDeTeste.Receptora, familia, Bills, ic, 1000, Agora.AddDays(-2));
        var (previa, _) = await _avaliacao.Indicadores.Previa(Agora.Year, Agora.Month, Agora, CancellationToken.None);
        Assert.Equal(double.Parse(iqf, Pt), previa.Familias.Single(f => f.Familia == familia).Iqf, 2);
    }

    [Then("o alerta deve ir para a ferramenta de incidentes, com cópia para conformidade")]
    public async Task EntaoVaiParaIncidentesEConformidade() =>
        Assert.Equal([Destino.Painel, Destino.Chat, Destino.Incidentes, Destino.Conformidade], (await Alerta("A3")).Destinos);

    [Given(@"^que o Banco Beta tem IC de (.*) na última hora no papel ""CLIENT""$")]
    public void DadoOBancoBetaComIc(string ic) =>
        ComIc("CLIENT", EventosDeTeste.BancoBeta, "accounts", EventosDeTeste.Transacoes, double.Parse(ic, Pt), 100, Agora.AddMinutes(-20));

    [Then("o alerta não deve ir para o chat nem para a ferramenta de incidentes")]
    public async Task EntaoSoNoPainel()
    {
        Assert.Equal([Destino.Painel], (await Alerta("A4")).Destinos);
        Assert.DoesNotContain(_avaliacao.Notificador.Enviados.SelectMany(a => a.Destinos), d => d is Destino.Chat or Destino.Incidentes);
    }

    [Given("um alerta {string} aberto para {string}")]
    public async Task DadoUmAlertaAberto(string gatilho, string alvo)
    {
        Assert.Equal(("A1", "bills"), (gatilho, alvo));
        ComIc("SERVER", EventosDeTeste.Receptora, "credit-cards-accounts", Bills, 0.93, 400, Agora.AddMinutes(-20));
        await _avaliacao.Avaliador.AvaliarRitmoLongo(CancellationToken.None);
        _inicial = await Alerta(gatilho);
    }

    [When("a condição se repete na hora seguinte")]
    public async Task QuandoACondicaoSeRepete()
    {
        _alertasAntes = (await _avaliacao.Alertas()).Count;
        _avaliacao.Tempo.Advance(TimeSpan.FromHours(1));
        ComIc("SERVER", EventosDeTeste.Receptora, "credit-cards-accounts", Bills, 0.93, 400, Agora.AddMinutes(-20));
        await _avaliacao.Avaliador.AvaliarRitmoLongo(CancellationToken.None);
    }

    [Then("o mesmo alerta deve ser atualizado")]
    public async Task EntaoOMesmoAlertaEAtualizado()
    {
        var atual = await Alerta("A1");
        Assert.Equal(_inicial!.Id, atual.Id);
        Assert.True(atual.AtualizadoEm > _inicial.AtualizadoEm && atual.Versao > _inicial.Versao);
    }

    [Then("nenhum alerta novo deve abrir")]
    public async Task EntaoNenhumAlertaNovo()
    {
        Assert.Equal(_alertasAntes, (await _avaliacao.Alertas()).Count);
        Assert.Single(await _avaliacao.Alertas(), a => a.Gatilho == Gatilho.A1);
    }

    [Given("um alerta {string} reconhecido")]
    public async Task DadoUmAlertaReconhecido(string gatilho)
    {
        await DadoUmAlertaAberto(gatilho, "bills");
        var (reconhecido, resultado) = CicloDoAlerta.Reconhecer(_inicial!, _inicial!.Versao, Agora);
        Assert.Equal(ResultadoDoReconhecimento.Reconhecido, resultado);
        Assert.True(await _avaliacao.Repositorio.Salvar(reconhecido, CancellationToken.None));
    }

    [When("o IC fica acima do amarelo por {int} horas seguidas")]
    public async Task QuandoOIcFicaAcimaDoAmarelo(int horas)
    {
        for (var hora = 0; hora < horas; hora++)
        {
            _avaliacao.Tempo.Advance(TimeSpan.FromHours(1));
            ComIc("SERVER", EventosDeTeste.Receptora, "credit-cards-accounts", Bills, 1, 400, Agora.AddMinutes(-20));
            await _avaliacao.Avaliador.AvaliarRitmoLongo(CancellationToken.None);
        }
    }

    [Then("o alerta deve ser encerrado e ficar no histórico")]
    public async Task EntaoOAlertaEEncerrado()
    {
        var alerta = await _avaliacao.Repositorio.Alerta(_inicial!.Id, CancellationToken.None);
        Assert.Equal(EstadoDoAlerta.Encerrado, alerta!.Estado);
        Assert.Contains(await _avaliacao.Repositorio.Historico(alerta.Id, CancellationToken.None), h => h.Acao == "encerrado");
    }

    [Given("que as métricas do cliente oficial mostram {int} dias do mês sem relatório enviado")]
    public void DadoDiasSemRelatorio(int dias)
    {
        var fechados = SaudeDoClienteOficial.DiasFechadosAte(Agora.Year, Agora.Month, Agora);
        _avaliacao.Cliente.Saude = (_, _, _) => new SaudeDoClienteOficial(true, fechados, fechados - dias, 1);
        ComIc("SERVER", EventosDeTeste.Receptora, "accounts", EventosDeTeste.Transacoes, 1, 100, Agora.AddDays(-2));
    }

    [Then("a prévia deve marcar risco de desconformidade")]
    public async Task EntaoAPreviaMarcaRisco() =>
        Assert.True((await _avaliacao.Indicadores.Previa(Agora.Year, Agora.Month, Agora, CancellationToken.None)).Saude.EmRisco);

    [Given("que as métricas do cliente oficial não estão disponíveis")]
    public void DadoSemMetricas() => ComIc("SERVER", EventosDeTeste.Receptora, "accounts", EventosDeTeste.Transacoes, 1, 100, Agora.AddDays(-2));

    [Then("a prévia deve mostrar {string}")]
    public async Task EntaoAPreviaMostra(string aviso) =>
        Assert.Contains(aviso, (await _avaliacao.Indicadores.Previa(Agora.Year, Agora.Month, Agora, CancellationToken.None)).Previa.Avisos);

    [Then("nenhum alerta {string} deve abrir por falta de reporte")]
    public async Task EntaoNenhumA5PorFaltaDeReporte(string gatilho)
    {
        await Avaliar();
        Assert.DoesNotContain(await _avaliacao.Alertas(), a => a.Gatilho.ToString() == gatilho && a.Alvo == Gatilhos.CondicaoClienteOficial);
    }

    private const string MotivoDoReprocessamento = "Adiado: o reprocessamento é da spec 008 (spec 006, Clarifications).";

    [When("um período é reprocessado e mostra erros novos")]
    [Then("nenhum alerta deve abrir")]
    public static void Adiado() => Assert.Skip(MotivoDoReprocessamento);

}
