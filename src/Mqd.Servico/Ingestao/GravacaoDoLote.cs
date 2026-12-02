using System.Diagnostics.Metrics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mqd.Dominio.Amostras;
using Mqd.Dominio.Ingestao;
using Mqd.Servico.Armazenamento;
using Mqd.Servico.Estado;

namespace Mqd.Servico.Ingestao;

/// <summary>O que um lote gravou.</summary>
public sealed record ResumoDaGravacao(int Respostas, int Erros, int Malformados, int Repetidos, int Amostras, int Interacoes, int RegistrosDeIngestao);

/// <summary>Os contadores do worker, em OpenTelemetry pelo medidor <c>Mqd</c> (RNF10), com o total da instância.</summary>
public sealed class MetricasDoWorker : IDisposable
{
    public const string NomeDoMedidor = "Mqd";

    private readonly Meter _medidor = new(NomeDoMedidor);
    private readonly Counter<long> _repetidos;
    private long _totalDeRepetidos;

    public MetricasDoWorker() =>
        _repetidos = _medidor.CreateCounter<long>("mqd.eventos.repetidos", description: "Eventos descartados por eventId já gravado (RN13)");

    /// <summary>Os repetidos descartados desde a subida da instância.</summary>
    public long Repetidos => Interlocked.Read(ref _totalDeRepetidos);

    public void ContarRepetidos(int quantidade)
    {
        if (quantidade > 0)
        {
            Interlocked.Add(ref _totalDeRepetidos, quantidade);
            _repetidos.Add(quantidade);
        }
    }

    public void Dispose() => _medidor.Dispose();
}

/// <summary>
/// A gravação de um lote lido do log (UC01, UC03, UC04): descarta os <c>eventId</c> já gravados (RN13), valida as
/// respostas e as paginações, grava os resultados, as amostras e as interações dentro da cota da hora (RN29, RN43) e os
/// registros do log de ingestão, e só então marca os eventos como vistos. Uma falha no meio volta o lote inteiro; o
/// ClickHouse deduplica as linhas regravadas.
/// </summary>
public sealed class GravacaoDoLote(
    OpcoesDoMqd opcoes,
    ProcessadorDeLote respostas,
    ProcessadorDePaginacoes paginacoes,
    IDeduplicacao deduplicacao,
    ICotaPorHora cota,
    IGravadorDeLinhas gravador,
    MetricasDoWorker metricas)
{
    private readonly ConfiguracaoDasAmostras _amostras = new(opcoes.AmostrasPorErro, opcoes.InteracoesPorErro);

    public async Task<ResumoDaGravacao> Gravar(IReadOnlyList<MensagemDoLog> mensagens, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(mensagens);
        var kafka = opcoes.Kafka;
        var registros = mensagens.Where(m => m.Topico == kafka.TopicoDoLogDeIngestao).Select(m => Registro(m.Valor)).OfType<JsonObject>().ToList();
        var eventos = mensagens.Where(m => m.Topico != kafka.TopicoDoLogDeIngestao).Select(m => (Mensagem: m, Id: IdDoEvento.Ler(m.Valor))).ToList();
        var vistos = await deduplicacao.Vistos(eventos.Select(e => e.Id).OfType<string>().Distinct(StringComparer.Ordinal).ToList(), cancelamento).ConfigureAwait(false);
        var noLote = new HashSet<string>(StringComparer.Ordinal);
        var novos = eventos.Where(e => e.Id is null || (!vistos.Contains(e.Id) && noLote.Add(e.Id))).ToList();
        var repetidos = eventos.Count - novos.Count;

        var linhas = respostas.Processar(novos.Select(e => e.Mensagem).Where(m => m.Topico == kafka.TopicoDeRespostas));
        await gravador.Inserir("validacoes", linhas.Validacoes, cancelamento).ConfigureAwait(false);
        await gravador.Inserir("erros_validacao", linhas.Erros, cancelamento).ConfigureAwait(false);

        // Depois das páginas do mesmo lote, para achar a primeira página já gravada (UC04).
        var entrePaginas = await paginacoes.Processar(novos.Select(e => e.Mensagem).Where(m => m.Topico == kafka.TopicoDePaginacoes), cancelamento).ConfigureAwait(false);
        await gravador.Inserir("validacoes", entrePaginas.Validacoes, cancelamento).ConfigureAwait(false);
        await gravador.Inserir("erros_validacao", entrePaginas.Erros, cancelamento).ConfigureAwait(false);

        var amostras = new List<JsonObject>();
        var interacoes = new List<JsonObject>();
        foreach (var candidata in linhas.Candidatas)
        {
            if (await cota.Reservar(candidata.Erro.Chave("amostra"), _amostras.PorErro, cancelamento).ConfigureAwait(false))
            {
                amostras.Add(candidata.Amostra);
            }

            if (await cota.Reservar(candidata.Erro.Chave("xfapi"), _amostras.InteracoesPorErro, cancelamento).ConfigureAwait(false))
            {
                interacoes.Add(candidata.Interacao);
            }
        }

        await gravador.Inserir("amostras", amostras, cancelamento).ConfigureAwait(false);
        await gravador.Inserir("xfapi_por_erro", interacoes, cancelamento).ConfigureAwait(false);
        await gravador.Inserir("log_ingestao", registros, cancelamento).ConfigureAwait(false);
        await deduplicacao.Marcar(novos.Select(e => e.Id).OfType<string>().ToList(), cancelamento).ConfigureAwait(false);
        metricas.ContarRepetidos(repetidos);
        return new ResumoDaGravacao(
            linhas.Validacoes.Count,
            linhas.Erros.Count + entrePaginas.Erros.Count,
            linhas.Malformados + entrePaginas.Malformados,
            repetidos,
            amostras.Count,
            interacoes.Count,
            registros.Count);
    }

    /// <summary>O registro já vem no formato da tabela <c>log_ingestao</c>; um que não dá para ler é pulado.</summary>
    private static JsonObject? Registro(byte[] valor)
    {
        try
        {
            return JsonNode.Parse(valor) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
