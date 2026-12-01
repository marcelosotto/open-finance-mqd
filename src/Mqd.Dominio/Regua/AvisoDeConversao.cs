namespace Mqd.Dominio.Regua;

/// <summary>
/// Regra da spec que a conversão não conseguiu levar para a régua (RN04). A igualdade ignora o motivo,
/// que depende do texto da mensagem do motor de expressões regulares.
/// </summary>
public sealed record AvisoDeConversao(string Api, string Endpoint, string Campo, string PalavraChave, string Motivo)
{
    public bool Equals(AvisoDeConversao? other) =>
        other is not null
        && string.Equals(Api, other.Api, StringComparison.Ordinal)
        && string.Equals(Endpoint, other.Endpoint, StringComparison.Ordinal)
        && string.Equals(Campo, other.Campo, StringComparison.Ordinal)
        && string.Equals(PalavraChave, other.PalavraChave, StringComparison.Ordinal);

    public override int GetHashCode() => HashCode.Combine(Api, Endpoint, Campo, PalavraChave);

    public override string ToString() => $"{Endpoint} ({Api}), campo {Campo}, {PalavraChave}";
}
