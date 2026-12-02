using System.Text.Json.Nodes;
using Mqd.Dominio.Indicadores;
using Mqd.Dominio.Validacao;

namespace Mqd.Dominio.Alertas;

/// <summary>Os disparos de uma avaliação e as chaves que ficaram normais nela (as demais não mudam).</summary>
public sealed record ResultadoDosGatilhos(IReadOnlyList<Disparo> Disparos, IReadOnlySet<string> Normais)
{
    public static ResultadoDosGatilhos Juntar(params ResultadoDosGatilhos[] resultados) =>
        new([.. resultados.SelectMany(r => r.Disparos)], resultados.SelectMany(r => r.Normais).ToHashSet(StringComparer.Ordinal));
}

/// <summary>Um erro de schema do papel <c>SERVER</c> visto pela avaliação, com a evidência já montada (RN68).</summary>
public sealed record ErroParaAlerta(string Endpoint, bool Surgiu, bool EmAberto, JsonObject Evidencia);

/// <summary>
/// As condições de RN65. No papel <c>SERVER</c>, a instituição é a própria (contraparte vazia); no A4, a transmissora.
/// Janela sem amostra suficiente não dispara nem conta como normal (RN56).
/// </summary>
public static class Gatilhos
{
    public const string CondicaoClienteOficial = "cliente-oficial";
    public const string CondicaoCobertura = "cobertura";
    public const string CondicaoAtraso = "atraso";

    /// <summary>A1: IC do endpoint, no <c>SERVER</c>, abaixo do amarelo na última hora.</summary>
    public static ResultadoDosGatilhos A1(IReadOnlyDictionary<string, Contagem> porEndpoint, Limiares limiares, PoliticaDeAlertas politica) =>
        DeIc(Gatilho.A1, Role.Server, porEndpoint, (endpoint, _) => ("", endpoint), limiares, politica);

    /// <summary>A4: IC da transmissora contraparte, no <c>CLIENT</c>, abaixo do amarelo na última hora.</summary>
    public static ResultadoDosGatilhos A4(IReadOnlyDictionary<string, Contagem> porTransmissora, Limiares limiares, PoliticaDeAlertas politica) =>
        DeIc(Gatilho.A4, Role.Client, porTransmissora, (transmissora, _) => (transmissora, ""), limiares, politica);

    /// <summary>A2: erro novo (ou reaberto) de schema no <c>SERVER</c>; normal quando o endpoint não tem erro de schema em aberto.</summary>
    public static ResultadoDosGatilhos A2(IEnumerable<ErroParaAlerta> erros, PoliticaDeAlertas politica)
    {
        ArgumentNullException.ThrowIfNull(erros);
        ArgumentNullException.ThrowIfNull(politica);
        var disparos = new List<Disparo>();
        var normais = new HashSet<string>(StringComparer.Ordinal);
        foreach (var doEndpoint in erros.GroupBy(e => e.Endpoint, StringComparer.Ordinal))
        {
            var surgidos = doEndpoint.Where(e => e.Surgiu).ToList();
            if (surgidos.Count > 0)
            {
                var evidencia = new JsonObject
                {
                    ["endpoint"] = doEndpoint.Key,
                    ["erros"] = new JsonArray([.. surgidos.Select(e => (JsonNode)e.Evidencia.DeepClone())]),
                };
                disparos.Add(new Disparo(Gatilho.A2, Role.Server, "", doEndpoint.Key, politica.NivelDe(Gatilho.A2), false, evidencia));
            }
            else if (!doEndpoint.Any(e => e.EmAberto))
            {
                normais.Add(Disparo.ChaveDoAlerta(Gatilho.A2, Role.Server, "", doEndpoint.Key));
            }
        }

        return new ResultadoDosGatilhos(disparos, normais);
    }

    /// <summary>A3: prévia do IQF de uma família abaixo do limiar (0,95 no mínimo) no acumulado do mês. Vermelho, com cópia para conformidade.</summary>
    public static ResultadoDosGatilhos A3(PreviaDoIqd previa, string mes, Limiares limiares, PoliticaDeAlertas politica)
    {
        ArgumentNullException.ThrowIfNull(previa);
        ArgumentNullException.ThrowIfNull(limiares);
        ArgumentNullException.ThrowIfNull(politica);
        var disparos = new List<Disparo>();
        var normais = new HashSet<string>(StringComparer.Ordinal);
        foreach (var familia in previa.Familias)
        {
            if (familia.Iqf < limiares.LimiarDoA3)
            {
                var evidencia = new JsonObject
                {
                    ["mes"] = mes,
                    ["family"] = familia.Familia,
                    ["iqf"] = Math.Round(familia.Iqf, 4),
                    ["ic"] = Math.Round(familia.Ic, 4),
                    ["limiar"] = limiares.LimiarDoA3,
                };
                disparos.Add(new Disparo(Gatilho.A3, Role.Server, "", familia.Familia, politica.NivelDe(Gatilho.A3), true, evidencia));
            }
            else
            {
                normais.Add(Disparo.ChaveDoAlerta(Gatilho.A3, Role.Server, "", familia.Familia));
            }
        }

        return new ResultadoDosGatilhos(disparos, normais);
    }

    /// <summary>
    /// A5: cliente oficial sem reporte em dia fechado (vermelho, com cópia para conformidade, acima de 3 dias), cobertura
    /// da última hora abaixo do mínimo, ou atraso da ingestão acima do máximo.
    /// </summary>
    public static ResultadoDosGatilhos A5(SaudeDoClienteOficial cliente, Contagem ultimaHora, TimeSpan? atraso, TimeSpan atrasoMaximo, Limiares limiares, PoliticaDeAlertas politica)
    {
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(ultimaHora);
        ArgumentNullException.ThrowIfNull(limiares);
        ArgumentNullException.ThrowIfNull(politica);
        var disparos = new List<Disparo>();
        var normais = new HashSet<string>(StringComparer.Ordinal);

        void Avaliar(string condicao, bool? dispara, bool vermelho, Func<JsonObject> evidencia)
        {
            if (dispara == true)
            {
                disparos.Add(new Disparo(Gatilho.A5, Role.Server, "", condicao, politica.NivelDe(Gatilho.A5, vermelho), vermelho, evidencia()));
            }
            else if (dispara == false)
            {
                normais.Add(Disparo.ChaveDoAlerta(Gatilho.A5, Role.Server, "", condicao));
            }
        }

        var semRelatorio = cliente.DiasSemRelatorio;
        Avaliar(CondicaoClienteOficial, semRelatorio is null ? null : semRelatorio > 0, cliente.EmRisco, () => new JsonObject
        {
            ["condicao"] = CondicaoClienteOficial,
            ["diasSemRelatorio"] = semRelatorio,
            ["diasFechados"] = cliente.DiasFechados,
            ["disponibilidade"] = cliente.Disponibilidade,
            ["riscoDeDesconformidade"] = cliente.EmRisco,
        });
        Avaliar(CondicaoCobertura, ultimaHora.Recebidas < limiares.ValidadasMinimas ? null : ultimaHora.Cobertura < limiares.CoberturaMinima, false, () => new JsonObject
        {
            ["condicao"] = CondicaoCobertura,
            ["cobertura"] = Math.Round(ultimaHora.Cobertura!.Value, 4),
            ["recebidas"] = ultimaHora.Recebidas,
            ["validadas"] = ultimaHora.Validadas,
        });
        Avaliar(CondicaoAtraso, atraso > atrasoMaximo ? true : atraso is null ? null : false, false, () => new JsonObject
        {
            ["condicao"] = CondicaoAtraso,
            ["atrasoSegundos"] = (long)atraso!.Value.TotalSeconds,
            ["maximoSegundos"] = (long)atrasoMaximo.TotalSeconds,
        });
        return new ResultadoDosGatilhos(disparos, normais);
    }

    private static ResultadoDosGatilhos DeIc(Gatilho gatilho, Role role, IReadOnlyDictionary<string, Contagem> contagens, Func<string, Contagem, (string Contraparte, string Alvo)> chave, Limiares limiares, PoliticaDeAlertas politica)
    {
        ArgumentNullException.ThrowIfNull(contagens);
        ArgumentNullException.ThrowIfNull(limiares);
        ArgumentNullException.ThrowIfNull(politica);
        var disparos = new List<Disparo>();
        var normais = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (nome, contagem) in contagens)
        {
            var (contraparte, alvo) = chave(nome, contagem);
            switch (limiares.IcAbaixoDoAmarelo(contagem))
            {
                case true:
                    var evidencia = new JsonObject
                    {
                        ["janela"] = "1h",
                        ["ic"] = Math.Round(contagem.Ic!.Value, 4),
                        ["validadas"] = contagem.Validadas,
                        ["invalidasSchema"] = contagem.InvalidasSchema,
                        ["limiar"] = limiares.Amarelo,
                    };
                    evidencia[role == Role.Server ? "endpoint" : "contraparte"] = nome;
                    disparos.Add(new Disparo(gatilho, role, contraparte, alvo, politica.NivelDe(gatilho), false, evidencia));
                    break;
                case false:
                    normais.Add(Disparo.ChaveDoAlerta(gatilho, role, contraparte, alvo));
                    break;
            }
        }

        return new ResultadoDosGatilhos(disparos, normais);
    }
}
