using System.Collections.Frozen;
using System.Text.Json.Nodes;
using Mqd.Dominio.Validacao;

namespace Mqd.Dominio.Alertas;

/// <summary>Os gatilhos de RN65.</summary>
public enum Gatilho
{
    A1,
    A2,
    A3,
    A4,
    A5,
}

/// <summary>Os níveis de RN69, do menor ao maior.</summary>
public enum Nivel
{
    Informativo,
    Amarelo,
    Vermelho,
}

/// <summary>Os estados de RN67.</summary>
public enum EstadoDoAlerta
{
    Aberto,
    Reconhecido,
    Encerrado,
}

/// <summary>Os destinos de RN69: o painel é a API do back-office.</summary>
public enum Destino
{
    Painel,
    Chat,
    Incidentes,
    Conformidade,
}

/// <summary>
/// Os níveis padrão de RN69 (A4 informativo; A1, A2 e A5 amarelos; A3 vermelho), configuráveis por gatilho, com o A3
/// nunca abaixo de vermelho, e os destinos de cada nível.
/// </summary>
public sealed class PoliticaDeAlertas
{
    private static readonly FrozenDictionary<Gatilho, Nivel> Padroes = new Dictionary<Gatilho, Nivel>
    {
        [Gatilho.A1] = Nivel.Amarelo,
        [Gatilho.A2] = Nivel.Amarelo,
        [Gatilho.A3] = Nivel.Vermelho,
        [Gatilho.A4] = Nivel.Informativo,
        [Gatilho.A5] = Nivel.Amarelo,
    }.ToFrozenDictionary();

    private readonly FrozenDictionary<Gatilho, Nivel> _niveis;

    public PoliticaDeAlertas(IReadOnlyDictionary<Gatilho, Nivel>? niveis = null)
    {
        var escolhidos = Padroes.ToDictionary(p => p.Key, p => niveis is not null && niveis.TryGetValue(p.Key, out var nivel) ? nivel : p.Value);
        if (escolhidos[Gatilho.A3] != Nivel.Vermelho)
        {
            throw new ArgumentException("O gatilho A3 nunca fica abaixo de vermelho (RN69).", nameof(niveis));
        }

        _niveis = escolhidos.ToFrozenDictionary();
    }

    public static PoliticaDeAlertas Padrao { get; } = new();

    /// <summary>O nível do gatilho; o vermelho de prazo (A5 com mais de 3 dias sem reporte) sobe o nível.</summary>
    public Nivel NivelDe(Gatilho gatilho, bool vermelhoPorPrazo = false) => vermelhoPorPrazo ? Nivel.Vermelho : _niveis[gatilho];

    /// <summary>Informativo só no painel; amarelo também no chat; vermelho também nos incidentes e, com impacto regulatório, em conformidade.</summary>
    public static IReadOnlyList<Destino> Destinos(Nivel nivel, bool impactoRegulatorio) => nivel switch
    {
        Nivel.Informativo => [Destino.Painel],
        Nivel.Amarelo => [Destino.Painel, Destino.Chat],
        _ => impactoRegulatorio ? [Destino.Painel, Destino.Chat, Destino.Incidentes, Destino.Conformidade] : [Destino.Painel, Destino.Chat, Destino.Incidentes],
    };
}

/// <summary>Um disparo de gatilho numa avaliação: a chave de RN66 e a evidência de RN68.</summary>
public sealed record Disparo(Gatilho Gatilho, Role Role, string Contraparte, string Alvo, Nivel Nivel, bool ImpactoRegulatorio, JsonObject Evidencia)
{
    public string Chave => ChaveDoAlerta(Gatilho, Role, Contraparte, Alvo);

    /// <summary>RN66: gatilho × papel × instituição × alvo (endpoint, família, transmissora ou condição).</summary>
    public static string ChaveDoAlerta(Gatilho gatilho, Role role, string contraparte, string alvo) =>
        $"{gatilho}|{Codigos.De(role)}|{contraparte}|{alvo}";
}

/// <summary>Um alerta e a sua versão, que é o <c>ETag</c> da API.</summary>
public sealed record Alerta(
    string Id,
    Gatilho Gatilho,
    Nivel Nivel,
    EstadoDoAlerta Estado,
    Role Role,
    string Contraparte,
    string Alvo,
    DateTimeOffset AbertoEm,
    DateTimeOffset AtualizadoEm,
    JsonObject Evidencia,
    IReadOnlyList<Destino> Destinos,
    int JanelasNormais,
    long Versao)
{
    public string Chave => Disparo.ChaveDoAlerta(Gatilho, Role, Contraparte, Alvo);

    public bool EmAberto => Estado != EstadoDoAlerta.Encerrado;
}

/// <summary>O que uma avaliação fez com um alerta.</summary>
public enum Mudanca
{
    Nenhuma,
    Aberto,
    Atualizado,
    SubiuDeNivel,
    JanelaNormal,
    Encerrado,
}

/// <summary>O resultado do reconhecimento pedido pela API.</summary>
public enum ResultadoDoReconhecimento
{
    Reconhecido,
    VersaoDiferente,
    EstadoInvalido,
}

/// <summary>
/// RN66 e RN67: um disparo abre o alerta ou atualiza o aberto da mesma chave; uma janela normal conta e, na segunda
/// seguida, encerra. Aberto → reconhecido → encerrado.
/// </summary>
public static class CicloDoAlerta
{
    public const int JanelasNormaisParaEncerrar = 2;

    public static (Alerta? Alerta, Mudanca Mudanca) Aplicar(Alerta? aberto, Disparo? disparo, DateTimeOffset agora, Func<string> novoId)
    {
        ArgumentNullException.ThrowIfNull(novoId);
        if (aberto is { EmAberto: false })
        {
            throw new ArgumentException("Só um alerta aberto ou reconhecido é avaliado.", nameof(aberto));
        }

        if (disparo is not null)
        {
            if (aberto is null)
            {
                var destinos = PoliticaDeAlertas.Destinos(disparo.Nivel, disparo.ImpactoRegulatorio);
                return (new Alerta(novoId(), disparo.Gatilho, disparo.Nivel, EstadoDoAlerta.Aberto, disparo.Role, disparo.Contraparte, disparo.Alvo, agora, agora, disparo.Evidencia, destinos, 0, 1), Mudanca.Aberto);
            }

            var subiu = disparo.Nivel > aberto.Nivel;
            var nivel = subiu ? disparo.Nivel : aberto.Nivel;
            var atualizado = aberto with
            {
                Nivel = nivel,
                Destinos = subiu ? PoliticaDeAlertas.Destinos(nivel, disparo.ImpactoRegulatorio) : aberto.Destinos,
                AtualizadoEm = agora,
                Evidencia = disparo.Evidencia,
                JanelasNormais = 0,
                Versao = aberto.Versao + 1,
            };
            return (atualizado, subiu ? Mudanca.SubiuDeNivel : Mudanca.Atualizado);
        }

        if (aberto is null)
        {
            return (null, Mudanca.Nenhuma);
        }

        var normais = aberto.JanelasNormais + 1;
        var encerra = normais >= JanelasNormaisParaEncerrar;
        return (aberto with
        {
            JanelasNormais = normais,
            Estado = encerra ? EstadoDoAlerta.Encerrado : aberto.Estado,
            AtualizadoEm = agora,
            Versao = aberto.Versao + 1,
        }, encerra ? Mudanca.Encerrado : Mudanca.JanelaNormal);
    }

    /// <summary>Aberto → reconhecido, só com a versão lida (o <c>If-Match</c>).</summary>
    public static (Alerta Alerta, ResultadoDoReconhecimento Resultado) Reconhecer(Alerta alerta, long versaoLida, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(alerta);
        if (alerta.Versao != versaoLida)
        {
            return (alerta, ResultadoDoReconhecimento.VersaoDiferente);
        }

        return alerta.Estado != EstadoDoAlerta.Aberto
            ? (alerta, ResultadoDoReconhecimento.EstadoInvalido)
            : (alerta with { Estado = EstadoDoAlerta.Reconhecido, AtualizadoEm = agora, Versao = alerta.Versao + 1 }, ResultadoDoReconhecimento.Reconhecido);
    }
}
