using Mqd.Dominio.Regua;

namespace Mqd.Regua.Conversao;

/// <summary>Compara os avisos gerados com a lista fechada de avisos aceitos (RN04).</summary>
public static class ConferenciaDeAvisos
{
    /// <summary>Uma linha por aviso novo ou por aviso aceito que não aparece mais; vazio quando bate.</summary>
    public static IReadOnlyList<string> Conferir(IEnumerable<AvisoDeConversao> gerados, IEnumerable<AvisoDeConversao> aceitos)
    {
        var deAgora = gerados.ToHashSet();
        var esperados = aceitos.ToHashSet();
        return
        [
            .. deAgora.Except(esperados).Select(a => $"aviso novo: {a} ({a.Motivo})").Order(StringComparer.Ordinal),
            .. esperados.Except(deAgora).Select(a => $"aviso aceito que não aparece mais: {a}").Order(StringComparer.Ordinal),
        ];
    }
}
