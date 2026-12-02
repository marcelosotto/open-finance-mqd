using System.Globalization;
using System.Text;
using Mqd.Dominio.Ciclo;
using Mqd.Dominio.Indicadores;
using Mqd.Servico.Indicadores;
using Reqnroll;

namespace Mqd.Testes.Aceitacao.Passos;

/// <summary>
/// Passos de conformidade.feature (spec 006): as contagens passam pelo leitor em memória, com a semântica das consultas
/// do ClickHouse, e a prévia e o ciclo do erro pelo domínio.
/// </summary>
[Binding]
public sealed class ConformidadePassos
{
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly DateTimeOffset Agora = new(2026, 12, 10, 14, 5, 0, TimeSpan.Zero);

    private readonly AvaliacaoEmMemoria _avaliacao = new(Agora);
    private readonly Dictionary<string, FamiliaDoMes> _familias = new(StringComparer.Ordinal);
    private PreviaDoIqd? _previa;
    private PreviaDoIqd? _previaAntes;
    private Contagem? _contagem;
    private double? _icDoBetaAntes;
    private SituacaoDoErro? _erro;
    private ObservacaoDoErro? _observacao;

    private static double Numero(string texto) => double.Parse(texto, Pt);

    private static string SemAcento(string texto) =>
        new([.. texto.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)]);

    private void Linhas(int total, string resultado, int errosSchema, string role = "SERVER", string contraparte = EventosDeTeste.Receptora, string familia = "accounts")
    {
        var linhas = Enumerable.Range(0, total).Select(_ => LeituraEmMemoria.Linha(role, contraparte, familia, "/contas", Agora.AddDays(-2), resultado, errosSchema)).ToList();
        _avaliacao.Gravador.Inserir("validacoes", linhas, CancellationToken.None).GetAwaiter().GetResult();
    }

    private Contagem DoMes(string? role = "SERVER", string? contraparte = null, string? familia = null) =>
        _avaliacao.Leitura.Agrupada(new CorteDosIndicadores(role, contraparte, familia), "role", new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), Agora, CancellationToken.None).GetAwaiter().GetResult().Values.Single();

    private PreviaDoIqd Previa() => _avaliacao.Indicadores.Previa(2026, 12, Agora, CancellationToken.None).GetAwaiter().GetResult().Previa;

    [Given("que a Instituição A, como transmissora, entregou {int} respostas validadas de contas no mês")]
    public void DadoRespostasValidadas(int total) => _contagem = new Contagem(total, total, 0, 0, 0);

    [Given("{int} delas têm erro de schema")]
    public void DadoComErroDeSchema(int quantidade) => _contagem = _contagem! with { InvalidasSchema = quantidade, InvalidasTotal = _contagem.InvalidasTotal + quantidade };

    [Given("outras {int} têm só erro de cabeçalho")]
    public void DadoSoComErroDeCabecalho(int quantidade)
    {
        var c = _contagem!;
        Linhas((int)(c.Validadas - c.InvalidasSchema - quantidade), "valid", 0);
        Linhas((int)c.InvalidasSchema, "invalid", 1);
        Linhas(quantidade, "invalid", 0);
        _contagem = DoMes(familia: "accounts");
    }

    [Then(@"^o IC de contas deve ser (.*)$")]
    public void EntaoOIcDeContas(string ic) => Assert.Equal(Numero(ic), _contagem!.Ic!.Value, 3);

    [Given(@"^(\d+) respostas recebidas, (\d+) validadas e (\d+) ""sampled_out""$")]
    public void DadoRecebidasEValidadas(int recebidas, int validadas, int foraDaAmostra)
    {
        Assert.Equal(recebidas, validadas + foraDaAmostra);
        _contagem = new Contagem(recebidas, validadas, 0, 0, foraDaAmostra);
    }

    [Given("{int} inválidas por schema")]
    public void DadoInvalidasPorSchema(int invalidas)
    {
        Linhas((int)_contagem!.Validadas - invalidas, "valid", 0);
        Linhas(invalidas, "invalid", 1);
        Linhas((int)_contagem.NaoValidadas, "not_validated", 0);
        _contagem = DoMes();
    }

    [Then(@"^o IC deve ser (.*)$")]
    public void EntaoOIcDeveSer(string ic) => Assert.Equal(Numero(ic), _contagem!.Ic!.Value, 3);

    [Then(@"^a cobertura deve ser (\d+)%$")]
    public void EntaoACoberturaDeveSer(int cobertura) => Assert.Equal(cobertura / 100.0, _contagem!.Cobertura!.Value, 3);

    [Given("as famílias do mês:")]
    public void DadoAsFamiliasDoMes(DataTable tabela)
    {
        ArgumentNullException.ThrowIfNull(tabela);
        foreach (var linha in tabela.Rows)
        {
            // A IA sai da participação no tráfego validado: 1000 respostas no mês, repartidas pela IA.
            var validadas = (long)Math.Round(Numero(linha["IA"]) * 1000);
            var invalidas = (long)Math.Round((1 - Numero(linha["IC"])) * validadas);
            _familias[linha["familia"]] = new FamiliaDoMes(linha["familia"], new Contagem(validadas, validadas, invalidas, invalidas, 0), Numero(linha["IR"]), Numero(linha["FC"]));
        }

        _previa = PreviaDoIqd.Calcular(_familias.Values);
    }

    [Then(@"^o IQF de (.*) deve ser (.*)$")]
    public void EntaoOIqfDe(string familia, string iqf) =>
        Assert.Equal(Numero(iqf), _previa!.Familias.Single(f => f.Familia == SemAcento(familia)).Iqf, 3);

    [Then(@"^o IQD previsto deve ser (.*)$")]
    public void EntaoOIqdPrevisto(string iqd) => Assert.Equal(Numero(iqd), _previa!.Iqd!.Value, 3);

    [Then("a classificação prevista deve ser {string}")]
    public void EntaoAClassificacaoPrevista(string classificacao) =>
        Assert.Equal(classificacao == "NÃO CONFORME" ? Classificacao.NaoConforme : Classificacao.Conforme, _previa!.Classificacao);

    [Given("que nenhum ticket do mês foi registrado")]
    public void DadoNenhumTicket()
    {
        Linhas(100, "valid", 0);
        _previa = Previa();
    }

    [Then("a prévia deve usar IR igual a {int}")]
    public void EntaoAPreviaUsaIr(int ir) => Assert.All(_previa!.Familias, f => Assert.Equal((ir, true), (f.Ir, f.IrNaoInformado)));

    [Then("mostrar o aviso {string}")]
    public void EntaoMostrarOAviso(string aviso) => Assert.Contains(aviso, _previa!.Avisos);

    [Given("uma hora com {int} respostas validadas e nenhuma inválida")]
    public void DadoUmaHoraCom(int validadas) => _contagem = new Contagem(validadas, validadas, 0, 0, 0);

    [Then("o semáforo deve mostrar {string}")]
    public void EntaoOSemaforoMostra(string marca)
    {
        Assert.Equal("amostra insuficiente", marca);
        Assert.True(Limiares.Padrao.AmostraInsuficiente(_contagem!));
        Assert.NotEqual(Semaforo.Verde, Limiares.Padrao.Cor(_contagem!));
    }

    [Given("que o {string} entregou à Instituição A {int} respostas com erro")]
    public void DadoQueOBancoEntregouComErro(string banco, int quantidade)
    {
        Assert.Equal("Banco Beta", banco);
        Linhas(200, "valid", 0);
        Linhas(100, "valid", 0, "CLIENT", EventosDeTeste.BancoBeta);
        _previaAntes = Previa();
        _icDoBetaAntes = DoMes("CLIENT", EventosDeTeste.BancoBeta).Ic;
        Linhas(quantidade, "invalid", 1, "CLIENT", EventosDeTeste.BancoBeta);
    }

    [Then("a prévia do IQD da Instituição A não deve mudar")]
    public void EntaoAPreviaNaoMuda() => Assert.Equal(_previaAntes!.Iqd, Previa().Iqd);

    [Then("o IC do {string} no papel {string} deve cair")]
    public void EntaoOIcDoBancoCai(string banco, string role)
    {
        Assert.Equal(("Banco Beta", "CLIENT"), (banco, role));
        Assert.True(DoMes(role, EventosDeTeste.BancoBeta).Ic < _icDoBetaAntes);
    }

    [Given("um erro ativo em {string} do {string}")]
    public void DadoUmErroAtivo(string endpoint, string banco)
    {
        var inicio = Agora.AddDays(-3);
        _observacao = new ObservacaoDoErro($"{banco}|{endpoint}", inicio, inicio.AddHours(1), "p1");
        _erro = new SituacaoDoErro(_observacao.Chave, EstadoDoErro.Ativo, inicio, inicio.AddHours(1), "p1", null);
    }

    [Given("nenhuma resposta de {string} do {string} nas últimas {int} horas")]
    public void DadoNenhumaResposta(string endpoint, string banco, int horas)
    {
        Assert.Equal($"{banco}|{endpoint}", _observacao!.Chave);
        Assert.True(Agora - _observacao.UltimaVez > TimeSpan.FromHours(horas));
        _erro = CicloDoErro.Avaliar(_erro, _observacao, validadasDesdeAUltima: 0, Agora, RegrasDoCiclo.Padrao);
    }

    [Then("o erro deve continuar ativo")]
    public void EntaoOErroContinuaAtivo() => Assert.Equal(EstadoDoErro.Ativo, _erro!.Estado);

    [Given("um erro sem ocorrência há {int} horas, com {int} respostas validadas do endpoint")]
    public void DadoUmErroSemOcorrencia(int horas, int validadas)
    {
        _observacao = new ObservacaoDoErro("k", Agora.AddHours(-horas - 2), Agora.AddHours(-horas), "p1");
        _erro = CicloDoErro.Avaliar(new SituacaoDoErro("k", EstadoDoErro.Ativo, _observacao.PrimeiraVez, _observacao.UltimaVez, "p1", null), _observacao, validadas, Agora, RegrasDoCiclo.Padrao);
    }

    [When("o erro aparece de novo")]
    public void QuandoOErroApareceDeNovo() =>
        _erro = CicloDoErro.Avaliar(_erro, _observacao! with { UltimaVez = Agora.AddMinutes(5) }, 0, Agora.AddMinutes(10), RegrasDoCiclo.Padrao);

    [Then("o erro deve estar {string}")]
    public void EntaoOErroDeveEstar(string estado) => Assert.Equal(estado, Mqd.Servico.Estado.TextosDoEstado.De(_erro!.Estado));
}
