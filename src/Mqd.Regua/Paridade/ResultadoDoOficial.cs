using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mqd.Regua.Paridade;

/// <summary>Um erro como o cliente oficial relata: o campo e a descrição do gojsonschema, sem tradução.</summary>
public sealed record ErroDoOficial(string Campo, string Descricao);

/// <summary>O veredito do cliente oficial para um caso do corpus.</summary>
public sealed record ResultadoDoCaso(string Id, bool Valido, IReadOnlyList<ErroDoOficial> Erros);

/// <summary>
/// Os vereditos do cliente oficial fixado para o corpus, lidos dos relatórios que ele envia ao servidor central
/// (research R3 da spec 011). O arquivo fica versionado e é o esperado do teste de paridade.
/// </summary>
public sealed record ResultadoDoOficial(string ClienteOficial, string CommitDoCliente, string ReguaId, IReadOnlyList<ResultadoDoCaso> Casos)
{
    public const int Formato = 1;

    private static readonly JsonSerializerOptions Compacto = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly Comparer<(string Campo, string Descricao)> Ordem = Comparer<(string Campo, string Descricao)>.Create((a, b) =>
        string.CompareOrdinal(a.Campo, b.Campo) is var c and not 0 ? c : string.CompareOrdinal(a.Descricao, b.Descricao));

    /// <summary>
    /// Junta os relatórios: cada <c>x-fapi-interaction-id</c> de uma <c>XFapiList</c> marca o caso como inválido,
    /// com o campo e a descrição. Os relatórios precisam somar exatamente as respostas do corpus.
    /// </summary>
    /// <exception cref="InvalidDataException">Os relatórios não fecham com o corpus.</exception>
    public static ResultadoDoOficial Consolidar(CorpusDeParidade corpus, IEnumerable<string> relatorios, string clienteOficial, string commitDoCliente)
    {
        ArgumentNullException.ThrowIfNull(corpus);
        ArgumentNullException.ThrowIfNull(relatorios);
        var porFapi = corpus.Casos.ToDictionary(c => c.FapiInteractionId, c => c.Id, StringComparer.Ordinal);
        var erros = corpus.Casos.ToDictionary(c => c.Id, _ => new SortedSet<(string Campo, string Descricao)>(Ordem), StringComparer.Ordinal);
        var recebidas = 0;
        foreach (var relatorio in relatorios)
        {
            foreach (var servidor in JsonNode.Parse(relatorio)!["ServerSummary"]?.AsArray() ?? [])
            {
                foreach (var endpoint in servidor!["EndpointSummary"]?.AsArray() ?? [])
                {
                    recebidas += endpoint!["TotalRequests"]!.GetValue<int>();
                    foreach (var campo in endpoint["Detail"]?.AsArray() ?? [])
                    {
                        foreach (var detalhe in campo!["Details"]?.AsArray() ?? [])
                        {
                            foreach (var fapi in detalhe!["XFapiList"]?.AsArray() ?? [])
                            {
                                var id = porFapi.TryGetValue(fapi!.GetValue<string>(), out var caso)
                                    ? caso
                                    : throw new InvalidDataException($"x-fapi-interaction-id fora do corpus: {fapi}.");
                                erros[id].Add((campo["Field"]!.GetValue<string>(), detalhe["ErrorType"]!.GetValue<string>()));
                            }
                        }
                    }
                }
            }
        }

        if (recebidas != corpus.Casos.Count)
        {
            throw new InvalidDataException($"Os relatórios somam {recebidas} respostas, e o corpus tem {corpus.Casos.Count}.");
        }

        var casos = corpus.Casos.Select(c => new ResultadoDoCaso(c.Id, erros[c.Id].Count == 0, [.. erros[c.Id].Select(e => new ErroDoOficial(e.Campo, e.Descricao))])).ToList();
        return new ResultadoDoOficial(clienteOficial, commitDoCliente, corpus.ReguaId, casos);
    }

    /// <summary>O resultado em JSON, com um caso por linha.</summary>
    public string Escrever()
    {
        var texto = new StringBuilder();
        texto.Append("{\n  \"formato\": ").Append(Formato)
            .Append(",\n  \"clienteOficial\": ").Append(JsonSerializer.Serialize(ClienteOficial))
            .Append(",\n  \"commitDoCliente\": ").Append(JsonSerializer.Serialize(CommitDoCliente))
            .Append(",\n  \"reguaId\": ").Append(JsonSerializer.Serialize(ReguaId))
            .Append(",\n  \"casos\": [\n");
        texto.AppendJoin(",\n", Casos.Select(c => "    " + new JsonObject
        {
            ["id"] = c.Id,
            ["resultado"] = c.Valido ? "valid" : "invalid",
            ["erros"] = new JsonArray([.. c.Erros.Select(e => (JsonNode)new JsonArray(e.Campo, e.Descricao))]),
        }.ToJsonString(Compacto)));
        return texto.Append("\n  ]\n}\n").ToString();
    }

    /// <summary>Lê o resultado gravado por <see cref="Escrever"/>.</summary>
    /// <exception cref="InvalidDataException">Formato desconhecido.</exception>
    public static ResultadoDoOficial Ler(string json)
    {
        var raiz = JsonNode.Parse(json)!.AsObject();
        if (raiz["formato"]?.GetValue<int>() != Formato)
        {
            throw new InvalidDataException($"Formato do resultado do cliente oficial diferente de {Formato}.");
        }

        var casos = raiz["casos"]!.AsArray().Select(c => new ResultadoDoCaso(
            c!["id"]!.GetValue<string>(),
            c["resultado"]!.GetValue<string>() == "valid",
            [.. c["erros"]!.AsArray().Select(e => new ErroDoOficial(e![0]!.GetValue<string>(), e[1]!.GetValue<string>()))])).ToList();
        return new ResultadoDoOficial(raiz["clienteOficial"]!.GetValue<string>(), raiz["commitDoCliente"]!.GetValue<string>(), raiz["reguaId"]!.GetValue<string>(), casos);
    }
}
