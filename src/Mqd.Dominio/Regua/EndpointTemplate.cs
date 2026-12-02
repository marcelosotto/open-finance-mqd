namespace Mqd.Dominio.Regua;

/// <summary>
/// Endpoint pelo template da spec oficial, nunca pela URL real (RN23):
/// <c>/open-banking/accounts/v2/accounts/{accountId}/transactions</c>.
/// </summary>
public sealed record EndpointTemplate
{
    private const string Prefixo = "/open-banking/";

    public EndpointTemplate(string valor)
    {
        ArgumentNullException.ThrowIfNull(valor);
        if (!valor.StartsWith(Prefixo, StringComparison.Ordinal) || valor.Contains('?', StringComparison.Ordinal))
        {
            throw new ArgumentException($"Template inválido: '{valor}'. Ele começa com {Prefixo} e não tem query string.", nameof(valor));
        }

        Valor = valor;
    }

    public string Valor { get; }

    public override string ToString() => Valor;
}
