using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.OpenApi;
using Microsoft.OpenApi.Reader;
using Mqd.Regua.Conversao;

namespace Mqd.Regua.Leitura;

/// <summary>Uma operação <c>GET</c> com resposta 2xx <c>application/json</c> de uma spec.</summary>
/// <param name="Api">Identificador da spec no travamento.</param>
/// <param name="Endpoint">Prefixo do servidor + caminho (RN23).</param>
/// <param name="VersaoApi">Versão maior da URL.</param>
/// <param name="VersaoSpec"><c>info.version</c>.</param>
/// <param name="SchemasDosComponentes"><c>components.schemas</c> da spec.</param>
/// <param name="SchemaDaResposta">Schema OpenAPI da resposta.</param>
internal sealed record OperacaoLida(
    string Api,
    string Endpoint,
    string VersaoApi,
    string VersaoSpec,
    JsonObject? SchemasDosComponentes,
    JsonNode SchemaDaResposta);

/// <summary>Lê uma spec OpenAPI em YAML com Microsoft.OpenApi e devolve as operações da régua (research R2).</summary>
internal static partial class LeitorDeSpecs
{
    public static IReadOnlyList<OperacaoLida> Ler(string api, string nomeDoArquivo, string yaml)
    {
        var documento = LerDocumento(yaml, nomeDoArquivo);
        var servidor = documento["servers"]?[0]?["url"]?.GetValue<string>()
            ?? throw new ConversaoInvalidaException($"{nomeDoArquivo}: spec sem servers.");
        var prefixo = PadraoDoServidor().Match(servidor);
        if (!prefixo.Success)
        {
            throw new ConversaoInvalidaException($"{nomeDoArquivo}: servidor fora do padrão '{servidor}'.");
        }

        var versaoSpec = documento["info"]?["version"]?.GetValue<string>()
            ?? throw new ConversaoInvalidaException($"{nomeDoArquivo}: spec sem info.version.");
        var componentes = documento["components"]?["schemas"] as JsonObject;
        var respostas = documento["components"]?["responses"] as JsonObject;

        var operacoes = new List<OperacaoLida>();
        foreach (var (caminho, item) in documento["paths"]?.AsObject() ?? [])
        {
            if (item?["get"]?["responses"] is not JsonObject codigos)
            {
                continue;
            }

            var schema = codigos
                .Where(par => par.Key.StartsWith('2'))
                .OrderBy(par => par.Key, StringComparer.Ordinal)
                .Select(par => Resolver(par.Value, respostas)?["content"]?["application/json"]?["schema"])
                .FirstOrDefault(s => s is not null);
            if (schema is not null)
            {
                operacoes.Add(new OperacaoLida(api, prefixo.Groups[1].Value + caminho, prefixo.Groups[2].Value, versaoSpec, componentes, schema));
            }
        }

        return operacoes;
    }

    /// <summary>Motivo quando o motor de validação não compila o pattern; nulo quando compila (research R3).</summary>
    public static string? ErroDoPattern(string pattern)
    {
        try
        {
            Json.Schema.JsonSchema.FromText(new JsonObject { ["pattern"] = pattern }.ToJsonString());
            return null;
        }
        catch (Exception erro) when (erro is ArgumentException or RegexParseException or Json.Schema.JsonSchemaException or System.Text.Json.JsonException)
        {
            return erro.Message;
        }
    }

    private static JsonNode? Resolver(JsonNode? resposta, JsonObject? respostas)
    {
        var referencia = resposta?["$ref"]?.GetValue<string>();
        const string Prefixo = "#/components/responses/";
        return referencia is not null && referencia.StartsWith(Prefixo, StringComparison.Ordinal)
            ? respostas?[referencia[Prefixo.Length..]]
            : resposta;
    }

    private static JsonObject LerDocumento(string yaml, string nomeDoArquivo)
    {
        var configuracao = new OpenApiReaderSettings();
        configuracao.AddYamlReader();
        var resultado = OpenApiDocument.Parse(yaml, "yaml", configuracao);
        var documento = resultado.Document
            ?? throw new ConversaoInvalidaException($"{nomeDoArquivo}: spec ilegível.");
        var json = documento.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_0).GetAwaiter().GetResult();
        return JsonNode.Parse(json)!.AsObject();
    }

    [GeneratedRegex(@"^https?://[^/]+(/open-banking/[a-z0-9-]+/(v\d+))/?$")]
    private static partial Regex PadraoDoServidor();
}
