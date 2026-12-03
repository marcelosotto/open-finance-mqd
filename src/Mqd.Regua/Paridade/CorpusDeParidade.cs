using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mqd.Regua.Paridade;

/// <summary>
/// Uma mudança no corpo base: remover o nó do ponteiro, definir o valor nele ou alongar o texto dele repetindo o
/// último caractere <c>Valor</c> vezes (assim o corpus não grava textos longos por extenso).
/// </summary>
public sealed record Mutacao(string Operacao, string Ponteiro, JsonNode? Valor)
{
    public const string Remover = "remover";
    public const string Definir = "definir";
    public const string Alongar = "alongar";

    /// <summary>Quantos caracteres a mutação de alongar acrescenta.</summary>
    public const int Alongamento = 5000;
}

/// <summary>Uma resposta válida de um endpoint, montada dos <c>example</c> das specs.</summary>
public sealed record BaseDoCorpus(string Endpoint, string VersaoApi, JsonNode Corpo);

/// <summary>Um caso do corpus: a base e, fora o caso da própria base, uma mutação.</summary>
public sealed record CasoDoCorpus(string Id, int Base, Mutacao? Mutacao)
{
    /// <summary>O <c>x-fapi-interaction-id</c> do caso, um UUID estável derivado do id.</summary>
    public string FapiInteractionId
    {
        get
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"paridade|{Id}"));
            hash[6] = (byte)((hash[6] & 0x0F) | 0x40);
            hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
            return new Guid(hash.AsSpan(0, 16), bigEndian: true).ToString();
        }
    }
}

/// <summary>
/// O corpus de paridade (RNF05, research R2 da spec 011): as bases válidas e as mutações cegas, que não olham o
/// schema. O veredito de cada caso vem do cliente oficial, não do gerador.
/// </summary>
public sealed record CorpusDeParidade(string ReguaId, string CommitDasSpecs, IReadOnlyList<BaseDoCorpus> Bases, IReadOnlyList<CasoDoCorpus> Casos)
{
    public const int Formato = 1;

    /// <summary>Nome do campo que as mutações acrescentam nos objetos.</summary>
    public const string CampoExtra = "campoExtraDaParidade";

    private static readonly JsonSerializerOptions Compacto = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Monta o corpus: para cada base, o caso da base e as mutações de cada nó, na ordem do corpo.</summary>
    public static CorpusDeParidade Gerar(string reguaId, string commitDasSpecs, IEnumerable<BaseDoCorpus> bases)
    {
        ArgumentNullException.ThrowIfNull(bases);
        var ordenadas = bases.OrderBy(b => b.Endpoint, StringComparer.Ordinal).ThenBy(b => b.VersaoApi, StringComparer.Ordinal).ToList();
        var casos = new List<CasoDoCorpus>();
        for (var i = 0; i < ordenadas.Count; i++)
        {
            var mutacoes = new List<Mutacao?> { null };
            Mutar(ordenadas[i].Corpo, "", mutacoes);
            foreach (var mutacao in mutacoes)
            {
                casos.Add(new CasoDoCorpus((casos.Count + 1).ToString("D5", CultureInfo.InvariantCulture), i, mutacao));
            }
        }

        return new CorpusDeParidade(reguaId, commitDasSpecs, ordenadas, casos);
    }

    /// <summary>O corpo do caso: uma cópia da base com a mutação aplicada.</summary>
    public JsonNode Corpo(CasoDoCorpus caso)
    {
        ArgumentNullException.ThrowIfNull(caso);
        var corpo = Bases[caso.Base].Corpo.DeepClone();
        if (caso.Mutacao is { } mutacao)
        {
            Aplicar(corpo, mutacao);
        }

        return corpo;
    }

    /// <summary>O corpus em JSON, com um caso por linha para a revisão da diferença.</summary>
    public string Escrever()
    {
        var texto = new StringBuilder();
        texto.Append("{\n  \"formato\": ").Append(Formato)
            .Append(",\n  \"reguaId\": ").Append(JsonSerializer.Serialize(ReguaId))
            .Append(",\n  \"commitDasSpecs\": ").Append(JsonSerializer.Serialize(CommitDasSpecs))
            .Append(",\n  \"bases\": [\n");
        texto.AppendJoin(",\n", Bases.Select(b => "    " + new JsonObject { ["endpoint"] = b.Endpoint, ["versaoApi"] = b.VersaoApi, ["corpo"] = b.Corpo.DeepClone() }.ToJsonString(Compacto)));
        texto.Append("\n  ],\n  \"casos\": [\n");
        texto.AppendJoin(",\n", Casos.Select(c => "    " + EscreverCaso(c).ToJsonString(Compacto)));
        return texto.Append("\n  ]\n}\n").ToString();
    }

    /// <summary>Lê o corpus gravado por <see cref="Escrever"/>.</summary>
    /// <exception cref="InvalidDataException">Formato desconhecido.</exception>
    public static CorpusDeParidade Ler(string json)
    {
        var raiz = JsonNode.Parse(json)!.AsObject();
        if (raiz["formato"]?.GetValue<int>() != Formato)
        {
            throw new InvalidDataException($"Formato do corpus de paridade diferente de {Formato}.");
        }

        var bases = raiz["bases"]!.AsArray().Select(b => new BaseDoCorpus(b!["endpoint"]!.GetValue<string>(), b["versaoApi"]!.GetValue<string>(), b["corpo"]!.DeepClone())).ToList();
        var casos = raiz["casos"]!.AsArray().Select(c => new CasoDoCorpus(
            c!["id"]!.GetValue<string>(),
            c["base"]!.GetValue<int>(),
            c["operacao"] is { } operacao ? new Mutacao(operacao.GetValue<string>(), c["ponteiro"]!.GetValue<string>(), c["valor"]?.DeepClone()) : null)).ToList();
        return new CorpusDeParidade(raiz["reguaId"]!.GetValue<string>(), raiz["commitDasSpecs"]!.GetValue<string>(), bases, casos);
    }

    private static JsonObject EscreverCaso(CasoDoCorpus caso)
    {
        var objeto = new JsonObject { ["id"] = caso.Id, ["base"] = caso.Base };
        if (caso.Mutacao is { } mutacao)
        {
            objeto["operacao"] = mutacao.Operacao;
            objeto["ponteiro"] = mutacao.Ponteiro;
            if (mutacao.Operacao != Mutacao.Remover)
            {
                objeto["valor"] = mutacao.Valor?.DeepClone();
            }
        }

        return objeto;
    }

    /// <summary>
    /// As mutações cegas de um nó: objetos perdem cada campo e ganham um campo extra; listas ficam vazias, viram
    /// objeto e têm o primeiro item mutado; textos, números e booleanos trocam de tipo e de valor.
    /// </summary>
    private static void Mutar(JsonNode? no, string ponteiro, List<Mutacao?> mutacoes)
    {
        switch (no)
        {
            case JsonObject objeto:
                foreach (var (nome, filho) in objeto)
                {
                    var caminho = $"{ponteiro}/{Escapar(nome)}";
                    mutacoes.Add(new Mutacao(Mutacao.Remover, caminho, null));
                    Mutar(filho, caminho, mutacoes);
                }

                mutacoes.Add(new Mutacao(Mutacao.Definir, $"{ponteiro}/{CampoExtra}", "x"));
                break;
            case JsonArray lista:
                mutacoes.Add(new Mutacao(Mutacao.Definir, ponteiro, new JsonArray()));
                mutacoes.Add(new Mutacao(Mutacao.Definir, ponteiro, new JsonObject()));
                if (lista.Count > 0)
                {
                    Mutar(lista[0], $"{ponteiro}/0", mutacoes);
                }

                break;
            case JsonValue valor when valor.GetValueKind() == JsonValueKind.String:
                mutacoes.Add(new Mutacao(Mutacao.Definir, ponteiro, 10));
                mutacoes.Add(new Mutacao(Mutacao.Definir, ponteiro, ""));
                mutacoes.Add(new Mutacao(Mutacao.Definir, ponteiro, "§"));
                mutacoes.Add(new Mutacao(Mutacao.Alongar, ponteiro, Mutacao.Alongamento));
                break;
            case JsonValue valor when valor.GetValueKind() == JsonValueKind.Number:
                mutacoes.Add(new Mutacao(Mutacao.Definir, ponteiro, valor.ToJsonString()));
                mutacoes.Add(new Mutacao(Mutacao.Definir, ponteiro, 1.5));
                mutacoes.Add(new Mutacao(Mutacao.Definir, ponteiro, -1));
                mutacoes.Add(new Mutacao(Mutacao.Definir, ponteiro, 1_000_000_000_000));
                break;
            case JsonValue valor when valor.GetValueKind() is JsonValueKind.True or JsonValueKind.False:
                mutacoes.Add(new Mutacao(Mutacao.Definir, ponteiro, valor.ToJsonString()));
                break;
        }
    }

    private static void Aplicar(JsonNode corpo, Mutacao mutacao)
    {
        var segmentos = mutacao.Ponteiro.Split('/').Skip(1).Select(s => s.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal)).ToList();
        if (segmentos.Count == 0)
        {
            throw new InvalidDataException("A mutação não pode trocar a raiz do corpo.");
        }

        var pai = segmentos.SkipLast(1).Aggregate(corpo, (no, s) => no is JsonArray lista ? lista[int.Parse(s, CultureInfo.InvariantCulture)]! : no[s]!);
        var ultimo = segmentos[^1];
        switch (pai, mutacao.Operacao)
        {
            case (JsonObject objeto, Mutacao.Remover):
                objeto.Remove(ultimo);
                break;
            case (JsonObject objeto, Mutacao.Definir):
                objeto[ultimo] = mutacao.Valor?.DeepClone();
                break;
            case (JsonArray lista, Mutacao.Definir):
                lista[int.Parse(ultimo, CultureInfo.InvariantCulture)] = mutacao.Valor?.DeepClone();
                break;
            case (JsonObject objeto, Mutacao.Alongar) when objeto[ultimo] is JsonValue texto && texto.GetValueKind() == JsonValueKind.String:
                objeto[ultimo] = Alongado(texto.GetValue<string>(), mutacao);
                break;
            case (JsonArray lista, Mutacao.Alongar) when lista[int.Parse(ultimo, CultureInfo.InvariantCulture)] is JsonValue texto && texto.GetValueKind() == JsonValueKind.String:
                lista[int.Parse(ultimo, CultureInfo.InvariantCulture)] = Alongado(texto.GetValue<string>(), mutacao);
                break;
            default:
                throw new InvalidDataException($"Mutação '{mutacao.Operacao}' sem efeito em {mutacao.Ponteiro}.");
        }
    }

    private static string Alongado(string atual, Mutacao mutacao) => atual + new string(atual.Length > 0 ? atual[^1] : 'A', mutacao.Valor!.GetValue<int>());

    private static string Escapar(string nome) => nome.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
}
