using System.Globalization;
using Mqd.Dominio.Validacao;

namespace Mqd.Dominio.Regras;

/// <summary>O resumo de uma página no evento <c>paginacao.concluida</c>.</summary>
public sealed record PaginaResumida(int Page, string FapiInteractionId, int Records, int? TotalRecordsDeclared, int? TotalPagesDeclared, IReadOnlyList<string> RecordIds);

/// <summary>O evento <c>paginacao.concluida</c>: uma consulta paginada que chegou ao fim (contrato de entrada).</summary>
public sealed record PaginacaoConcluida(string CorrelationId, string ServerOrgId, string Endpoint, string ApiVersion, string Family, string FirstFapiInteractionId, IReadOnlyList<PaginaResumida> Pages);

/// <summary>
/// UC04: as regras que só aparecem na consulta inteira, de origem <c>business</c> (ADR-005). Os erros ficam no
/// <c>trace_id</c> da primeira página (RN37).
/// </summary>
public static class RegrasEntrePaginas
{
    public const string TotalDivergente = "total_records_divergente";
    public const string IdRepetido = "transaction_id_repetido";

    public static IReadOnlyList<ErroDeQualidade> Avaliar(PaginacaoConcluida paginacao)
    {
        ArgumentNullException.ThrowIfNull(paginacao);
        var erros = new List<ErroDeQualidade>();
        var paginas = paginacao.Pages.OrderBy(p => p.Page).ToList();

        // RN35: meta.totalRecords contra o total entregue em todas as páginas.
        var entregue = paginas.Sum(p => p.Records);
        if (paginas.Select(p => p.TotalRecordsDeclared).FirstOrDefault(t => t is not null) is { } declarado && declarado != entregue)
        {
            erros.Add(new ErroDeQualidade(
                OrigemDaRegra.Business, "meta.totalRecords", TotalDivergente, "totalRecords", 1, "/meta/totalRecords",
                declarado.ToString(CultureInfo.InvariantCulture), entregue.ToString(CultureInfo.InvariantCulture)));
        }

        // RN36: cada página a mais com o mesmo id conta uma ocorrência.
        var repetidos = paginas
            .SelectMany(p => p.RecordIds.Distinct(StringComparer.Ordinal).Select(id => (Id: id, p.Page)))
            .GroupBy(r => r.Id, StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .ToList();
        if (repetidos.Count > 0)
        {
            var primeiro = repetidos[0];
            erros.Add(new ErroDeQualidade(
                OrigemDaRegra.Business, "data.transactionId", IdRepetido, "unico", repetidos.Sum(g => g.Count() - 1),
                $"page:{string.Join(',', primeiro.Select(r => r.Page))}", primeiro.Key, "único na consulta"));
        }

        return erros;
    }
}
