using Reqnroll;

namespace Mqd.Testes.Aceitacao.Passos;

/// <summary>Passos do cenário de paridade de validacao-de-schema.feature (spec 011).</summary>
[Binding]
public sealed class ParidadePassos
{
    private IReadOnlyList<DivergenciaDeParidade> _divergencias = [];

    [Given("o corpus de paridade e o resultado gravado do cliente oficial {string}")]
    public static void DadoOCorpusEOResultado(string versao)
    {
        Assert.Equal(versao, ParidadeComOOficial.Resultado.ClienteOficial);
        Assert.Equal(ParidadeComOOficial.Corpus.Casos.Count, ParidadeComOOficial.Resultado.Casos.Count);
    }

    [When("cada caso do corpus é validado")]
    public void QuandoCadaCasoEValidado() => _divergencias = ParidadeComOOficial.Comparar();

    [Then("nenhum caso deve divergir do cliente oficial no veredito, no campo ou no tipo")]
    public void EntaoNenhumCasoDiverge() =>
        Assert.True(_divergencias.Count == 0, $"{_divergencias.Count} casos divergem:\n" + string.Join('\n', _divergencias.Take(20)));
}
