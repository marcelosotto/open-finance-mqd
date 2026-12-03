using System.Globalization;
using Mqd.Dominio.Configuracao;
using Mqd.Dominio.Indicadores;

namespace Mqd.Dominio.RetornoOficial;

/// <summary>Os dois arquivos do retorno oficial (RN70): os tickets semanais e o IQD mensal.</summary>
public enum TipoDeRetorno
{
    Tickets,
    Iqd,
}

/// <summary>Um apontamento semanal do servidor central (RN71), com o prazo de resolução.</summary>
public sealed record Ticket(string Codigo, string Familia, string Endpoint, string Campo, string TipoOficial, DateTimeOffset EmitidoEm, DateTimeOffset Prazo, DateTimeOffset? ResolvidoEm)
{
    /// <summary>Resolvido até o prazo.</summary>
    public bool NoPrazo => ResolvidoEm is { } resolvido && resolvido <= Prazo;

    /// <summary>Já tem desfecho: resolvido ou com o prazo vencido (research R4 da spec 009).</summary>
    public bool Decidido(DateTimeOffset agora) => ResolvidoEm is not null || agora > Prazo;
}

/// <summary>O resultado oficial de uma família no mês.</summary>
public sealed record FamiliaOficial(string Familia, double Ic, double Ir, double Fc, double Iqf, double Ia);

/// <summary>O IQD oficial do mês, por família.</summary>
public sealed record IqdOficial(int Ano, int Mes, double Iqd, IReadOnlyList<FamiliaOficial> Familias);

/// <summary>
/// O arquivo do retorno no formato provisório (research R1 da spec 009, PA02 pendente): CSV com cabeçalho, separado por
/// vírgula ou ponto e vírgula. Qualquer desvio é formato desconhecido, com a linha e a coluna.
/// </summary>
public static class LeitorDoRetorno
{
    public static readonly IReadOnlyList<string> ColunasDosTickets = ["codigo", "family", "endpoint", "campo", "tipoOficial", "emitidoEm", "prazo", "resolvidoEm"];
    public static readonly IReadOnlyList<string> ColunasDoIqd = ["mes", "family", "ic", "ir", "fc", "iqf", "ia", "iqd"];

    public static (IReadOnlyList<Ticket>? Tickets, IReadOnlyList<ErroDeCampo> Erros) Tickets(string texto)
    {
        var (linhas, separador, erros) = Linhas(texto, ColunasDosTickets);
        var tickets = new List<Ticket>();
        foreach (var (numero, celulas) in linhas)
        {
            var leitor = new Celulas(numero, celulas, separador, erros);
            var textos = Enumerable.Range(0, 5).Select(leitor.Texto).ToList();
            var emitido = leitor.Data(5);
            var prazo = leitor.Data(6);
            var resolvido = celulas[7].Length == 0 ? null : leitor.Data(7);
            if (emitido is { } e && prazo is { } p && textos.All(t => t is not null))
            {
                tickets.Add(new Ticket(textos[0]!, textos[1]!, textos[2]!, textos[3]!, textos[4]!, e, p, resolvido));
            }
        }

        if (erros.Count == 0 && tickets.Select(t => t.Codigo).Distinct(StringComparer.Ordinal).Count() != tickets.Count)
        {
            erros.Add(new ErroDeCampo("codigo", "Código de ticket repetido no arquivo."));
        }

        return erros.Count == 0 ? (tickets, erros) : (null, erros);
    }

    public static (IqdOficial? Iqd, IReadOnlyList<ErroDeCampo> Erros) Iqd(string texto)
    {
        var (linhas, separador, erros) = Linhas(texto, ColunasDoIqd);
        var familias = new List<FamiliaOficial>();
        var meses = new HashSet<string>(StringComparer.Ordinal);
        var iqds = new HashSet<double>();
        foreach (var (numero, celulas) in linhas)
        {
            var leitor = new Celulas(numero, celulas, separador, erros);
            if (!DateOnly.TryParseExact(celulas[0] + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                erros.Add(new ErroDeCampo($"linha {numero}: mes", "Mês em AAAA-MM."));
            }

            meses.Add(celulas[0]);
            var valores = Enumerable.Range(2, 6).Select(leitor.Numero).ToList();
            if (valores.All(v => v is not null) && leitor.Texto(1) is { } familia)
            {
                familias.Add(new FamiliaOficial(familia, valores[0]!.Value, valores[1]!.Value, valores[2]!.Value, valores[3]!.Value, valores[4]!.Value));
                iqds.Add(valores[5]!.Value);
            }
        }

        if (erros.Count == 0 && (meses.Count != 1 || iqds.Count != 1))
        {
            erros.Add(new ErroDeCampo("mes", "Um mês e um IQD só no arquivo."));
        }

        if (erros.Count > 0)
        {
            return (null, erros);
        }

        var mes = DateOnly.ParseExact(meses.Single() + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return (new IqdOficial(mes.Year, mes.Month, iqds.Single(), familias), erros);
    }

    private static (List<(int Numero, string[] Celulas)> Linhas, char Separador, List<ErroDeCampo> Erros) Linhas(string texto, IReadOnlyList<string> colunas)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var erros = new List<ErroDeCampo>();
        var todas = texto.TrimStart('﻿').Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var cabecalho = todas[0].Trim();
        var separador = cabecalho.Contains(';', StringComparison.Ordinal) ? ';' : ',';
        if (!cabecalho.Split(separador).Select(c => c.Trim()).SequenceEqual(colunas, StringComparer.Ordinal))
        {
            erros.Add(new ErroDeCampo("cabecalho", $"Esperado: {string.Join(separador, colunas)}."));
            return ([], separador, erros);
        }

        var linhas = new List<(int, string[])>();
        for (var i = 1; i < todas.Length; i++)
        {
            if (todas[i].Trim().Length == 0)
            {
                continue;
            }

            var celulas = todas[i].Split(separador).Select(c => c.Trim()).ToArray();
            if (celulas.Length != colunas.Count)
            {
                erros.Add(new ErroDeCampo($"linha {i + 1}", $"Esperadas {colunas.Count} colunas."));
                continue;
            }

            linhas.Add((i + 1, celulas));
        }

        if (linhas.Count == 0 && erros.Count == 0)
        {
            erros.Add(new ErroDeCampo("arquivo", "Arquivo sem linhas."));
        }

        return (linhas, separador, erros);
    }

    private sealed class Celulas(int numero, string[] celulas, char separador, List<ErroDeCampo> erros)
    {
        public string? Texto(int coluna)
        {
            if (celulas[coluna].Length > 0)
            {
                return celulas[coluna];
            }

            erros.Add(new ErroDeCampo($"linha {numero}: coluna {coluna + 1}", "Valor vazio."));
            return null;
        }

        public DateTimeOffset? Data(int coluna)
        {
            if (DateTimeOffset.TryParse(celulas[coluna], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var data))
            {
                return data;
            }

            erros.Add(new ErroDeCampo($"linha {numero}: coluna {coluna + 1}", "Data em ISO 8601."));
            return null;
        }

        public double? Numero(int coluna)
        {
            var texto = separador == ';' ? celulas[coluna].Replace(',', '.') : celulas[coluna];
            if (double.TryParse(texto, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var valor))
            {
                return valor;
            }

            erros.Add(new ErroDeCampo($"linha {numero}: coluna {coluna + 1}", "Número de 0 a 1, com ponto decimal."));
            return null;
        }
    }
}

/// <summary>RN71: o IR da família no mês é a razão entre os tickets resolvidos no prazo e os já decididos (research R4).</summary>
public static class IndiceDeResolucao
{
    /// <summary>Por família, os tickets emitidos no mês; sem ticket decidido, a família fica de fora (IR não informado).</summary>
    public static IReadOnlyDictionary<string, double> Por(IEnumerable<Ticket> tickets, int ano, int mes, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(tickets);
        return tickets
            .Where(t => t.EmitidoEm.Year == ano && t.EmitidoEm.Month == mes && t.Decidido(agora))
            .GroupBy(t => t.Familia, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (double)g.Count(t => t.NoPrazo) / g.Count(), StringComparer.Ordinal);
    }
}

/// <summary>A comparação de uma família: os índices oficiais, os da prévia e a diferença de IC em pontos percentuais.</summary>
public sealed record DiferencaDaFamilia(string Familia, double IcOficial, double? IcPrevia, double? DiferencaDeIcEmPontos, double IqfOficial, double? IqfPrevia)
{
    /// <summary>Acima da tolerância, ou sem prévia para comparar, a régua precisa de calibragem (RN72).</summary>
    public bool PedeCalibragem => DiferencaDeIcEmPontos is not { } diferenca || Math.Abs(diferenca) > Conciliacao.ToleranciaEmPontos;
}

/// <summary>A conciliação de um mês (UC10).</summary>
public sealed record ResultadoDaConciliacao(int Ano, int Mes, double IqdOficial, double? IqdPrevia, IReadOnlyList<DiferencaDaFamilia> Familias)
{
    public IReadOnlyList<string> FamiliasParaCalibrar => [.. Familias.Where(f => f.PedeCalibragem).Select(f => f.Familia)];
}

/// <summary>RN72: IC, IQF e IQD da prévia contra o oficial; acima de 1 ponto percentual no IC, item de calibragem (PA10).</summary>
public static class Conciliacao
{
    public const double ToleranciaEmPontos = 1.0;

    public static ResultadoDaConciliacao Comparar(IqdOficial oficial, PreviaDoIqd previa)
    {
        ArgumentNullException.ThrowIfNull(oficial);
        ArgumentNullException.ThrowIfNull(previa);
        var naPrevia = previa.Familias.ToDictionary(f => f.Familia, StringComparer.Ordinal);
        var familias = oficial.Familias.OrderBy(f => f.Familia, StringComparer.Ordinal).Select(f =>
        {
            var daPrevia = naPrevia.GetValueOrDefault(f.Familia);
            var diferenca = daPrevia is null ? (double?)null : Math.Round((daPrevia.Ic - f.Ic) * 100, 2);
            return new DiferencaDaFamilia(f.Familia, f.Ic, daPrevia?.Ic, diferenca, f.Iqf, daPrevia?.Iqf);
        }).ToList();
        return new ResultadoDaConciliacao(oficial.Ano, oficial.Mes, oficial.Iqd, previa.Iqd, familias);
    }
}
