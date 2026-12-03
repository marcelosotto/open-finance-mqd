namespace Mqd.Testes.Unidade;

/// <summary>Testes que medem tempo ou usam muita CPU rodam sozinhos, depois dos demais.</summary>
[CollectionDefinition(Nome, DisableParallelization = true)]
public sealed class SemParalelismo
{
    public const string Nome = "Sem paralelismo";
}
