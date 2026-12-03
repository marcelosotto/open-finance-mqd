using Reqnroll;

namespace Mqd.Testes.Aceitacao.Passos;

/// <summary>Passos do reprocessamento de reprocessamento.feature (spec 008).</summary>
[Binding]
public sealed class ReprocessamentoPassos
{
    private const string Motivo = "Adiado: o reprocessamento é da spec 008.";

    [Given(@"^resultados de 10/11 com a régua ""(.*)""$")]
    [When(@"^Tiago reprocessa 10/11 com a régua ""(.*)""$")]
    [Then("os resultados novos devem gravar {string}")]
    [Then(@"^o IC de 10/11 deve usar ""(.*)""$")]
    public static void AdiadoComValor(string valor) => Assert.Skip($"{Motivo} ({valor})");

    [Then("os antigos devem ficar marcados como substituídos")]
    [Then("o pedido deve ser recusado")]
    public static void Adiado() => Assert.Skip(Motivo);

    [Given("a retenção do log de {int} dias")]
    [When("Tiago pede para reprocessar um dia de {int} dias atrás")]
    public static void AdiadoComNumero(int valor) => Assert.Skip($"{Motivo} ({valor})");
}
