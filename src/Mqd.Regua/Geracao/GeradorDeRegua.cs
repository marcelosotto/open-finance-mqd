using System.Text.Json;
using Mqd.Dominio.Regua;
using Mqd.Regua.Conversao;
using Mqd.Regua.Leitura;
using Mqd.Regua.Travamento;

namespace Mqd.Regua.Geracao;

/// <summary>Gera a régua a partir das specs travadas (RN01 a RN07).</summary>
internal static class GeradorDeRegua
{
    /// <summary>Versão do cliente oficial usada como referência de paridade (RN09).</summary>
    public const string VersaoClienteOficial = "v.2.3.3";

    /// <param name="trava">Travamento das specs.</param>
    /// <param name="lerSpec">Lê o texto de uma spec pelo caminho relativo do travamento.</param>
    /// <param name="escopo">Escopo oficial.</param>
    public static Dominio.Regua.Regua Gerar(TravaDasSpecs trava, Func<string, string> lerSpec, EscopoOficial escopo)
    {
        var conversor = new ConversorDeSchema(LeitorDeSpecs.ErroDoPattern);
        var escolhidas = new Dictionary<(string Endpoint, string VersaoApi), OperacaoLida>();
        foreach (var contrato in trava.Contratos)
        {
            foreach (var operacao in LeitorDeSpecs.Ler(contrato.Id, contrato.CaminhoLocal, lerSpec(contrato.CaminhoLocal)))
            {
                var chave = (operacao.Endpoint, operacao.VersaoApi);
                if (!escolhidas.TryGetValue(chave, out var atual) || MaisRecente(operacao.VersaoSpec, atual.VersaoSpec))
                {
                    escolhidas[chave] = operacao;
                }
            }
        }

        var avisos = new List<AvisoDeConversao>();
        var schemas = new List<SchemaDeEndpoint>();
        foreach (var operacao in escolhidas.Values.OrderBy(o => o.Endpoint, StringComparer.Ordinal).ThenBy(o => o.VersaoApi, StringComparer.Ordinal))
        {
            var convertido = conversor.Converter(operacao.SchemasDosComponentes, operacao.SchemaDaResposta, operacao.Api, operacao.Endpoint);
            avisos.AddRange(convertido.Avisos);
            var ordenado = HashDoSchema.Ordenar(convertido.Schema)!;
            schemas.Add(new SchemaDeEndpoint(
                operacao.Api,
                operacao.Api,
                new EndpointTemplate(operacao.Endpoint),
                operacao.VersaoApi,
                operacao.VersaoSpec,
                HashDoSchema.Calcular(ordenado),
                escopo.NoEscopo(operacao.Api, operacao.Endpoint, operacao.VersaoApi),
                JsonDocument.Parse(HashDoSchema.Canonico(ordenado)).RootElement.Clone()));
        }

        return new Dominio.Regua.Regua(
            HashDoSchema.IdDaRegua(schemas),
            trava.Repositorio,
            trava.Commit,
            VersaoClienteOficial,
            avisos.Distinct().OrderBy(a => a.Endpoint, StringComparer.Ordinal).ThenBy(a => a.Campo, StringComparer.Ordinal).ToList(),
            schemas);
    }

    /// <summary>Gera a régua com os arquivos do repositório: trava, pasta das specs e escopo.</summary>
    public static Dominio.Regua.Regua Gerar(string caminhoDaTrava, string pastaDasSpecs, string caminhoDoEscopo)
    {
        var trava = TravaDasSpecs.Ler(caminhoDaTrava);
        return Gerar(trava, relativo => File.ReadAllText(Path.Combine(pastaDasSpecs, relativo)), EscopoOficial.Ler(File.ReadAllText(caminhoDoEscopo)));
    }

    private static bool MaisRecente(string candidata, string atual) =>
        Version.TryParse(candidata, out var a) && Version.TryParse(atual, out var b) ? a > b : string.CompareOrdinal(candidata, atual) > 0;
}
