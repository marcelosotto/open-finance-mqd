using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Mqd.Ferramentas;
using Mqd.Regua.Travamento;

namespace Mqd.Testes.Unidade.Ferramentas;

/// <summary>FR-001 e FR-002: specs travadas por commit e SHA-256.</summary>
public sealed class SpecsTests
{
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";
    private const string Spec = "openapi: 3.0.0\n";

    private static string Hash(string texto) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texto)));

    private static string Trava(string sha) => $$"""
        {"repositorio": "dono/specs", "commit": "{{Commit}}", "catalogo": "catalog.json",
         "contratos": [{"id": "accounts", "caminhoLocal": "snapshots/accounts.yaml", "sha256": "{{sha}}"}]}
        """;

    private static string Catalogo(string sha) => $$"""{"contracts": [{"id": "accounts", "sha256": "{{sha}}"}]}""";

    [Fact]
    public async Task Verificar_passa_com_os_hashes_certos()
    {
        using var pasta = new PastaTemporaria();
        var trava = pasta.Arquivo("specs.lock.json", Trava(Hash(Spec)));
        pasta.Arquivo("s/catalog.json", Catalogo(Hash(Spec)));
        pasta.Arquivo("s/snapshots/accounts.yaml", Spec);
        var saida = new StringWriter();

        Assert.Equal(0, await Roteador.Executar(["specs", "verificar", "--lock", trava, "--pasta", Path.Combine(pasta.Caminho, "s")], saida));
    }

    [Fact]
    public async Task Verificar_nomeia_arquivo_divergente_faltando_e_sobrando()
    {
        using var pasta = new PastaTemporaria();
        var trava = pasta.Arquivo("specs.lock.json", Trava(Hash(Spec)));
        pasta.Arquivo("s/catalog.json", Catalogo(Hash(Spec)));
        pasta.Arquivo("s/snapshots/accounts.yaml", Spec + "# adulterado\n");
        pasta.Arquivo("s/sobrando.yaml", Spec);
        var saida = new StringWriter();

        Assert.Equal(1, await Roteador.Executar(["specs", "verificar", "--lock", trava, "--pasta", Path.Combine(pasta.Caminho, "s")], saida));
        Assert.Contains("snapshots/accounts.yaml: SHA-256 divergente", saida.ToString(), StringComparison.Ordinal);
        Assert.Contains("sobrando.yaml: arquivo sem hash", saida.ToString(), StringComparison.Ordinal);

        File.Delete(Path.Combine(pasta.Caminho, "s", "snapshots", "accounts.yaml"));
        saida = new StringWriter();
        Assert.Equal(1, await Roteador.Executar(["specs", "verificar", "--lock", trava, "--pasta", Path.Combine(pasta.Caminho, "s")], saida));
        Assert.Contains("snapshots/accounts.yaml: arquivo não encontrado", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Baixar_extrai_so_os_contratos_travados()
    {
        using var pasta = new PastaTemporaria();
        var trava = pasta.Arquivo("specs.lock.json", Trava(Hash(Spec)));
        var handler = new HandlerFalso(HttpStatusCode.OK, Pacote(("raiz/snapshots/accounts.yaml", Spec), ("raiz/catalog.json", Catalogo(Hash(Spec))), ("raiz/outro.yaml", "x")));
        var destino = Path.Combine(pasta.Caminho, "baixadas");

        Assert.Equal(0, await Roteador.Executar(["specs", "baixar", "--lock", trava, "--pasta", destino], new StringWriter(), handler));
        Assert.True(File.Exists(Path.Combine(destino, "snapshots", "accounts.yaml")));
        Assert.False(File.Exists(Path.Combine(destino, "outro.yaml")));
        Assert.EndsWith($"dono/specs/tar.gz/{Commit}", handler.Pedido!.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "não encontrado")]
    [InlineData(HttpStatusCode.InternalServerError, "HTTP 500")]
    public async Task Baixar_falha_com_o_motivo(HttpStatusCode status, string trecho)
    {
        using var pasta = new PastaTemporaria();
        var trava = pasta.Arquivo("specs.lock.json", Trava(Hash(Spec)));
        var saida = new StringWriter();

        Assert.Equal(1, await Roteador.Executar(["specs", "baixar", "--lock", trava, "--pasta", Path.Combine(pasta.Caminho, "x"), "--token", "t"], saida, new HandlerFalso(status, [])));
        Assert.Contains(trecho, saida.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{", "JSON inválido")]
    [InlineData("""{"repositorio": "sem-barra", "commit": "x", "contratos": []}""", "repositorio inválido")]
    [InlineData("""{"repositorio": "a/b", "commit": "x", "contratos": []}""", "commit inválido")]
    [InlineData("""{"repositorio": "a/b", "commit": "0123456789abcdef0123456789abcdef01234567", "contratos": []}""", "pelo menos um")]
    [InlineData("""{"repositorio": "a/b", "commit": "0123456789abcdef0123456789abcdef01234567", "contratos": [{"id": "a", "caminhoLocal": "x", "sha256": "y"}]}""", "sha256 inválido")]
    [InlineData("""{"repositorio": "a/b", "commit": "0123456789abcdef0123456789abcdef01234567", "contratos": [{"id": "", "caminhoLocal": "x", "sha256": "y"}]}""", "sem id")]
    [InlineData("""{"commit": "0123456789abcdef0123456789abcdef01234567"}""", "repositorio: campo obrigatório")]
    public void Trava_invalida_e_recusada(string json, string trecho)
    {
        var erro = Assert.Throws<TravaInvalidaException>(() => TravaDasSpecs.Interpretar(json));
        Assert.Contains(trecho, erro.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Trava_com_contrato_repetido_e_recusada()
    {
        var sha = new string('0', 64);
        var json = $$"""{"repositorio": "a/b", "commit": "{{Commit}}", "contratos": [{"id": "a", "caminhoLocal": "x", "sha256": "{{sha}}"}, {"id": "a", "caminhoLocal": "y", "sha256": "{{sha}}"}]}""";
        Assert.Contains("repetido", Assert.Throws<TravaInvalidaException>(() => TravaDasSpecs.Interpretar(json)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Trava_ausente_falha_na_ferramenta()
    {
        var saida = new StringWriter();
        Assert.Equal(1, await Roteador.Executar(["specs", "verificar", "--lock", "nao-existe.json"], saida));
        Assert.Contains("não encontrado", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_trava_do_repositorio_usa_o_mesmo_commit_do_Simulador_e_do_Coletor()
    {
        var trava = TravaDasSpecs.Ler(Repositorio.Caminho("specs.lock.json"));
        Assert.Equal("7bdb9c1a6c4c265d7aabcdbc662f94c61718135e", trava.Commit);
        Assert.Equal(15, trava.Contratos.Count);
    }

    private static byte[] Pacote(params (string Nome, string Texto)[] arquivos)
    {
        using var memoria = new MemoryStream();
        using (var gzip = new GZipStream(memoria, CompressionLevel.Fastest, leaveOpen: true))
        using (var tar = new TarWriter(gzip))
        {
            foreach (var (nome, texto) in arquivos)
            {
                tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, nome) { DataStream = new MemoryStream(Encoding.UTF8.GetBytes(texto)) });
            }

            tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, "raiz/pasta"));
        }

        return memoria.ToArray();
    }

    private sealed class HandlerFalso(HttpStatusCode status, byte[] corpo) : HttpMessageHandler
    {
        public Uri? Pedido { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Pedido = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(corpo) });
        }
    }
}
