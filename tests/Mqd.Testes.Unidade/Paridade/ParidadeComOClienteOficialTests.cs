using Mqd.Ferramentas;
using Mqd.Regua.Geracao;

namespace Mqd.Testes.Unidade.Paridade;

/// <summary>
/// RNF05 e PR02 (spec 011): o corpus versionado dá, no Validador MQD, o mesmo veredito, os mesmos campos e os
/// mesmos tipos de erro que o cliente oficial fixado. O resultado do oficial é gravado por
/// <c>tools/paridade/rodar-cliente-oficial.sh</c>; o CI só roda este teste, sem Go nem o cliente oficial.
/// </summary>
[Collection(SemParalelismo.Nome)]
public class ParidadeComOClienteOficialTests
{
    private const string Regenerar = "rode 'bash tools/paridade/rodar-cliente-oficial.sh' e revise a diferença";

    [Fact]
    public void Corpus_e_resultado_sao_da_regua_embutida_e_do_cliente_fixado()
    {
        var regua = FormatoDaRegua.Embutida();
        var corpus = ParidadeComOOficial.Corpus;
        var resultado = ParidadeComOOficial.Resultado;

        Assert.True(corpus.ReguaId == regua.ReguaId, $"Corpus da régua {corpus.ReguaId}, régua embutida {regua.ReguaId}: {Regenerar}.");
        Assert.True(resultado.ReguaId == regua.ReguaId, $"Resultado do oficial da régua {resultado.ReguaId}, régua embutida {regua.ReguaId}: {Regenerar}.");
        Assert.Equal(regua.VersaoClienteOficial, resultado.ClienteOficial);
        Assert.Equal(corpus.Casos.Select(c => c.Id), resultado.Casos.Select(c => c.Id));
        Assert.Equal(regua.Schemas.Count, corpus.Bases.Count);
    }

    [Fact]
    public async Task Corpus_gravado_e_o_que_o_gerador_monta_das_specs()
    {
        using var pasta = new PastaTemporaria();
        _ = Repositorio.PastaDasSpecs();
        var destino = Path.Combine(pasta.Caminho, "corpus.json");

        var codigo = await Roteador.Executar(["paridade", "corpus", "--lock", Repositorio.Caminho("specs.lock.json"), "--saida", destino], new StringWriter());

        Assert.Equal(0, codigo);
        Assert.True(
            File.ReadAllText(destino) == File.ReadAllText(Repositorio.Caminho("tests", "Paridade", "corpus.json")).Replace("\r\n", "\n", StringComparison.Ordinal),
            $"tests/Paridade/corpus.json desatualizado: {Regenerar}.");
    }

    [Fact]
    public void Validador_da_o_mesmo_resultado_que_o_cliente_oficial()
    {
        var divergencias = ParidadeComOOficial.Comparar();

        Assert.True(divergencias.Count == 0, $"{divergencias.Count} casos divergem do cliente oficial:\n" + string.Join('\n', divergencias.Take(60)));
    }
}
