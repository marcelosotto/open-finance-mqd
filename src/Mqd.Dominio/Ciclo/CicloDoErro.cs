namespace Mqd.Dominio.Ciclo;

/// <summary>Os estados do erro de qualidade (RN61), com os nomes do contrato.</summary>
public enum EstadoDoErro
{
    Novo,
    Ativo,
    Resolvido,
    Reaberto,
}

/// <summary>
/// O que as respostas mostram do erro: a primeira e a última vez e a primeira evidência (RN62). <c>SoDoReprocessamento</c>:
/// todas as ocorrências vieram de um reprocessamento, que não conta como erro novo (RN77).
/// </summary>
public sealed record ObservacaoDoErro(string Chave, DateTimeOffset PrimeiraVez, DateTimeOffset UltimaVez, string PrimeiraEvidencia, bool SoDoReprocessamento = false);

/// <summary>O estado guardado do erro, com o instante em que foi dado como resolvido.</summary>
public sealed record SituacaoDoErro(string Chave, EstadoDoErro Estado, DateTimeOffset PrimeiraVez, DateTimeOffset UltimaVez, string PrimeiraEvidencia, DateTimeOffset? ResolvidoEm)
{
    public bool EmAberto => Estado != EstadoDoErro.Resolvido;
}

/// <summary>A janela sem ocorrência (24 h, configurável) e as validadas do endpoint para dar o erro como resolvido.</summary>
public sealed record RegrasDoCiclo
{
    public RegrasDoCiclo(TimeSpan? janelaSemOcorrencia = null, long validadasParaResolver = 30)
    {
        var janela = janelaSemOcorrencia ?? TimeSpan.FromHours(24);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(janela, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfNegative(validadasParaResolver);
        JanelaSemOcorrencia = janela;
        ValidadasParaResolver = validadasParaResolver;
    }

    public static RegrasDoCiclo Padrao { get; } = new();

    public TimeSpan JanelaSemOcorrencia { get; }

    public long ValidadasParaResolver { get; }
}

/// <summary>
/// RN61: novo nas primeiras 24 horas; ativo depois; resolvido sem ocorrência há 24 horas e com ao menos 30 respostas
/// validadas do endpoint desde a última, porque ficar sem tráfego não resolve; reaberto quando volta depois de resolvido,
/// até se resolver de novo.
/// </summary>
public static class CicloDoErro
{
    /// <param name="validadasDesdeAUltima">Respostas validadas do endpoint depois da última ocorrência.</param>
    public static SituacaoDoErro Avaliar(SituacaoDoErro? anterior, ObservacaoDoErro observacao, long validadasDesdeAUltima, DateTimeOffset agora, RegrasDoCiclo regras)
    {
        ArgumentNullException.ThrowIfNull(observacao);
        ArgumentNullException.ThrowIfNull(regras);
        var primeira = anterior is null || observacao.PrimeiraVez < anterior.PrimeiraVez ? observacao.PrimeiraVez : anterior.PrimeiraVez;
        var evidencia = anterior is null || observacao.PrimeiraVez < anterior.PrimeiraVez ? observacao.PrimeiraEvidencia : anterior.PrimeiraEvidencia;
        var ultima = anterior is null || observacao.UltimaVez > anterior.UltimaVez ? observacao.UltimaVez : anterior.UltimaVez;
        var inicial = observacao.SoDoReprocessamento ? EstadoDoErro.Ativo : EstadoDoErro.Novo;
        var situacao = new SituacaoDoErro(observacao.Chave, anterior?.Estado ?? inicial, primeira, ultima, evidencia, anterior?.ResolvidoEm);

        if (situacao.Estado == EstadoDoErro.Resolvido)
        {
            return ultima > situacao.ResolvidoEm.GetValueOrDefault() ? situacao with { Estado = EstadoDoErro.Reaberto, ResolvidoEm = null } : situacao;
        }

        if (agora - ultima >= regras.JanelaSemOcorrencia && validadasDesdeAUltima >= regras.ValidadasParaResolver)
        {
            return situacao with { Estado = EstadoDoErro.Resolvido, ResolvidoEm = agora };
        }

        return situacao.Estado == EstadoDoErro.Novo && agora - primeira >= regras.JanelaSemOcorrencia ? situacao with { Estado = EstadoDoErro.Ativo } : situacao;
    }

    /// <summary>O erro que só precisa da contagem de validadas quando pode ser resolvido: sem ocorrência há 24 horas.</summary>
    public static bool PodeResolver(SituacaoDoErro? anterior, ObservacaoDoErro observacao, DateTimeOffset agora, RegrasDoCiclo regras)
    {
        ArgumentNullException.ThrowIfNull(observacao);
        ArgumentNullException.ThrowIfNull(regras);
        return anterior?.Estado != EstadoDoErro.Resolvido && agora - observacao.UltimaVez >= regras.JanelaSemOcorrencia;
    }
}
