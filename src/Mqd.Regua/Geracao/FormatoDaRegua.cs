using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mqd.Dominio.Regua;

namespace Mqd.Regua.Geracao;

/// <summary>Arquivo da régua embutida (specs/001-fundacao-e-regua/contracts/regua.schema.json).</summary>
public static class FormatoDaRegua
{
    public const string NomeDoRecurso = "regua.json";

    private static readonly JsonSerializerOptions Indentado = new()
    {
        WriteIndented = true,
        IndentSize = 2,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Texto do arquivo, com fim de linha LF e quebra no final.</summary>
    public static string Escrever(Dominio.Regua.Regua regua)
    {
        ArgumentNullException.ThrowIfNull(regua);
        var raiz = new JsonObject
        {
            ["formato"] = 1,
            ["reguaId"] = regua.ReguaId,
            ["repositorio"] = regua.Repositorio,
            ["commitDasSpecs"] = regua.CommitDasSpecs,
            ["versaoClienteOficial"] = regua.VersaoClienteOficial,
            ["avisos"] = new JsonArray(regua.Avisos.Select(a => (JsonNode)new JsonObject
            {
                ["api"] = a.Api,
                ["endpoint"] = a.Endpoint,
                ["campo"] = a.Campo,
                ["palavraChave"] = a.PalavraChave,
                ["motivo"] = a.Motivo,
            }).ToArray()),
            ["schemas"] = new JsonArray(regua.Schemas.Select(s => (JsonNode)new JsonObject
            {
                ["api"] = s.Api,
                ["family"] = s.Family,
                ["endpoint"] = s.Endpoint.Valor,
                ["versaoApi"] = s.VersaoApi,
                ["versaoSpec"] = s.VersaoSpec,
                ["schemaHash"] = s.SchemaHash,
                ["noEscopoOficial"] = s.NoEscopoOficial,
                ["schema"] = JsonNode.Parse(s.Schema.GetRawText()),
            }).ToArray()),
        };
        return raiz.ToJsonString(Indentado).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    public static Dominio.Regua.Regua Ler(string json)
    {
        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        var avisos = raiz.GetProperty("avisos").EnumerateArray().Select(a => new AvisoDeConversao(
            a.GetProperty("api").GetString()!,
            a.GetProperty("endpoint").GetString()!,
            a.GetProperty("campo").GetString()!,
            a.GetProperty("palavraChave").GetString()!,
            a.GetProperty("motivo").GetString()!)).ToList();
        var schemas = raiz.GetProperty("schemas").EnumerateArray().Select(s => new SchemaDeEndpoint(
            s.GetProperty("api").GetString()!,
            s.GetProperty("family").GetString()!,
            new EndpointTemplate(s.GetProperty("endpoint").GetString()!),
            s.GetProperty("versaoApi").GetString()!,
            s.GetProperty("versaoSpec").GetString()!,
            s.GetProperty("schemaHash").GetString()!,
            s.GetProperty("noEscopoOficial").GetBoolean(),
            s.GetProperty("schema").Clone())).ToList();
        return new Dominio.Regua.Regua(
            raiz.GetProperty("reguaId").GetString()!,
            raiz.GetProperty("repositorio").GetString()!,
            raiz.GetProperty("commitDasSpecs").GetString()!,
            raiz.GetProperty("versaoClienteOficial").GetString()!,
            avisos,
            schemas);
    }

    /// <summary>A régua embutida no pacote: a régua ativa até a spec 007.</summary>
    public static Dominio.Regua.Regua Embutida()
    {
        using var recurso = typeof(FormatoDaRegua).Assembly.GetManifestResourceStream(NomeDoRecurso)
            ?? throw new InvalidOperationException("Régua embutida ausente: rode 'regua gerar'.");
        using var leitor = new StreamReader(recurso, Encoding.UTF8);
        return Ler(leitor.ReadToEnd());
    }
}
