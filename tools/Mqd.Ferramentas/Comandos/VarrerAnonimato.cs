using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Mqd.Ferramentas.Comandos;

/// <summary>
/// <c>anonimato varrer</c>: procura os termos proibidos, como palavra inteira, nos arquivos versionados
/// e nas mensagens dos commits locais ainda não enviados (princípio IX, research R8). A lista fica fora
/// do repositório, e a saída nunca repete o termo.
/// </summary>
internal static class VarrerAnonimato
{
    private static readonly HashSet<string> ExtensoesBinarias = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".ico", ".pdf", ".woff", ".woff2", ".ttf", ".zip", ".gz", ".dll", ".exe",
    };

    public static async Task<int> Executar(Opcoes opcoes, TextWriter saida)
    {
        var arquivoDeTermos = opcoes.Valor("termos") ?? Environment.GetEnvironmentVariable("MQD_TERMOS_PROIBIDOS");
        if (arquivoDeTermos is null || !File.Exists(arquivoDeTermos))
        {
            await saida.WriteLineAsync("FALHA lista de termos proibidos ausente: use --termos ou MQD_TERMOS_PROIBIDOS.").ConfigureAwait(false);
            return 1;
        }

        var termos = (await File.ReadAllLinesAsync(arquivoDeTermos).ConfigureAwait(false))
            .Select(t => t.Trim())
            .Where(t => t.Length > 0 && !t.StartsWith('#'))
            .ToList();
        if (termos.Count == 0)
        {
            await saida.WriteLineAsync("FALHA lista de termos proibidos vazia.").ConfigureAwait(false);
            return 1;
        }

        var raiz = opcoes.Valor("raiz", ".");
        var arquivos = opcoes.Valor("arquivos") is { } lista
            ? lista.Split(';', StringSplitOptions.RemoveEmptyEntries)
            : Git(raiz, "ls-files -z").Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var mensagens = opcoes.Valor("arquivos") is null ? Git(raiz, "log --format=%B @{upstream}..HEAD", tolerarFalha: true) : string.Empty;

        var achados = Varrer(termos, arquivos.Select(a => (a, LerTexto(Path.Combine(raiz, a)))).Append(("mensagens de commit não enviadas", mensagens)));
        foreach (var achado in achados)
        {
            await saida.WriteLineAsync($"FALHA termo proibido em {achado}").ConfigureAwait(false);
        }

        if (achados.Count == 0)
        {
            await saida.WriteLineAsync($"Anonimato: {arquivos.Length} arquivos sem termo proibido.").ConfigureAwait(false);
        }

        return achados.Count == 0 ? 0 : 1;
    }

    /// <summary>Uma linha <c>arquivo:linha</c> por ocorrência, sem o termo.</summary>
    internal static IReadOnlyList<string> Varrer(IReadOnlyList<string> termos, IEnumerable<(string Nome, string Texto)> fontes)
    {
        var padrao = new Regex(
            @"(?<![\p{L}\p{N}_])(?:" + string.Join('|', termos.Select(t => Regex.Escape(t).Replace("\\ ", "\\s+", StringComparison.Ordinal))) + @")(?![\p{L}\p{N}_])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(5));
        var achados = new List<string>();
        foreach (var (nome, texto) in fontes)
        {
            var linhas = texto.Split('\n');
            for (var i = 0; i < linhas.Length; i++)
            {
                if (padrao.IsMatch(linhas[i]))
                {
                    achados.Add($"{nome}:{i + 1}");
                }
            }
        }

        return achados;
    }

    private static string LerTexto(string caminho) =>
        !File.Exists(caminho) || ExtensoesBinarias.Contains(Path.GetExtension(caminho)) || new FileInfo(caminho).Length > 20_000_000
            ? string.Empty
            : File.ReadAllText(caminho);

    private static string Git(string raiz, string argumentos, bool tolerarFalha = false)
    {
        var inicio = new ProcessStartInfo("git", $"-C \"{raiz}\" -c safe.directory=* {argumentos}")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var processo = Process.Start(inicio)!;
        var saida = processo.StandardOutput.ReadToEnd();
        processo.WaitForExit();
        if (processo.ExitCode != 0 && !tolerarFalha)
        {
            throw new FileNotFoundException($"git {argumentos} falhou: {processo.StandardError.ReadToEnd().Trim()}");
        }

        return processo.ExitCode == 0 ? saida : string.Empty;
    }
}
