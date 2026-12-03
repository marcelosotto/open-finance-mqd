using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using Mqd.Dominio.Alertas;
using Mqd.Dominio.Ciclo;
using Mqd.Dominio.Indicadores;
using Mqd.Dominio.Validacao;
using Mqd.Servico.Armazenamento;
using Mqd.Servico.Estado;
using Mqd.Servico.Indicadores;

namespace Mqd.Servico.Avaliacao;

/// <summary>O que uma avaliação fez.</summary>
public sealed record ResumoDaAvaliacao(int ErrosMudados, int Abertos, int Atualizados, int Encerrados);

/// <summary>Avisa os destinos do nível do alerta, menos o painel, que é a API (RN69).</summary>
public interface INotificador
{
    Task Notificar(Alerta alerta, CancellationToken cancelamento);
}

/// <summary>Por webhook, um por destino (research R7 da spec 006). Sem URL, o destino fica só registrado no alerta e no log.</summary>
public sealed partial class NotificadorPorWebhook(HttpClient http, OpcoesDoMqd opcoes, ILogger<NotificadorPorWebhook> log) : INotificador
{
    public async Task Notificar(Alerta alerta, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(alerta);
        foreach (var destino in alerta.Destinos.Where(d => d != Destino.Painel))
        {
            if (!opcoes.Alertas.Webhooks.TryGetValue(destino.ToString(), out var url))
            {
                LogSemWebhook(log, alerta.Id, destino);
                continue;
            }

            try
            {
                using var resposta = await http.PostAsJsonAsync(url, FormatoDoAlerta.Json(alerta), cancelamento).ConfigureAwait(false);
                resposta.EnsureSuccessStatusCode();
            }
            catch (Exception erro) when (erro is HttpRequestException or TaskCanceledException)
            {
                LogFalhou(log, alerta.Id, destino, erro.Message);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Alerta {Alerta} para {Destino}, sem webhook configurado")]
    private static partial void LogSemWebhook(ILogger logger, string alerta, Destino destino);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Alerta {Alerta} não chegou a {Destino}: {Motivo}")]
    private static partial void LogFalhou(ILogger logger, string alerta, Destino destino, string motivo);
}

/// <summary>O alerta no formato do contrato (<c>Alerta</c> em openapi/validador-mqd.yaml).</summary>
public static class FormatoDoAlerta
{
    public static string Etag(Alerta alerta)
    {
        ArgumentNullException.ThrowIfNull(alerta);
        return string.Create(CultureInfo.InvariantCulture, $"\"v{alerta.Versao}\"");
    }

    public static JsonObject Json(Alerta alerta)
    {
        ArgumentNullException.ThrowIfNull(alerta);
        return new JsonObject
        {
            ["alertaId"] = alerta.Id,
            ["gatilho"] = alerta.Gatilho.ToString(),
            ["nivel"] = TextosDoEstado.De(alerta.Nivel),
            ["estado"] = TextosDoEstado.De(alerta.Estado),
            ["role"] = Codigos.De(alerta.Role),
            ["contraparte"] = alerta.Contraparte.Length > 0 ? alerta.Contraparte : null,
            ["endpoint"] = alerta.Gatilho is Gatilho.A1 or Gatilho.A2 ? alerta.Alvo : null,
            ["alvo"] = alerta.Alvo,
            ["abertoEm"] = Instante(alerta.AbertoEm),
            ["atualizadoEm"] = Instante(alerta.AtualizadoEm),
            ["evidencia"] = alerta.Evidencia.DeepClone(),
            ["destinos"] = new JsonArray([.. alerta.Destinos.Select(d => (JsonNode)TextosDoEstado.De(d))]),
            ["versao"] = Etag(alerta),
        };
    }

    public static string Instante(DateTimeOffset instante) => instante.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
}

/// <summary>
/// O avaliador (sequência 04): a cada 5 minutos, o ciclo de vida dos erros (RN61), A2 e A5; a cada hora, A1, A3 e A4
/// (RN65). Um alerta aberto por chave (RN66), encerrado depois de 2 janelas normais (RN67), com o histórico de cada
/// mudança e o aviso aos destinos do nível ao abrir e ao subir de nível (RN69).
/// </summary>
public sealed partial class Avaliador(
    OpcoesDoMqd opcoes,
    ILeituraDeIndicadores leitura,
    ServicoDeIndicadores indicadores,
    IClienteOficial cliente,
    IRepositorioDeEstado estado,
    INotificador notificador,
    TimeProvider tempo,
    ILogger<Avaliador> log,
    Configuracao.ConfiguracaoVigente? vigente = null) : BackgroundService
{
    public const int InteracoesNaEvidencia = 5;

    private static readonly Gatilho[] DoRitmoCurto = [Gatilho.A2, Gatilho.A5];
    private static readonly Gatilho[] DoRitmoLongo = [Gatilho.A1, Gatilho.A3, Gatilho.A4];

    private readonly Dominio.Configuracao.Configuracao _daImplantacao = Configuracao.FormatoDaConfiguracao.DaImplantacao(opcoes);

    /// <summary>A configuração vigente, relida a cada avaliação (RN80).</summary>
    private Dominio.Configuracao.Configuracao Atual => vigente?.Atual ?? _daImplantacao;

    private Limiares LimiaresAtuais => Atual.Limiares();

    private RegrasDoCiclo CicloAtual => Atual.Ciclo();

    private PoliticaDeAlertas PoliticaAtual => Atual.Politica();

    public async Task<ResumoDaAvaliacao> AvaliarRitmoCurto(CancellationToken cancelamento)
    {
        var agora = tempo.GetUtcNow();
        var observados = await leitura.Erros(cancelamento).ConfigureAwait(false);
        var guardados = await estado.Erros(cancelamento).ConfigureAwait(false);
        var mudados = new List<SituacaoDoErro>();
        var paraAlerta = new List<ErroParaAlerta>();
        foreach (var erro in observados)
        {
            var anterior = guardados.GetValueOrDefault(erro.Chave);
            var observacao = new ObservacaoDoErro(erro.Chave, erro.PrimeiraVez, erro.UltimaVez, erro.PrimeiraEvidencia, erro.SoDoReprocessamento);
            var validadas = CicloDoErro.PodeResolver(anterior, observacao, agora, CicloAtual)
                ? await leitura.ValidadasDesde(erro.Role, erro.Contraparte, erro.Endpoint, erro.UltimaVez, cancelamento).ConfigureAwait(false)
                : 0;
            var situacao = CicloDoErro.Avaliar(anterior, observacao, validadas, agora, CicloAtual);
            if (situacao != anterior)
            {
                mudados.Add(situacao);
            }

            if (erro.Role == Codigos.De(Role.Server) && erro.Origem == Codigos.De(OrigemDaRegra.Schema))
            {
                // Um erro que só o reprocessamento viu nasce ativo e não dispara A2 (RN77).
                var surgiu = !erro.SoDoReprocessamento && ((anterior is null && situacao.Estado == EstadoDoErro.Novo) || (anterior?.Estado == EstadoDoErro.Resolvido && situacao.Estado == EstadoDoErro.Reaberto));
                var evidencia = surgiu ? await Evidencia(erro, cancelamento).ConfigureAwait(false) : [];
                paraAlerta.Add(new ErroParaAlerta(erro.Endpoint, surgiu, situacao.EmAberto, evidencia));
            }
        }

        await estado.SalvarErros(mudados, cancelamento).ConfigureAwait(false);
        var ultimaHora = (await leitura.Agrupada(new CorteDosIndicadores(Role: Codigos.De(Role.Server)), "endpoint", agora.AddHours(-1), agora, cancelamento).ConfigureAwait(false))
            .Values.Aggregate(Contagem.Vazia, (total, c) => total.Somar(c));
        var saude = await cliente.Saude(agora.Year, agora.Month, agora, cancelamento).ConfigureAwait(false);
        var atraso = await leitura.Atraso(agora - opcoes.Alertas.RitmoCurto, cancelamento).ConfigureAwait(false);
        var resultado = ResultadoDosGatilhos.Juntar(
            Gatilhos.A2(paraAlerta, PoliticaAtual),
            Gatilhos.A5(saude, ultimaHora, atraso, TimeSpan.FromMinutes(Atual.Gatilhos.AtrasoMaximoMinutos), LimiaresAtuais, PoliticaAtual));
        var resumo = await Aplicar(DoRitmoCurto, resultado, agora, cancelamento).ConfigureAwait(false);
        return resumo with { ErrosMudados = mudados.Count };
    }

    public async Task<ResumoDaAvaliacao> AvaliarRitmoLongo(CancellationToken cancelamento)
    {
        var agora = tempo.GetUtcNow();
        var servidor = await leitura.Agrupada(new CorteDosIndicadores(Role: Codigos.De(Role.Server)), "endpoint", agora.AddHours(-1), agora, cancelamento).ConfigureAwait(false);
        var transmissoras = await leitura.Agrupada(new CorteDosIndicadores(Role: Codigos.De(Role.Client)), "contraparte", agora.AddHours(-1), agora, cancelamento).ConfigureAwait(false);
        var (previa, _) = await indicadores.Previa(agora.Year, agora.Month, agora, cancelamento).ConfigureAwait(false);
        var resultado = ResultadoDosGatilhos.Juntar(
            Gatilhos.A1(servidor, LimiaresAtuais, PoliticaAtual),
            Gatilhos.A3(previa, agora.ToString("yyyy-MM", CultureInfo.InvariantCulture), LimiaresAtuais, PoliticaAtual),
            Gatilhos.A4(transmissoras, LimiaresAtuais, PoliticaAtual));
        return await Aplicar(DoRitmoLongo, resultado, agora, cancelamento).ConfigureAwait(false);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        await Task.WhenAll(
            Ritmo(opcoes.Alertas.RitmoCurto, AvaliarRitmoCurto, stoppingToken),
            Ritmo(opcoes.Alertas.RitmoLongo, AvaliarRitmoLongo, stoppingToken)).ConfigureAwait(false);
    }

    private async Task Ritmo(TimeSpan periodo, Func<CancellationToken, Task<ResumoDaAvaliacao>> avaliacao, CancellationToken cancelamento)
    {
        using var relogio = new PeriodicTimer(periodo, tempo);
        try
        {
            do
            {
                try
                {
                    var resumo = await avaliacao(cancelamento).ConfigureAwait(false);
                    LogAvaliacao(log, periodo, resumo.ErrosMudados, resumo.Abertos, resumo.Atualizados, resumo.Encerrados);
                }
                catch (Exception erro) when (erro is HttpRequestException or ClickHouseException or MongoException or TimeoutException || (erro is TaskCanceledException && !cancelamento.IsCancellationRequested))
                {
                    LogFalha(log, periodo, erro.Message);
                }
            }
            while (await relogio.WaitForNextTickAsync(cancelamento).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (cancelamento.IsCancellationRequested)
        {
        }
    }

    private async Task<JsonObject> Evidencia(ErroObservado erro, CancellationToken cancelamento)
    {
        var interacoes = await leitura.Interacoes(erro, InteracoesNaEvidencia, cancelamento).ConfigureAwait(false);
        var ids = interacoes.Count > 0 ? interacoes : [erro.PrimeiraEvidencia];
        return new JsonObject
        {
            ["campo"] = erro.Campo,
            ["tipoOficial"] = erro.Tipo,
            ["esperado"] = erro.Esperado,
            ["valorMascarado"] = erro.ValorMascarado,
            ["fapiInteractionIds"] = new JsonArray([.. ids.Select(i => (JsonNode)i)]),
            ["primeiraVez"] = FormatoDoAlerta.Instante(erro.PrimeiraVez),
            ["investigacao"] = opcoes.Alertas.LinkDaInvestigacao.Replace("{fapiInteractionId}", erro.PrimeiraEvidencia, StringComparison.Ordinal),
        };
    }

    private async Task<ResumoDaAvaliacao> Aplicar(Gatilho[] gatilhos, ResultadoDosGatilhos resultado, DateTimeOffset agora, CancellationToken cancelamento)
    {
        var abertos = (await estado.AlertasEmAberto(cancelamento).ConfigureAwait(false)).Where(a => gatilhos.Contains(a.Gatilho)).ToDictionary(a => a.Chave, StringComparer.Ordinal);
        var contagem = new Dictionary<Mudanca, int>();
        foreach (var disparo in resultado.Disparos)
        {
            var mudanca = await Mudar(abertos.GetValueOrDefault(disparo.Chave), disparo, disparo.Chave, agora, cancelamento).ConfigureAwait(false);
            contagem[mudanca] = contagem.GetValueOrDefault(mudanca) + 1;
        }

        var disparadas = resultado.Disparos.Select(d => d.Chave).ToHashSet(StringComparer.Ordinal);
        foreach (var aberto in abertos.Values.Where(a => resultado.Normais.Contains(a.Chave) && !disparadas.Contains(a.Chave)))
        {
            var mudanca = await Mudar(aberto, null, aberto.Chave, agora, cancelamento).ConfigureAwait(false);
            contagem[mudanca] = contagem.GetValueOrDefault(mudanca) + 1;
        }

        return new ResumoDaAvaliacao(
            0,
            contagem.GetValueOrDefault(Mudanca.Aberto),
            contagem.GetValueOrDefault(Mudanca.Atualizado) + contagem.GetValueOrDefault(Mudanca.SubiuDeNivel),
            contagem.GetValueOrDefault(Mudanca.Encerrado));
    }

    /// <summary>Grava a mudança; num conflito com outra instância, relê o aberto da chave e tenta de novo.</summary>
    private async Task<Mudanca> Mudar(Alerta? aberto, Disparo? disparo, string chave, DateTimeOffset agora, CancellationToken cancelamento)
    {
        for (var tentativa = 0; tentativa < 3; tentativa++)
        {
            var (alerta, mudanca) = CicloDoAlerta.Aplicar(aberto, disparo, agora, () => Guid.NewGuid().ToString("N"));
            if (alerta is null)
            {
                return mudanca;
            }

            if (await estado.Salvar(alerta, cancelamento).ConfigureAwait(false))
            {
                await estado.Registrar(new EntradaDoHistorico(agora, "alerta", alerta.Id, TextosDoEstado.De(mudanca), aberto is null ? null : FormatoDoAlerta.Json(aberto).ToJsonString(), FormatoDoAlerta.Json(alerta).ToJsonString(), "avaliador", "sistema", TextosDoEstado.De(mudanca), $"avaliacao-{agora.ToUnixTimeSeconds()}"), cancelamento).ConfigureAwait(false);
                if (mudanca is Mudanca.Aberto or Mudanca.SubiuDeNivel)
                {
                    await notificador.Notificar(alerta, cancelamento).ConfigureAwait(false);
                }

                return mudanca;
            }

            aberto = (await estado.AlertasEmAberto(cancelamento).ConfigureAwait(false)).FirstOrDefault(a => a.Chave == chave);
            if (aberto is null && disparo is null)
            {
                return Mudanca.Nenhuma;
            }
        }

        LogConflito(log, chave);
        return Mudanca.Nenhuma;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Avaliação de {Ritmo}: {Erros} erros mudaram de estado, {Abertos} alertas abertos, {Atualizados} atualizados, {Encerrados} encerrados")]
    private static partial void LogAvaliacao(ILogger logger, TimeSpan ritmo, int erros, int abertos, int atualizados, int encerrados);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Avaliação de {Ritmo} falhou, nova tentativa no próximo ciclo: {Motivo}")]
    private static partial void LogFalha(ILogger logger, TimeSpan ritmo, string motivo);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Alerta da chave {Chave} em conflito depois de 3 tentativas")]
    private static partial void LogConflito(ILogger logger, string chave);
}
