using System.Net.Http.Headers;
using System.Text;
using Mqd.Regua.Exemplos;
using Mqd.Regua.Geracao;
using Mqd.Regua.Leitura;
using Mqd.Regua.Paridade;
using Mqd.Regua.Travamento;

namespace Mqd.Ferramentas.Comandos;

/// <summary><c>paridade corpus</c> e <c>paridade oficial</c> (research R2 e R3 da spec 011).</summary>
internal static class ComandosDaParidade
{
    public const string CorpusPadrao = "tests/Paridade/corpus.json";
    public const string ResultadoPadrao = "tests/Paridade/resultado-do-oficial.json";

    /// <summary>O <c>serverOrgId</c> de teste, igual em todos os casos.</summary>
    public const string ServidorDeTeste = "22222222-2222-4222-8222-222222222222";

    /// <summary>Monta o corpus dos <c>example</c> das specs travadas, só nos endpoints da régua embutida.</summary>
    public static async Task<int> Corpus(Opcoes opcoes, TextWriter saida)
    {
        var caminhoDaTrava = opcoes.Valor("lock", "specs.lock.json");
        var trava = TravaDasSpecs.Ler(caminhoDaTrava);
        var pasta = opcoes.Valor("pasta") ?? BaixarSpecs.PastaPadrao(caminhoDaTrava, trava.Commit);
        var regua = opcoes.Valor("regua") is { } arquivo ? FormatoDaRegua.Ler(await File.ReadAllTextAsync(arquivo).ConfigureAwait(false)) : FormatoDaRegua.Embutida();
        var naRegua = regua.Schemas.Select(s => $"{s.Endpoint.Valor}|{s.VersaoApi}").ToHashSet(StringComparer.Ordinal);

        var bases = new List<BaseDoCorpus>();
        var semExemplo = new List<string>();
        foreach (var contrato in trava.Contratos)
        {
            var yaml = await File.ReadAllTextAsync(Path.Combine(pasta, contrato.CaminhoLocal)).ConfigureAwait(false);
            foreach (var operacao in LeitorDeSpecs.Ler(contrato.Id, contrato.CaminhoLocal, yaml).Where(o => naRegua.Contains($"{o.Endpoint}|{o.VersaoApi}")))
            {
                if (MontadorDeExemplo.Montar(operacao.SchemasDosComponentes, operacao.SchemaDaResposta, out var motivo) is { } exemplo)
                {
                    bases.Add(new BaseDoCorpus(operacao.Endpoint, operacao.VersaoApi, exemplo));
                }
                else
                {
                    semExemplo.Add($"{operacao.Endpoint} {operacao.VersaoApi}: {motivo}");
                }
            }
        }

        var corpus = CorpusDeParidade.Gerar(regua.ReguaId, regua.CommitDasSpecs, bases);
        var destino = opcoes.Valor("saida", CorpusPadrao);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destino))!);
        await File.WriteAllTextAsync(destino, corpus.Escrever()).ConfigureAwait(false);
        foreach (var falta in semExemplo)
        {
            await saida.WriteLineAsync($"AVISO sem exemplo: {falta}").ConfigureAwait(false);
        }

        await saida.WriteLineAsync($"Corpus da régua {regua.ReguaId}: {corpus.Bases.Count} bases e {corpus.Casos.Count} casos gravados em {destino}.").ConfigureAwait(false);
        return 0;
    }

    /// <summary>
    /// Envia cada caso ao <c>POST /ValidateResponse</c> do cliente oficial e espera os relatórios que ele manda ao
    /// servidor central falso somarem o corpus todo. Grava os vereditos sem tradução.
    /// </summary>
    public static async Task<int> Oficial(Opcoes opcoes, TextWriter saida, HttpMessageHandler? handler = null)
    {
        var url = new Uri(opcoes.Valor("url") ?? throw new FileNotFoundException("Informe --url do cliente oficial."));
        var relatorios = opcoes.Valor("relatorios") ?? throw new DirectoryNotFoundException("Informe --relatorios, a pasta dos relatórios do central falso.");
        var corpus = CorpusDeParidade.Ler(await File.ReadAllTextAsync(opcoes.Valor("corpus", CorpusPadrao)).ConfigureAwait(false));
        var espera = TimeSpan.FromSeconds(int.Parse(opcoes.Valor("espera", "300"), System.Globalization.CultureInfo.InvariantCulture));

        using var cliente = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        foreach (var caso in corpus.Casos)
        {
            using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(url, "/ValidateResponse"))
            {
                Content = new StringContent(corpus.Corpo(caso).ToJsonString(), Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
            };
            pedido.Headers.Add("serverOrgId", ServidorDeTeste);
            pedido.Headers.Add("x-fapi-interaction-id", caso.FapiInteractionId);
            pedido.Headers.Add("endpointName", corpus.Bases[caso.Base].Endpoint);
            using var resposta = await cliente.SendAsync(pedido).ConfigureAwait(false);
            if (!resposta.IsSuccessStatusCode)
            {
                await saida.WriteLineAsync($"FALHA caso {caso.Id}: o cliente oficial respondeu {(int)resposta.StatusCode} {await resposta.Content.ReadAsStringAsync().ConfigureAwait(false)}").ConfigureAwait(false);
                return 1;
            }
        }

        await saida.WriteLineAsync($"{corpus.Casos.Count} casos enviados; esperando os relatórios.").ConfigureAwait(false);
        var limite = DateTimeOffset.UtcNow + espera;
        while (true)
        {
            var textos = Directory.GetFiles(relatorios, "report-*.json").Order(StringComparer.Ordinal).Select(File.ReadAllText).ToList();
            try
            {
                var resultado = ResultadoDoOficial.Consolidar(corpus, textos, opcoes.Valor("cliente", "v.2.3.3"), opcoes.Valor("commit-do-cliente", ""));
                var destino = opcoes.Valor("saida", ResultadoPadrao);
                await File.WriteAllTextAsync(destino, resultado.Escrever()).ConfigureAwait(false);
                await saida.WriteLineAsync($"Resultado do cliente oficial gravado em {destino}: {resultado.Casos.Count(c => c.Valido)} válidos e {resultado.Casos.Count(c => !c.Valido)} inválidos.").ConfigureAwait(false);
                return 0;
            }
            catch (InvalidDataException erro) when (DateTimeOffset.UtcNow < limite)
            {
                await saida.WriteLineAsync($"... {erro.Message}").ConfigureAwait(false);
                await Task.Delay(TimeSpan.FromSeconds(15)).ConfigureAwait(false);
            }
        }
    }
}
