using System.Text.Json;
using Mqd.Dominio.Regua;
using ReguaDoDominio = Mqd.Dominio.Regua.Regua;

namespace Mqd.Testes.Unidade.Dominio;

public sealed class ReguaTests
{
    private static readonly JsonElement Vazio = JsonDocument.Parse("{}").RootElement;

    private static SchemaDeEndpoint Schema(string endpoint, string versao = "v2") =>
        new("accounts", "accounts", new EndpointTemplate(endpoint), versao, "2.5.1", "abcdef12", true, Vazio);

    [Fact]
    public void Busca_pelo_template_e_pela_versao()
    {
        var contas = Schema("/open-banking/accounts/v2/accounts");
        var regua = new ReguaDoDominio("12345678", "dono/specs", new string('a', 40), "v.2.3.3", [], [contas]);

        Assert.Same(contas, regua.Buscar(new EndpointTemplate("/open-banking/accounts/v2/accounts"), "v2"));
        Assert.Null(regua.Buscar(new EndpointTemplate("/open-banking/accounts/v2/accounts"), "v3"));
        Assert.Null(regua.Buscar(new EndpointTemplate("/open-banking/accounts/v2/outro"), "v2"));
        Assert.Equal("12345678", regua.ReguaId);
        Assert.Equal("dono/specs", regua.Repositorio);
        Assert.Equal(new string('a', 40), regua.CommitDasSpecs);
        Assert.Equal("v.2.3.3", regua.VersaoClienteOficial);
        Assert.Empty(regua.Avisos);
        Assert.Single(regua.Schemas);
    }

    [Fact]
    public void Schema_repetido_e_recusado()
    {
        var erro = Assert.Throws<ArgumentException>(() => new ReguaDoDominio("1", "r", "c", "v", [], [Schema("/open-banking/a/v1/x"), Schema("/open-banking/a/v1/x")]));
        Assert.Contains("/open-banking/a/v1/x", erro.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Busca_e_regua_exigem_argumentos()
    {
        Assert.Throws<ArgumentNullException>(() => new ReguaDoDominio("1", "r", "c", "v", [], null!));
        var regua = new ReguaDoDominio("1", "r", "c", "v", [], []);
        Assert.Throws<ArgumentNullException>(() => regua.Buscar(null!, "v1"));
    }

    [Theory]
    [InlineData("/accounts")]
    [InlineData("/open-banking/accounts/v2/accounts?page=2")]
    public void Template_invalido_e_recusado(string valor) =>
        Assert.Throws<ArgumentException>(() => new EndpointTemplate(valor));

    [Fact]
    public void Template_compara_pelo_texto()
    {
        Assert.Equal(new EndpointTemplate("/open-banking/a/v1/x"), new EndpointTemplate("/open-banking/a/v1/x"));
        Assert.Equal("/open-banking/a/v1/x", new EndpointTemplate("/open-banking/a/v1/x").ToString());
        Assert.Throws<ArgumentNullException>(() => new EndpointTemplate(null!));
    }

    [Fact]
    public void Aviso_ignora_o_motivo_na_igualdade()
    {
        var a = new AvisoDeConversao("accounts", "/open-banking/a/v1/x", "/properties/n", "pattern", "motivo 1");
        var b = a with { Motivo = "motivo 2" };
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, a with { Campo = "/outro" });
        Assert.NotEqual(a, a with { Api = "outra" });
        Assert.NotEqual(a, a with { Endpoint = "/outro" });
        Assert.NotEqual(a, a with { PalavraChave = "enum" });
        Assert.False(a.Equals(null));
        Assert.Equal("/open-banking/a/v1/x (accounts), campo /properties/n, pattern", a.ToString());
    }
}
