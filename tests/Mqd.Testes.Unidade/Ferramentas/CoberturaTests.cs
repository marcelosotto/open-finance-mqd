using Mqd.Ferramentas;
using Mqd.Ferramentas.Comandos;
using Mqd.Testes;

namespace Mqd.Testes.Unidade.Ferramentas;

/// <summary>FR-018, SC-007: 100% no domínio e 80% no total.</summary>
public class CoberturaTests
{
    [Fact]
    public async Task Dominio_completo_e_total_acima_do_minimo_passam()
    {
        using var pasta = new PastaTemporaria();
        pasta.Arquivo("a/coverage.cobertura.xml", Relatorio(
            ("Mqd.Regua.Conversao.Arvore", 1, null),
            ("Mqd.Regua.Conversao.Arvore", 1, "50% (2/2)"),
            ("Mqd.Ferramentas.Program", 1, null),
            ("Mqd.Ferramentas.Program", 1, null),
            ("Mqd.Ferramentas.Program", 1, null),
            ("Mqd.Ferramentas.Program", 0, null)));
        var saida = new StringWriter();

        Assert.Equal(0, await Roteador.Executar(["cobertura", "conferir", "--relatorios", Path.Combine(pasta.Caminho, "**", "coverage.cobertura.xml")], saida));
        Assert.Contains("Domínio: 100.0% linhas, 100.0% ramos. Total: 83.3% linhas.", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dominio_incompleto_falha_nomeando_a_classe()
    {
        using var pasta = new PastaTemporaria();
        pasta.Arquivo("coverage.cobertura.xml", Relatorio(
            ("Mqd.Dominio.Politica", 1, "50% (1/2)"),
            ("Mqd.Dominio.Politica", 1, null)));
        var saida = new StringWriter();

        Assert.Equal(1, await Roteador.Executar(["cobertura", "conferir", "--relatorios", Path.Combine(pasta.Caminho, "*.xml")], saida));
        Assert.Contains("FALHA domínio sem cobertura: Mqd.Dominio.Politica", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Total_abaixo_de_80_falha()
    {
        using var pasta = new PastaTemporaria();
        pasta.Arquivo("coverage.cobertura.xml", Relatorio(
            ("Mqd.Ferramentas.Program", 1, null),
            ("Mqd.Ferramentas.Program", 0, null)));
        var saida = new StringWriter();

        Assert.Equal(1, await Roteador.Executar(["cobertura", "conferir", "--relatorios", Path.Combine(pasta.Caminho, "coverage.cobertura.xml")], saida));
        Assert.Contains("FALHA total 50.0% abaixo de 80%", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sem_relatorio_falha()
    {
        using var pasta = new PastaTemporaria();
        var saida = new StringWriter();

        Assert.Equal(1, await Roteador.Executar(["cobertura", "conferir", "--relatorios", Path.Combine(pasta.Caminho, "nao-existe.xml")], saida));
        Assert.Contains("Nenhum relatório de cobertura encontrado", saida.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Mqd.Dominio.X", true)]
    [InlineData("Mqd.Regua.Conversao.ArvoreDeCaminhos/No", true)]
    [InlineData("Mqd.Ferramentas.Outro", false)]
    public void O_filtro_padrao_pega_os_dois_dominios(string classe, bool dominio)
    {
        Assert.Equal(dominio, ConferirCobertura.Glob("Mqd.Dominio.*;Mqd.Regua.Conversao.*").IsMatch(classe));
    }

    private static string Relatorio(params (string Classe, int Hits, string? Ramos)[] linhas)
    {
        var corpo = string.Join("\n", linhas.Select((l, i) =>
            $"<class name=\"{l.Classe}\" filename=\"{l.Classe}.cs\"><lines><line number=\"{i + 1}\" hits=\"{l.Hits}\"" +
            (l.Ramos is null ? string.Empty : $" branch=\"true\" condition-coverage=\"{l.Ramos}\"") + " /></lines></class>"));
        return $"<?xml version=\"1.0\"?><coverage><sources><source>/src/</source></sources><packages><package><classes>{corpo}</classes></package></packages></coverage>";
    }
}
