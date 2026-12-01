using Mqd.Regua.Conversao;
using Mqd.Regua.Geracao;
using Mqd.Regua.Travamento;

namespace Mqd.Ferramentas.Comandos;

/// <summary><c>regua gerar</c> e <c>regua conferir</c> (research R5).</summary>
internal static class ComandosDaRegua
{
    public const string SaidaPadrao = "src/Mqd.Regua/Recursos/regua.json";
    public const string EscopoPadrao = "config/escopo-oficial.json";
    public const string AvisosPadrao = "config/avisos-aceitos.json";

    public static async Task<int> Gerar(Opcoes opcoes, TextWriter saida)
    {
        var regua = GerarEmMemoria(opcoes);
        var destino = opcoes.Valor("saida", SaidaPadrao);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destino))!);
        await File.WriteAllTextAsync(destino, FormatoDaRegua.Escrever(regua)).ConfigureAwait(false);
        await saida.WriteLineAsync($"Régua {regua.ReguaId}: {regua.Schemas.Count} schemas e {regua.Avisos.Count} avisos gravados em {destino}.").ConfigureAwait(false);
        return 0;
    }

    public static async Task<int> Conferir(Opcoes opcoes, TextWriter saida)
    {
        var regua = GerarEmMemoria(opcoes);
        var destino = opcoes.Valor("saida", SaidaPadrao);
        var falhas = new List<string>();

        var esperado = FormatoDaRegua.Escrever(regua);
        var atual = File.Exists(destino)
            ? (await File.ReadAllTextAsync(destino).ConfigureAwait(false)).Replace("\r\n", "\n", StringComparison.Ordinal)
            : string.Empty;
        if (!string.Equals(atual, esperado, StringComparison.Ordinal))
        {
            falhas.Add($"{destino} desatualizado: rode 'regua gerar' e revise a diferença.");
        }

        var aceitos = ListasDaRegua.AvisosAceitos(await File.ReadAllTextAsync(opcoes.Valor("avisos", AvisosPadrao)).ConfigureAwait(false));
        falhas.AddRange(ConferenciaDeAvisos.Conferir(regua.Avisos, aceitos));

        foreach (var falha in falhas)
        {
            await saida.WriteLineAsync($"FALHA {falha}").ConfigureAwait(false);
        }

        if (falhas.Count == 0)
        {
            await saida.WriteLineAsync($"Régua {regua.ReguaId} igual à gerada: {regua.Schemas.Count} schemas, {regua.Avisos.Count} avisos aceitos.").ConfigureAwait(false);
        }

        return falhas.Count == 0 ? 0 : 1;
    }

    private static Dominio.Regua.Regua GerarEmMemoria(Opcoes opcoes)
    {
        var caminhoDaTrava = opcoes.Valor("lock", "specs.lock.json");
        var trava = TravaDasSpecs.Ler(caminhoDaTrava);
        var pasta = opcoes.Valor("pasta") ?? BaixarSpecs.PastaPadrao(caminhoDaTrava, trava.Commit);
        return GeradorDeRegua.Gerar(caminhoDaTrava, pasta, opcoes.Valor("escopo", EscopoPadrao));
    }
}
