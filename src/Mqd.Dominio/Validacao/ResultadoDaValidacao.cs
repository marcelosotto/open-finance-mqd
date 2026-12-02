namespace Mqd.Dominio.Validacao;

/// <summary>O veredito de uma resposta (RN26), com a régua que o deu (RN05).</summary>
public sealed record ResultadoDaValidacao
{
    public required Resultado Resultado { get; init; }

    /// <summary>Só em <see cref="Resultado.NotValidated"/>.</summary>
    public MotivoNaoValidado? Motivo { get; init; }

    public IReadOnlyList<ErroDeQualidade> Erros { get; init; } = [];

    public required string ReguaId { get; init; }

    /// <summary>Hash do schema usado, quando a régua tinha schema para o endpoint.</summary>
    public string? SchemaHash { get; init; }

    public string? VersaoSpec { get; init; }

    /// <summary>Se o endpoint está no escopo oficial (RN07); nulo sem schema.</summary>
    public bool? NoEscopoOficial { get; init; }

    /// <summary>Registros de <c>data</c>: o tamanho da lista, 1 para objeto e 0 sem <c>data</c>.</summary>
    public int Registros { get; init; }

    /// <summary>Custo da validação em microssegundos.</summary>
    public long CustoMicros { get; init; }

    /// <summary>O corpo mascarado, só na resposta inválida (RN42). A cota por erro e hora é da spec 005.</summary>
    public string? PayloadMascarado { get; init; }

    /// <summary>Se há erro da origem <c>schema</c>, o que conta no IC (RN50).</summary>
    public bool TemErroDeSchema() => Erros.Any(e => e.Origem == OrigemDaRegra.Schema);
}
