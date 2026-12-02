namespace Mqd.Dominio.Validacao;

/// <summary>Papel da instituição na chamada, com os nomes do reporte oficial do PCM (RN14).</summary>
public enum Role
{
    /// <summary>A instituição como receptora.</summary>
    Client,

    /// <summary>A instituição como transmissora.</summary>
    Server,
}

/// <summary>Resultado por resposta (RN26).</summary>
public enum Resultado
{
    Valid,
    Invalid,
    NotValidated,
}

/// <summary>Por que a resposta não foi validada (RN26).</summary>
public enum MotivoNaoValidado
{
    NoSchema,
    NotJson,
    SampledOut,
    BodyTooLarge,
    ValidatorError,
}

/// <summary>De onde vem o erro: a régua oficial ou as regras além do MQD (RN20, RN30, RN31).</summary>
public enum OrigemDaRegra
{
    Schema,
    Header,
    Business,
}

/// <summary>Os códigos em texto, iguais aos da documentação e aos gravados no banco.</summary>
public static class Codigos
{
    public static string De(Role role) => role switch
    {
        Role.Client => "CLIENT",
        Role.Server => "SERVER",
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
    };

    public static string De(Resultado resultado) => resultado switch
    {
        Resultado.Valid => "valid",
        Resultado.Invalid => "invalid",
        Resultado.NotValidated => "not_validated",
        _ => throw new ArgumentOutOfRangeException(nameof(resultado), resultado, null),
    };

    public static string De(MotivoNaoValidado motivo) => motivo switch
    {
        MotivoNaoValidado.NoSchema => "no_schema",
        MotivoNaoValidado.NotJson => "not_json",
        MotivoNaoValidado.SampledOut => "sampled_out",
        MotivoNaoValidado.BodyTooLarge => "body_too_large",
        MotivoNaoValidado.ValidatorError => "validator_error",
        _ => throw new ArgumentOutOfRangeException(nameof(motivo), motivo, null),
    };

    public static string De(OrigemDaRegra origem) => origem switch
    {
        OrigemDaRegra.Schema => "schema",
        OrigemDaRegra.Header => "header",
        OrigemDaRegra.Business => "business",
        _ => throw new ArgumentOutOfRangeException(nameof(origem), origem, null),
    };

    /// <summary>O papel a partir do texto do evento.</summary>
    /// <exception cref="ArgumentException">Texto que não é <c>CLIENT</c> nem <c>SERVER</c>.</exception>
    public static Role RoleDe(string texto) => texto switch
    {
        "CLIENT" => Role.Client,
        "SERVER" => Role.Server,
        _ => throw new ArgumentException($"Papel desconhecido: '{texto}'.", nameof(texto)),
    };
}
