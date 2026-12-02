using System.Globalization;
using Mqd.Dominio.Validacao;

namespace Mqd.Dominio.Amostras;

/// <summary>
/// Os limites por erro e hora no ambiente: <c>amostrasPorErro</c> de 1 a 10, padrão 5, como no oficial (RN43), e até 50
/// <c>x-fapi-interaction-id</c> por erro e hora (RN29).
/// </summary>
public sealed record ConfiguracaoDasAmostras
{
    public const int PadraoPorErro = 5;
    public const int MinimoPorErro = 1;
    public const int MaximoPorErro = 10;
    public const int PadraoDeInteracoes = 50;

    public ConfiguracaoDasAmostras(int porErro = PadraoPorErro, int interacoesPorErro = PadraoDeInteracoes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(porErro, MinimoPorErro);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(porErro, MaximoPorErro);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(interacoesPorErro);
        PorErro = porErro;
        InteracoesPorErro = interacoesPorErro;
    }

    public static ConfiguracaoDasAmostras Padrao { get; } = new();

    public int PorErro { get; }

    public int InteracoesPorErro { get; }
}

/// <summary>
/// O erro numa hora, que é a unidade da cota: papel × contraparte × endpoint × campo × tipo de erro × hora (RN43). A hora
/// vem do <c>timestamp</c> da resposta, para o reprocessamento escolher as mesmas (RNF06).
/// </summary>
public sealed record ErroNaHora(Role Role, string Contraparte, string Endpoint, string Campo, string TipoOficial, DateTimeOffset Hora)
{
    public static ErroNaHora De(Role role, string contraparte, string endpoint, ErroDeQualidade erro, DateTimeOffset timestamp)
    {
        ArgumentNullException.ThrowIfNull(erro);
        var utc = timestamp.ToUniversalTime();
        return new ErroNaHora(role, contraparte, endpoint, erro.Campo, erro.TipoOficial, new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, 0, 0, TimeSpan.Zero));
    }

    /// <summary>A chave da cota, sem o prefixo do ambiente.</summary>
    public string Chave(string tipoDeCota) =>
        string.Create(CultureInfo.InvariantCulture, $"{tipoDeCota}:{Codigos.De(Role)}:{Contraparte}:{Endpoint}:{Campo}:{TipoOficial}:{Hora:yyyyMMddHH}");
}
