using Mqd.Ferramentas;
using Mqd.Ferramentas.Comandos;

namespace Mqd.Testes.Unidade.Ferramentas;

/// <summary>FR-008 (régua conferida e avisos fechados) e princípio IX (anonimato).</summary>
public sealed class ReguaEAnonimatoTests
{
    private static string[] Opcoes(params string[] extras) =>
    [
        "--lock", Repositorio.Caminho("specs.lock.json"),
        "--escopo", Repositorio.Caminho("config", "escopo-oficial.json"),
        .. extras,
    ];

    [Fact]
    public async Task Conferir_passa_com_a_regua_versionada()
    {
        _ = Repositorio.PastaDasSpecs();
        var saida = new StringWriter();
        Assert.Equal(0, await Roteador.Executar(["regua", "conferir", .. Opcoes("--saida", Repositorio.Caminho("src", "Mqd.Regua", "Recursos", "regua.json"), "--avisos", Repositorio.Caminho("config", "avisos-aceitos.json"))], saida));
    }

    [Fact]
    public async Task Gerar_e_conferir_apontam_regua_desatualizada_e_aviso_aceito_que_sumiu()
    {
        _ = Repositorio.PastaDasSpecs();
        using var pasta = new PastaTemporaria();
        var regua = Path.Combine(pasta.Caminho, "regua.json");
        var avisos = pasta.Arquivo("avisos.json", """[{"api": "accounts", "endpoint": "/open-banking/accounts/v2/accounts", "campo": "/x", "palavraChave": "pattern", "motivo": "m"}]""");

        Assert.Equal(0, await Roteador.Executar(["regua", "gerar", .. Opcoes("--saida", regua)], new StringWriter()));
        var saida = new StringWriter();
        Assert.Equal(1, await Roteador.Executar(["regua", "conferir", .. Opcoes("--saida", regua, "--avisos", avisos)], saida));
        Assert.Contains("aviso aceito que não aparece mais", saida.ToString(), StringComparison.Ordinal);

        File.WriteAllText(regua, "{}");
        saida = new StringWriter();
        Assert.Equal(1, await Roteador.Executar(["regua", "conferir", .. Opcoes("--saida", regua, "--avisos", pasta.Arquivo("vazio.json", "[]"))], saida));
        Assert.Contains("desatualizado", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Comando_desconhecido_mostra_a_ajuda()
    {
        var saida = new StringWriter();
        Assert.Equal(2, await Roteador.Executar(["nada"], saida));
        Assert.Contains("regua gerar", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Varredura_acha_palavra_inteira_sem_repetir_o_termo()
    {
        var achados = VarrerAnonimato.Varrer(["Proibida", "duas palavras"], [
            ("a.md", "linha limpa\numa PROIBIDA aqui"),
            ("b.md", "proibidamente não conta\nduas   palavras juntas"),
        ]);

        Assert.Equal(["a.md:2", "b.md:2"], achados);
    }

    [Fact]
    public async Task Varredura_falha_sem_lista_e_com_lista_vazia()
    {
        using var pasta = new PastaTemporaria();
        var saida = new StringWriter();
        Assert.Equal(1, await Roteador.Executar(["anonimato", "varrer", "--termos", Path.Combine(pasta.Caminho, "nao-existe.txt")], saida));
        Assert.Contains("ausente", saida.ToString(), StringComparison.Ordinal);

        saida = new StringWriter();
        Assert.Equal(1, await Roteador.Executar(["anonimato", "varrer", "--termos", pasta.Arquivo("vazia.txt", "# comentário\n\n")], saida));
        Assert.Contains("vazia", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Varredura_nos_arquivos_indicados()
    {
        using var pasta = new PastaTemporaria();
        var termos = pasta.Arquivo("termos.txt", "segredo\n");
        pasta.Arquivo("limpo.md", "nada aqui");
        pasta.Arquivo("sujo.md", "um segredo");
        pasta.Arquivo("img.png", "segredo");

        var saida = new StringWriter();
        Assert.Equal(0, await Roteador.Executar(["anonimato", "varrer", "--termos", termos, "--raiz", pasta.Caminho, "--arquivos", "limpo.md;img.png;faltando.md"], saida));
        saida = new StringWriter();
        Assert.Equal(1, await Roteador.Executar(["anonimato", "varrer", "--termos", termos, "--raiz", pasta.Caminho, "--arquivos", "limpo.md;sujo.md"], saida));
        Assert.Contains("sujo.md:1", saida.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("segredo", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Varredura_pelo_git_numa_pasta_que_nao_e_repositorio_falha()
    {
        using var pasta = new PastaTemporaria();
        var saida = new StringWriter();
        Assert.Equal(1, await Roteador.Executar(["anonimato", "varrer", "--termos", pasta.Arquivo("t.txt", "x\n"), "--raiz", pasta.Caminho], saida));
        Assert.Contains("git", saida.ToString(), StringComparison.Ordinal);
    }
}
