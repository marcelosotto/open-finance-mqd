using System.Text.Json.Nodes;
using Mqd.Regua.Exemplos;
using Mqd.Regua.Leitura;
using Mqd.Regua.Travamento;

namespace Mqd.Testes;

/// <summary>Corpos válidos montados dos <c>example</c> das specs fixadas, como no teste da régua da spec 001.</summary>
internal static class ExemplosDaRegua
{
    private static readonly Lazy<Dictionary<string, JsonNode>> Todos = new(Montar);

    /// <summary>Uma cópia do exemplo válido do endpoint na versão.</summary>
    public static JsonNode De(string endpoint, string versao = "v2") =>
        Todos.Value.TryGetValue($"{endpoint}|{versao}", out var exemplo)
            ? exemplo.DeepClone()
            : throw new InvalidOperationException($"Sem exemplo para {endpoint} {versao}.");

    private static Dictionary<string, JsonNode> Montar()
    {
        var pasta = Repositorio.PastaDasSpecs();
        var exemplos = new Dictionary<string, JsonNode>(StringComparer.Ordinal);
        foreach (var contrato in TravaDasSpecs.Ler(Repositorio.Caminho("specs.lock.json")).Contratos)
        {
            foreach (var o in LeitorDeSpecs.Ler(contrato.Id, contrato.CaminhoLocal, File.ReadAllText(Path.Combine(pasta, contrato.CaminhoLocal))))
            {
                if (MontadorDeExemplo.Montar(o.SchemasDosComponentes, o.SchemaDaResposta, out _) is { } exemplo)
                {
                    exemplos[$"{o.Endpoint}|{o.VersaoApi}"] = exemplo;
                }
            }
        }

        return exemplos;
    }
}
