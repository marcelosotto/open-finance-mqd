namespace Mqd.Dominio.Indicadores;

/// <summary>
/// As contagens de uma janela: recebidas, validadas, inválidas por schema (para o IC), inválidas por qualquer origem
/// (para a conformidade ampliada) e não validadas (para a cobertura).
/// </summary>
public sealed record Contagem(long Recebidas, long Validadas, long InvalidasSchema, long InvalidasTotal, long NaoValidadas)
{
    public static Contagem Vazia { get; } = new(0, 0, 0, 0, 0);

    /// <summary>RN50: validadas sem erro de schema ÷ validadas.</summary>
    public double? Ic => Razao(Validadas - InvalidasSchema, Validadas);

    /// <summary>RN51: validadas ÷ recebidas.</summary>
    public double? Cobertura => Razao(Validadas, Recebidas);

    /// <summary>RN52: validadas sem erro de nenhuma origem ÷ validadas.</summary>
    public double? ConformidadeAmpliada => Razao(Validadas - InvalidasTotal, Validadas);

    public Contagem Somar(Contagem outra)
    {
        ArgumentNullException.ThrowIfNull(outra);
        return new(Recebidas + outra.Recebidas, Validadas + outra.Validadas, InvalidasSchema + outra.InvalidasSchema, InvalidasTotal + outra.InvalidasTotal, NaoValidadas + outra.NaoValidadas);
    }

    private static double? Razao(long parte, long todo) => todo == 0 ? null : (double)parte / todo;
}

/// <summary>A cor do semáforo (RN55); cinza é sem dado.</summary>
public enum Semaforo
{
    Cinza,
    Verde,
    Amarelo,
    Vermelho,
}

/// <summary>
/// Os limiares configuráveis do semáforo (RN55) e da amostra suficiente (RN56). O amarelo e o limiar do A3 nunca ficam
/// abaixo do oficial de 0,95 (RN81).
/// </summary>
public sealed record Limiares
{
    public const double Oficial = 0.95;

    public Limiares(double verde = 0.99, double amarelo = Oficial, double coberturaMinima = 0.80, long validadasMinimas = 30, double limiarDoA3 = Oficial)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(amarelo, Oficial);
        ArgumentOutOfRangeException.ThrowIfLessThan(verde, amarelo);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(verde, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(coberturaMinima);
        ArgumentOutOfRangeException.ThrowIfNegative(validadasMinimas);
        ArgumentOutOfRangeException.ThrowIfLessThan(limiarDoA3, Oficial);
        Verde = verde;
        Amarelo = amarelo;
        CoberturaMinima = coberturaMinima;
        ValidadasMinimas = validadasMinimas;
        LimiarDoA3 = limiarDoA3;
    }

    public static Limiares Padrao { get; } = new();

    public double Verde { get; }

    public double Amarelo { get; }

    public double CoberturaMinima { get; }

    public long ValidadasMinimas { get; }

    public double LimiarDoA3 { get; }

    /// <summary>RN56: cobertura abaixo do mínimo ou poucas validadas.</summary>
    public bool AmostraInsuficiente(Contagem contagem)
    {
        ArgumentNullException.ThrowIfNull(contagem);
        return contagem.Validadas < ValidadasMinimas || contagem.Cobertura < CoberturaMinima;
    }

    /// <summary>A cor da janela. A amostra insuficiente nunca fica verde: vira cinza (RN56).</summary>
    public Semaforo Cor(Contagem contagem)
    {
        ArgumentNullException.ThrowIfNull(contagem);
        var cor = contagem.Ic switch
        {
            null => Semaforo.Cinza,
            var ic when ic >= Verde => Semaforo.Verde,
            var ic when ic >= Amarelo => Semaforo.Amarelo,
            _ => Semaforo.Vermelho,
        };
        return cor == Semaforo.Verde && AmostraInsuficiente(contagem) ? Semaforo.Cinza : cor;
    }

    /// <summary>A janela vale para o gatilho de IC (A1, A4): amostra suficiente (RN56). Nulo quando não vale.</summary>
    public bool? IcAbaixoDoAmarelo(Contagem contagem) =>
        AmostraInsuficiente(contagem) ? null : contagem.Ic < Amarelo;
}

/// <summary>A classificação oficial (RN54).</summary>
public enum Classificacao
{
    Conforme,
    NaoConforme,
}

/// <summary>Uma família no mês: a contagem do recorte da prévia, o IR e o FC, nulos quando não informados.</summary>
public sealed record FamiliaDoMes(string Familia, Contagem Contagem, double? Ir, double? Fc);

/// <summary>A família na prévia, com os avisos de IR e FC não informados.</summary>
public sealed record FamiliaNaPrevia(string Familia, double Ic, double Ir, bool IrNaoInformado, double Fc, bool FcNaoInformado, double Iqf, double Ia, Classificacao Classificacao);

/// <summary>A prévia do IQD do mês (RN53, RN54).</summary>
public sealed record PreviaDoIqd(double? Iqd, Classificacao? Classificacao, IReadOnlyList<FamiliaNaPrevia> Familias)
{
    public const string AvisoIr = "IR não informado";
    public const string AvisoFc = "FC não informado";

    public IReadOnlyList<string> Avisos =>
        [.. new[] { Familias.Any(f => f.IrNaoInformado) ? AvisoIr : null, Familias.Any(f => f.FcNaoInformado) ? AvisoFc : null }.OfType<string>()];

    public static Classificacao Classificar(double indice) => indice >= Limiares.Oficial ? Indicadores.Classificacao.Conforme : Indicadores.Classificacao.NaoConforme;

    /// <summary>
    /// <c>IQF = (IR × 0,25 + IC × 0,75) × FC</c> por família e <c>IQD = Σ (IQF × IA)</c>, com IA a participação da família no
    /// tráfego validado do mês. IR e FC sem dado valem 1, com aviso. Família sem validada fica fora.
    /// </summary>
    public static PreviaDoIqd Calcular(IEnumerable<FamiliaDoMes> familias)
    {
        ArgumentNullException.ThrowIfNull(familias);
        var comDado = familias.Where(f => f.Contagem.Validadas > 0).ToList();
        var total = comDado.Sum(f => f.Contagem.Validadas);
        var naPrevia = comDado.Select(f =>
        {
            var ic = f.Contagem.Ic!.Value;
            var ir = f.Ir ?? 1;
            var fc = f.Fc ?? 1;
            var iqf = ((ir * 0.25) + (ic * 0.75)) * fc;
            return new FamiliaNaPrevia(f.Familia, ic, ir, f.Ir is null, fc, f.Fc is null, iqf, (double)f.Contagem.Validadas / total, Classificar(iqf));
        }).OrderBy(f => f.Familia, StringComparer.Ordinal).ToList();
        if (naPrevia.Count == 0)
        {
            return new PreviaDoIqd(null, null, naPrevia);
        }

        var iqd = naPrevia.Sum(f => f.Iqf * f.Ia);
        return new PreviaDoIqd(iqd, Classificar(iqd), naPrevia);
    }
}

/// <summary>
/// A saúde do cliente oficial no mês, lida das métricas dele (RN73): dias com relatório entre os dias fechados e a
/// disponibilidade. Sem as métricas, o FC fica não informado.
/// </summary>
public sealed record SaudeDoClienteOficial(bool MetricasDisponiveis, int DiasFechados, int? DiasComRelatorio, double? Disponibilidade)
{
    public const int DiasToleradosSemReporte = 3;
    public const double DisponibilidadeMinima = 0.90;

    public static SaudeDoClienteOficial Indisponivel(int diasFechados) => new(false, diasFechados, null, null);

    public int? DiasSemRelatorio => MetricasDisponiveis ? DiasFechados - DiasComRelatorio.GetValueOrDefault() : null;

    /// <summary>Relatórios enviados ÷ esperados, um por dia fechado; sem dia fechado, 1; sem métricas, nulo.</summary>
    public double? Fc => !MetricasDisponiveis ? null : DiasFechados == 0 ? 1 : (double)DiasComRelatorio!.Value / DiasFechados;

    /// <summary>Mais de 3 dias sem reporte no mês, ou disponibilidade abaixo de 90%.</summary>
    public bool EmRisco => DiasSemRelatorio > DiasToleradosSemReporte || Disponibilidade < DisponibilidadeMinima;

    /// <summary>Os dias fechados do mês até o instante: no mês corrente, até ontem; num mês passado, todos.</summary>
    public static int DiasFechadosAte(int ano, int mes, DateTimeOffset agora)
    {
        var hoje = DateOnly.FromDateTime(agora.UtcDateTime);
        var inicio = new DateOnly(ano, mes, 1);
        var fim = inicio.AddMonths(1);
        return hoje >= fim ? fim.DayNumber - inicio.DayNumber : Math.Max(0, hoje.DayNumber - inicio.DayNumber);
    }
}
