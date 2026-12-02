using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Mqd.Dominio.Validacao;

/// <summary>Percentual validado para um papel e, se houver, uma classe de frequência (RN28).</summary>
/// <param name="Role">Papel.</param>
/// <param name="FrequencyClass">Classe de frequência, ou nulo para valer no papel inteiro.</param>
/// <param name="Percentual">De 0 a 100.</param>
public sealed record RegraDeAmostragem(Role Role, string? FrequencyClass, decimal Percentual);

/// <summary>Percentuais de amostragem, com 100% como padrão (ADR-008).</summary>
public sealed class ConfiguracaoDaAmostragem
{
    public const decimal Tudo = 100m;

    private readonly Dictionary<(Role, string?), decimal> _percentuais = [];

    public static ConfiguracaoDaAmostragem Padrao { get; } = new([]);

    /// <exception cref="ArgumentException">Percentual fora de 0 a 100 ou regra repetida.</exception>
    public ConfiguracaoDaAmostragem(IEnumerable<RegraDeAmostragem> regras)
    {
        ArgumentNullException.ThrowIfNull(regras);
        foreach (var regra in regras)
        {
            if (regra.Percentual is < 0 or > Tudo)
            {
                throw new ArgumentException($"Percentual fora de 0 a 100: {regra.Percentual}.", nameof(regras));
            }

            if (!_percentuais.TryAdd((regra.Role, regra.FrequencyClass), regra.Percentual))
            {
                throw new ArgumentException($"Regra repetida: {Codigos.De(regra.Role)} {regra.FrequencyClass}.", nameof(regras));
            }
        }
    }

    /// <summary>Papel × classe, depois o papel, depois 100%.</summary>
    public decimal Percentual(Role role, string frequencyClass) =>
        _percentuais.TryGetValue((role, frequencyClass), out var porClasse) ? porClasse
        : _percentuais.TryGetValue((role, null), out var porPapel) ? porPapel
        : Tudo;
}

/// <summary>
/// Amostragem determinística (RN28, ADR-008): os 8 primeiros bytes do SHA-256 do
/// <c>x-fapi-interaction-id</c>, módulo 10.000, contra o percentual com duas casas.
/// </summary>
public static class AmostradorPorHash
{
    public static bool DeveValidar(string fapiInteractionId, decimal percentual)
    {
        ArgumentNullException.ThrowIfNull(fapiInteractionId);
        if (percentual >= ConfiguracaoDaAmostragem.Tudo)
        {
            return true;
        }

        if (percentual <= 0)
        {
            return false;
        }

        return Posicao(fapiInteractionId) < percentual * 100;
    }

    /// <summary>A posição do id, de 0 a 9.999.</summary>
    public static int Posicao(string fapiInteractionId)
    {
        ArgumentNullException.ThrowIfNull(fapiInteractionId);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(fapiInteractionId));
        return (int)(BinaryPrimitives.ReadUInt64BigEndian(hash) % 10_000);
    }
}
