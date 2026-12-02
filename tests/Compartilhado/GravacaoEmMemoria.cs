using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Time.Testing;
using Mqd.Regua.Geracao;
using Mqd.Servico;
using Mqd.Servico.Armazenamento;
using Mqd.Servico.Estado;
using Mqd.Servico.Ingestao;
using Mqd.Validacao;

namespace Mqd.Testes;

/// <summary>As linhas gravadas por tabela, como o ClickHouse receberia, e uma falha opcional numa tabela.</summary>
internal sealed class GravadorEmMemoria : IGravadorDeLinhas, ILeituraDaPrimeiraPagina
{
    private readonly Lock _trava = new();

    public Dictionary<string, List<JsonObject>> Tabelas { get; } = new(StringComparer.Ordinal);

    public string? FalharEm { get; set; }

    public List<JsonObject> Linhas(string tabela)
    {
        lock (_trava)
        {
            return Tabelas.TryGetValue(tabela, out var linhas) ? [.. linhas] : [];
        }
    }

    public Task Inserir(string tabela, IReadOnlyCollection<JsonObject> linhas, CancellationToken cancelamento)
    {
        if (tabela == FalharEm)
        {
            throw new HttpRequestException("ClickHouse fora do ar");
        }

        lock (_trava)
        {
            if (!Tabelas.TryGetValue(tabela, out var existentes))
            {
                Tabelas[tabela] = existentes = [];
            }

            existentes.AddRange(linhas);
        }

        return Task.CompletedTask;
    }

    public Task<JsonObject?> Ler(string traceId, CancellationToken cancelamento) =>
        Task.FromResult(Linhas("validacoes").LastOrDefault(l => l["trace_id"]!.GetValue<string>() == traceId)?.DeepClone().AsObject());
}

/// <summary>Uma instância do worker sem Kafka: a gravação do lote com estado e gravador compartilháveis.</summary>
internal static class InstanciaDoWorker
{
    public static readonly Mqd.Dominio.Regua.Regua Regua = FormatoDaRegua.Embutida();

    public static GravacaoDoLote Criar(EstadoEmMemoria estado, GravadorEmMemoria gravador, MetricasDoWorker metricas, int amostrasPorErro = 5, IDeduplicacao? deduplicacao = null, ICotaPorHora? cota = null)
    {
        var tempo = new FakeTimeProvider(new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero));
        var opcoes = new OpcoesDoMqd { AmostrasPorErro = amostrasPorErro };
        var respostas = new ProcessadorDeLote(Regua, Regua.CommitDasSpecs, new ValidadorDeResposta(Regua, ConfiguracaoDaValidacao.Padrao, tempo), opcoes, tempo);
        var paginacoes = new ProcessadorDePaginacoes(Regua, gravador, tempo);
        return new GravacaoDoLote(opcoes, respostas, paginacoes, deduplicacao ?? estado, cota ?? estado, gravador, metricas);
    }

    public static MensagemDoLog Mensagem(JsonNode evento, string topico = "mqd.resposta.capturada", long offset = 1) =>
        new(topico, 0, offset, Encoding.UTF8.GetBytes(evento.ToJsonString()));
}
