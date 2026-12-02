using System.Text.Json.Nodes;
using Mqd.Servico.Ingestao;

namespace Mqd.Servico.Armazenamento;

/// <summary>A linha da primeira página de uma paginação no ClickHouse (UC04).</summary>
public sealed class LeituraDaPrimeiraPagina(ClienteClickHouse clickHouse) : ILeituraDaPrimeiraPagina
{
    public async Task<JsonObject?> Ler(string traceId, CancellationToken cancelamento)
    {
        var linhas = await clickHouse.Consultar(
            $"SELECT * FROM {clickHouse.Banco}.validacoes FINAL WHERE trace_id = {{id:String}} AND role = 'CLIENT' LIMIT 1",
            new Dictionary<string, string> { ["id"] = traceId },
            cancelamento).ConfigureAwait(false);
        return linhas.Count > 0 ? linhas[0] : null;
    }
}
