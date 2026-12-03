using Mqd.Dominio.Alertas;
using Mqd.Dominio.Amostras;
using Mqd.Dominio.Ciclo;
using Mqd.Dominio.Indicadores;
using Mqd.Dominio.Validacao;

namespace Mqd.Dominio.Configuracao;

/// <summary>Um campo recusado na configuração, com o caminho no JSON da seção (RN81).</summary>
public sealed record ErroDeCampo(string Campo, string Mensagem);

/// <summary>Os nomes das seções do contrato (<c>/api/v1/configuracao/{secao}</c>).</summary>
public static class Secoes
{
    public const string Semaforo = "semaforo";
    public const string Gatilhos = "gatilhos";
    public const string Destinos = "destinos-de-alerta";
    public const string Amostragem = "amostragem";
    public const string Mascara = "mascara";
    public const string Limites = "limites";
    public const string Retencao = "retencao";

    public static IReadOnlyList<string> Todas { get; } = [Semaforo, Gatilhos, Destinos, Amostragem, Mascara, Limites, Retencao];

    /// <summary>A retenção muda só por implantação, depois do jurídico (RN44).</summary>
    public static bool Editavel(string secao) => secao != Retencao && Todas.Contains(secao);
}

/// <summary>Os limiares do semáforo (RN55, RN56).</summary>
public sealed record ConfiguracaoDoSemaforo(double Verde, double Amarelo, double CoberturaMinima, long ValidadasMinimas);

/// <summary>O limiar do A3, o atraso do A5 e o ciclo do erro (RN61, RN65).</summary>
public sealed record ConfiguracaoDosGatilhos(double LimiarDoA3, int AtrasoMaximoMinutos, int JanelaSemOcorrenciaHoras, long ValidadasParaResolver);

/// <summary>A retenção de cada dado, em dias (RN44).</summary>
public sealed record ConfiguracaoDaRetencao(int CorpoNoLogDias, int AmostrasDias, int LogDeIngestaoDias, int ResultadosDias);

/// <summary>O limite do corpo (RN27) e as interações guardadas por erro e hora (RN29).</summary>
public sealed record ConfiguracaoDosLimites(long LimiteDoCorpoEmBytes, int InteracoesPorErro)
{
    /// <summary>O teto da biblioteca de captura.</summary>
    public const long QuatroMegabytes = 4 * 1024 * 1024;

    public const int MaximoDeInteracoes = 50;
}

/// <summary>
/// A configuração editável pelo back-office (UC12): cada seção do contrato, sobre os valores da implantação (research R1
/// da spec 007). <see cref="Conferir"/> aplica os pisos oficiais (RN81).
/// </summary>
public sealed record Configuracao(
    ConfiguracaoDoSemaforo Semaforo,
    ConfiguracaoDosGatilhos Gatilhos,
    IReadOnlyDictionary<Gatilho, Nivel> Niveis,
    IReadOnlyList<RegraDeAmostragem> Amostragem,
    int AmostrasPorErro,
    IReadOnlyList<string> Mascara,
    ConfiguracaoDosLimites Limites,
    ConfiguracaoDaRetencao Retencao)
{
    public Limiares Limiares() => new(Semaforo.Verde, Semaforo.Amarelo, Semaforo.CoberturaMinima, Semaforo.ValidadasMinimas, Gatilhos.LimiarDoA3);

    public RegrasDoCiclo Ciclo() => new(TimeSpan.FromHours(Gatilhos.JanelaSemOcorrenciaHoras), Gatilhos.ValidadasParaResolver);

    public PoliticaDeAlertas Politica() => new(Niveis);

    public ConfiguracaoDaAmostragem Amostragens() => new(Amostragem);

    public ConfiguracaoDaMascara Mascaras() => new(Mascara);

    public ConfiguracaoDasAmostras Amostras() => new(AmostrasPorErro, Limites.InteracoesPorErro);

    /// <summary>Os campos fora das regras, vazio quando a configuração vale.</summary>
    public IReadOnlyList<ErroDeCampo> Conferir()
    {
        var erros = new List<ErroDeCampo>();
        void Exigir(bool condicao, string campo, string mensagem)
        {
            if (!condicao)
            {
                erros.Add(new ErroDeCampo(campo, mensagem));
            }
        }

        Exigir(Semaforo.Amarelo is >= Indicadores.Limiares.Oficial and <= 1, "amarelo", "De 0,95, o limiar oficial, a 1 (RN81).");
        Exigir(Semaforo.Verde >= Semaforo.Amarelo && Semaforo.Verde <= 1, "verde", "Do amarelo a 1.");
        Exigir(Semaforo.CoberturaMinima is >= 0 and <= 1, "coberturaMinima", "De 0 a 1.");
        Exigir(Semaforo.ValidadasMinimas >= 1, "validadasMinimas", "Ao menos 1.");
        Exigir(Gatilhos.LimiarDoA3 is >= Indicadores.Limiares.Oficial and <= 1, "limiarDoA3", "De 0,95, o limiar oficial, a 1 (RN81).");
        Exigir(Gatilhos.AtrasoMaximoMinutos >= 1, "atrasoMaximoMinutos", "Ao menos 1.");
        Exigir(Gatilhos.JanelaSemOcorrenciaHoras >= 1, "janelaSemOcorrenciaHoras", "Ao menos 1.");
        Exigir(Gatilhos.ValidadasParaResolver >= 1, "validadasParaResolver", "Ao menos 1.");
        Exigir(!Niveis.TryGetValue(Gatilho.A3, out var nivelDoA3) || nivelDoA3 == Nivel.Vermelho, "niveis.A3", "O A3 nunca fica abaixo de vermelho (RN69).");
        for (var i = 0; i < Amostragem.Count; i++)
        {
            var regra = Amostragem[i];
            Exigir(regra.Percentual is >= 0 and <= ConfiguracaoDaAmostragem.Tudo, $"regras[{i}].percentual", "De 0 a 100.");
            Exigir(Amostragem.Take(i).All(r => r.Role != regra.Role || r.FrequencyClass != regra.FrequencyClass), $"regras[{i}]", "Regra repetida para o papel e a classe.");
        }

        Exigir(AmostrasPorErro is >= ConfiguracaoDasAmostras.MinimoPorErro and <= ConfiguracaoDasAmostras.MaximoPorErro, "amostrasPorErro", "De 1 a 10 (RN43).");
        Exigir(Mascara.Contains(ConfiguracaoDaMascara.CompanyCnpj), "atributos", "companyCnpj não sai da máscara (RN40, RN81).");
        Exigir(Mascara.All(a => a.Length > 0), "atributos", "Atributo vazio.");
        Exigir(Limites.LimiteDoCorpoEmBytes is >= 1 and <= ConfiguracaoDosLimites.QuatroMegabytes, "limiteDoCorpoEmBytes", "De 1 byte a 4 MB, o teto da biblioteca.");
        Exigir(Limites.InteracoesPorErro is >= 1 and <= ConfiguracaoDosLimites.MaximoDeInteracoes, "interacoesPorErro", "De 1 a 50 (RN29).");
        return erros;
    }
}
