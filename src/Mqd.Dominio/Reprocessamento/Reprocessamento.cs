using Mqd.Dominio.Configuracao;

namespace Mqd.Dominio.Reprocessamento;

/// <summary>A situação de um pedido de reprocessamento (UC11).</summary>
public enum EstadoDoReprocessamento
{
    Pendente,
    EmAndamento,
    Concluido,
    Falhou,
}

/// <summary>
/// RN76: reprocessar é reler o log de um período, dentro da retenção do corpo no log, com uma régua do catálogo. O
/// período vai de <c>de</c> (incluso) a <c>ate</c> (excluso), já fechado.
/// </summary>
public static class PedidoDeReprocessamento
{
    /// <summary>Os campos recusados; vazio quando o pedido pode seguir.</summary>
    public static IReadOnlyList<ErroDeCampo> Conferir(DateTimeOffset de, DateTimeOffset ate, DateTimeOffset agora, int retencaoDoLogEmDias, bool reguaNoCatalogo)
    {
        var erros = new List<ErroDeCampo>();
        if (ate <= de)
        {
            erros.Add(new ErroDeCampo("ate", "O período vai de 'de' (incluso) a 'ate' (excluso)."));
        }

        if (ate > agora)
        {
            erros.Add(new ErroDeCampo("ate", "O período precisa estar fechado."));
        }

        if (de < agora.AddDays(-retencaoDoLogEmDias))
        {
            erros.Add(new ErroDeCampo("de", $"Fora da retenção do log, de {retencaoDoLogEmDias} dias (RN44, RN76)."));
        }

        if (!reguaNoCatalogo)
        {
            erros.Add(new ErroDeCampo("reguaId", "Régua fora do catálogo."));
        }

        return erros;
    }
}
