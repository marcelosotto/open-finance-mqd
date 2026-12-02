using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mqd.Dominio.Regras;
using Mqd.Dominio.Regua;
using Mqd.Dominio.Validacao;

namespace Mqd.Servico.Ingestao;

/// <summary>A linha de <c>validacoes</c> da primeira página, para regravar com os erros entre páginas.</summary>
public interface ILeituraDaPrimeiraPagina
{
    Task<JsonObject?> Ler(string traceId, CancellationToken cancelamento);
}

/// <summary>
/// UC04: avalia cada <c>paginacao.concluida</c> com as regras entre páginas e monta os erros no trace da primeira
/// página (RN37). A linha da primeira página é regravada com <c>erros_paginacao</c> e, se era <c>valid</c>, como
/// <c>invalid</c>. Sem a linha (a primeira página ainda não foi gravada), os erros saem com a hora do evento.
/// </summary>
public sealed class ProcessadorDePaginacoes(IReguaAtiva regua, ILeituraDaPrimeiraPagina leitura, TimeProvider tempo)
{
    public async Task<LinhasDoLote> Processar(IEnumerable<MensagemDoLog> mensagens, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(mensagens);
        var validacoes = new List<JsonObject>();
        var erros = new List<JsonObject>();
        var malformados = 0;
        foreach (var mensagem in mensagens)
        {
            if (Ler(mensagem.Valor) is not { } paginacao)
            {
                malformados++;
                continue;
            }

            var encontrados = RegrasEntrePaginas.Avaliar(paginacao);
            if (encontrados.Count == 0)
            {
                continue;
            }

            var agora = tempo.GetUtcNow().UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            var primeira = await leitura.Ler(paginacao.FirstFapiInteractionId, cancelamento).ConfigureAwait(false);
            var timestamp = primeira?["timestamp"]?.GetValue<string>() ?? agora;
            var familia = Familia(paginacao);
            if (primeira is not null)
            {
                primeira["validado_em"] = agora;
                primeira["erros_paginacao"] = encontrados.Count;
                if (primeira["resultado"]?.GetValue<string>() == Codigos.De(Resultado.Valid))
                {
                    primeira["resultado"] = Codigos.De(Resultado.Invalid);
                }

                validacoes.Add(primeira);
            }

            erros.AddRange(encontrados.Select(e => new JsonObject
            {
                ["trace_id"] = paginacao.FirstFapiInteractionId,
                ["validado_em"] = agora,
                ["timestamp"] = timestamp,
                ["role"] = Codigos.De(Role.Client),
                ["contraparte"] = paginacao.ServerOrgId,
                ["familia"] = familia,
                ["endpoint"] = paginacao.Endpoint,
                ["versao_api"] = paginacao.ApiVersion,
                ["origem_regra"] = Codigos.De(e.Origem),
                ["campo"] = e.Campo,
                ["tipo_oficial"] = e.TipoOficial,
                ["palavra_chave"] = e.PalavraChave,
                ["ocorrencias"] = e.Ocorrencias,
                ["caminho_exemplo"] = e.CaminhoDeExemplo,
                ["valor_mascarado"] = e.ValorMascarado,
                ["esperado"] = e.Esperado,
            }));
        }

        return new LinhasDoLote(validacoes, erros, malformados);
    }

    private string Familia(PaginacaoConcluida paginacao) =>
        (paginacao.Endpoint.StartsWith("/open-banking/", StringComparison.Ordinal) && !paginacao.Endpoint.Contains('?', StringComparison.Ordinal)
            ? regua.Buscar(new EndpointTemplate(paginacao.Endpoint), paginacao.ApiVersion)?.Family
            : null) ?? paginacao.Family;

    /// <summary>O evento como o ingestor aceitou; nulo quando não dá para ler.</summary>
    public static PaginacaoConcluida? Ler(byte[] valor)
    {
        try
        {
            using var documento = JsonDocument.Parse(valor);
            var e = documento.RootElement;
            var paginas = e.GetProperty("pages").EnumerateArray().Select(p => new PaginaResumida(
                p.GetProperty("page").GetInt32(),
                p.GetProperty("fapiInteractionId").GetString()!,
                p.GetProperty("records").GetInt32(),
                Inteiro(p, "totalRecordsDeclared"),
                Inteiro(p, "totalPagesDeclared"),
                p.GetProperty("recordIds").EnumerateArray().Select(i => i.GetString()!).ToList())).ToList();
            return new PaginacaoConcluida(
                e.GetProperty("correlationId").GetString()!,
                e.GetProperty("serverOrgId").GetString()!,
                e.GetProperty("endpoint").GetString()!,
                e.GetProperty("apiVersion").GetString()!,
                e.GetProperty("family").GetString()!,
                e.GetProperty("firstFapiInteractionId").GetString()!,
                paginas);
        }
        catch (Exception erro) when (erro is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or NullReferenceException)
        {
            return null;
        }
    }

    private static int? Inteiro(JsonElement pagina, string campo) =>
        pagina.TryGetProperty(campo, out var valor) && valor.ValueKind == JsonValueKind.Number ? valor.GetInt32() : null;
}
