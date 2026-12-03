using Reqnroll;

namespace Mqd.Testes.Aceitacao.Passos;

/// <summary>O que um passo de uma feature deixa para os passos com o mesmo texto em outras features, por cenário.</summary>
public sealed class ContextoDoCenario
{
    public int? Status { get; set; }

    public Func<Task>? ConferirNadaGravado { get; set; }
}

/// <summary>Os passos com o mesmo texto em mais de uma feature (ingestao, conciliacao, api-do-back-office).</summary>
[Binding]
public sealed class PassosComuns(ContextoDoCenario contexto)
{
    [Then("a resposta deve ser {int}")]
    public void EntaoARespostaE(int status) => Assert.Equal(status, contexto.Status);

    [Then("nada deve ser gravado")]
    public Task EntaoNadaGravado() => (contexto.ConferirNadaGravado ?? throw new InvalidOperationException("O cenário não disse o que conferir."))();
}
