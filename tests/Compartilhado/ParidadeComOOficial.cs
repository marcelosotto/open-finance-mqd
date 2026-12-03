using System.Text.Json;
using Mqd.Dominio.Regua;
using Mqd.Dominio.Validacao;
using Mqd.Regua.Geracao;
using Mqd.Regua.Paridade;
using Mqd.Validacao;

namespace Mqd.Testes;

/// <summary>Um caso em que o Validador MQD e o cliente oficial não deram o mesmo veredito, campo ou tipo.</summary>
internal sealed record DivergenciaDeParidade(string Id, string Endpoint, string Mutacao, IReadOnlySet<string> Oficial, IReadOnlySet<string> Mqd)
{
    public override string ToString() =>
        $"{Id} {Endpoint} [{Mutacao}] oficial: {{{string.Join("; ", Oficial.Order(StringComparer.Ordinal))}}} mqd: {{{string.Join("; ", Mqd.Order(StringComparer.Ordinal))}}}";
}

/// <summary>
/// O teste de paridade (RNF05, spec 011): cada caso do corpus no Validador MQD, comparado com o resultado gravado do
/// cliente oficial. Os dois lados viram o conjunto <c>campo|tipo</c> da origem <c>schema</c>; o veredito é o
/// conjunto vazio ou não.
/// </summary>
internal static class ParidadeComOOficial
{
    public static CorpusDeParidade Corpus { get; } = CorpusDeParidade.Ler(File.ReadAllText(Repositorio.Caminho("tests", "Paridade", "corpus.json")));

    public static ResultadoDoOficial Resultado { get; } = ResultadoDoOficial.Ler(File.ReadAllText(Repositorio.Caminho("tests", "Paridade", "resultado-do-oficial.json")));

    /// <summary>Compara todos os casos e devolve as divergências, na ordem do corpus.</summary>
    public static IReadOnlyList<DivergenciaDeParidade> Comparar()
    {
        var regua = FormatoDaRegua.Embutida();
        var validador = new ValidadorDeSchema();
        var oficial = Resultado.Casos.ToDictionary(c => c.Id, StringComparer.Ordinal);
        var divergencias = new List<DivergenciaDeParidade>();
        foreach (var caso in Corpus.Casos)
        {
            var baseDoCaso = Corpus.Bases[caso.Base];
            var schema = regua.Buscar(new EndpointTemplate(baseDoCaso.Endpoint), baseDoCaso.VersaoApi)
                ?? throw new InvalidOperationException($"Sem schema na régua para {baseDoCaso.Endpoint} {baseDoCaso.VersaoApi}.");
            using var documento = JsonDocument.Parse(Corpus.Corpo(caso).ToJsonString());
            var mqd = validador.Validar(documento.RootElement, schema)
                .Select(f => $"{CaminhoNormalizado.Campo(f)}|{f.TipoOficial}")
                .ToHashSet(StringComparer.Ordinal);
            var esperado = oficial[caso.Id].Erros.Select(e => $"{e.Campo}|{TraducaoDoOficial.Tipo(e.Descricao)}").ToHashSet(StringComparer.Ordinal);
            if (!mqd.SetEquals(esperado))
            {
                var mutacao = caso.Mutacao is { } m ? $"{m.Operacao} {m.Ponteiro}{(m.Valor is null ? "" : " = " + Curto(m.Valor.ToJsonString()))}" : "base";
                divergencias.Add(new DivergenciaDeParidade(caso.Id, baseDoCaso.Endpoint, mutacao, esperado, mqd));
            }
        }

        return divergencias;
    }

    private static string Curto(string texto) => texto.Length <= 40 ? texto : $"{texto[..20]}…({texto.Length})";
}
