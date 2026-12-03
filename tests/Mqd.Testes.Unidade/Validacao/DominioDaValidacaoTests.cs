using System.Text.Json;
using Mqd.Dominio.Regua;
using Mqd.Dominio.Validacao;

namespace Mqd.Testes.Unidade.Validacao;

public sealed class CodigosTests
{
    [Fact]
    public void Codigos_em_texto_como_na_documentacao()
    {
        Assert.Equal("CLIENT", Codigos.De(Role.Client));
        Assert.Equal("SERVER", Codigos.De(Role.Server));
        Assert.Equal("valid", Codigos.De(Resultado.Valid));
        Assert.Equal("invalid", Codigos.De(Resultado.Invalid));
        Assert.Equal("not_validated", Codigos.De(Resultado.NotValidated));
        Assert.Equal("no_schema", Codigos.De(MotivoNaoValidado.NoSchema));
        Assert.Equal("not_json", Codigos.De(MotivoNaoValidado.NotJson));
        Assert.Equal("sampled_out", Codigos.De(MotivoNaoValidado.SampledOut));
        Assert.Equal("body_too_large", Codigos.De(MotivoNaoValidado.BodyTooLarge));
        Assert.Equal("validator_error", Codigos.De(MotivoNaoValidado.ValidatorError));
        Assert.Equal("schema", Codigos.De(OrigemDaRegra.Schema));
        Assert.Equal("header", Codigos.De(OrigemDaRegra.Header));
        Assert.Equal("business", Codigos.De(OrigemDaRegra.Business));
        Assert.Equal(Role.Client, Codigos.RoleDe("CLIENT"));
        Assert.Equal(Role.Server, Codigos.RoleDe("SERVER"));
    }

    [Fact]
    public void Valor_desconhecido_e_recusado()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Codigos.De((Role)9));
        Assert.Throws<ArgumentOutOfRangeException>(() => Codigos.De((Resultado)9));
        Assert.Throws<ArgumentOutOfRangeException>(() => Codigos.De((MotivoNaoValidado)9));
        Assert.Throws<ArgumentOutOfRangeException>(() => Codigos.De((OrigemDaRegra)9));
        Assert.Throws<ArgumentException>(() => Codigos.RoleDe("client"));
    }
}

public sealed class CaminhoNormalizadoTests
{
    [Theory]
    [InlineData("/data/0/transactionAmount/amount", "data.transactionAmount.amount")]
    [InlineData("/data/12", "data")]
    [InlineData("", "(root)")]
    [InlineData("/meta/lista/3", "meta.lista.3")]
    [InlineData("/data/x~1y/a~0b", "data.x/y.a~b")]
    [InlineData("/data/0a", "data.0a")]
    [InlineData("/data//0", "data.")]
    public void Normaliza_como_no_oficial(string ponteiro, string esperado) =>
        Assert.Equal(esperado, CaminhoNormalizado.De(ponteiro));

    [Theory]
    [InlineData("required", "/data/2", "data")]
    [InlineData("required", "", "(root)")]
    [InlineData("additionalProperties", "/data/0/extra", "data")]
    [InlineData("additionalProperties", "/extra", "(root)")]
    [InlineData("additionalProperties", "", "(root)")]
    [InlineData("pattern", "/data/0/a", "data.a")]
    public void Campo_de_required_e_de_campo_a_mais_e_o_do_pai(string palavra, string ponteiro, string esperado) =>
        Assert.Equal(esperado, CaminhoNormalizado.Campo(new FalhaDeSchema(palavra, palavra, ponteiro, null, null, "")));

    [Fact]
    public void Exemplo_acrescenta_o_campo_ausente_com_escape()
    {
        Assert.Equal("/data/3", CaminhoNormalizado.Exemplo("/data/3"));
        Assert.Equal("/data/3/a~1b~0", CaminhoNormalizado.Exemplo("/data/3", "a/b~"));
        Assert.Empty(CaminhoNormalizado.Segmentos(""));
        Assert.Equal(["", "a"], CaminhoNormalizado.Segmentos("//a"));
    }
}

public sealed class MascaraTests
{
    private static readonly Mascarador Mascarador = new(ConfiguracaoDaMascara.Padrao);

    private static JsonElement Json(string texto) => JsonDocument.Parse(texto).RootElement;

    [Theory]
    [InlineData("cpfNumber", "\"12345678901\"", "\"1*********1\"")]
    [InlineData("companyCnpj", "\"11222333000181\"", "\"1************1\"")]
    [InlineData("civilName", "\"Mariana Alves\"", "\"M***********s\"")]
    [InlineData("cpfNumber", "150.25", "0")]
    [InlineData("cpfNumber", "true", "false")]
    [InlineData("cpfNumber", "null", "null")]
    [InlineData("cpfNumber", "\"ab\"", "\"**\"")]
    [InlineData("cpfNumber", "{\"a\":\"xyz\",\"b\":[1,false]}", "{\"a\":\"x*z\",\"b\":[0,false]}")]
    [InlineData("amount", "150.25", "150.25")]
    [InlineData("outro", "{\"cpfNumber\":\"12345678901\",\"n\":1}", "{\"cpfNumber\":\"1*********1\",\"n\":1}")]
    public void Regra_da_mascara(string atributo, string valor, string esperado) =>
        Assert.Equal(esperado, Mascarador.MascararValor(atributo, Json(valor)));

    [Fact]
    public void Payload_preserva_o_formato()
    {
        var payload = Mascarador.MascararPayloadEmTexto(Json("""{"data":[{"cpfNumber":"12345678901","valor":"10.00","ok":true,"nada":null}],"meta":{"total":1}}"""));
        Assert.Equal("""{"data":[{"cpfNumber":"1*********1","valor":"10.00","ok":true,"nada":null}],"meta":{"total":1}}""", payload);
    }

    [Fact]
    public void Valor_de_exemplo()
    {
        Assert.Equal("", Mascarador.ValorDeExemplo("/data/0/x", null));
        Assert.Equal("1500.5", Mascarador.ValorDeExemplo("/data/0/amount", Json("\"1500.5\"")));
        Assert.Equal("10", Mascarador.ValorDeExemplo("/data/0/amount", Json("10")));
        Assert.Equal("1*********1", Mascarador.ValorDeExemplo("/data/0/cpfNumber", Json("\"12345678901\"")));
        Assert.Equal("{\"number\":\"1*********1\"}", Mascarador.ValorDeExemplo("/data/0/cpfNumber", Json("{\"number\":\"12345678901\"}")));
        Assert.Equal("{\"cpfNumber\":\"1*********1\"}", Mascarador.ValorDeExemplo("/data/0", Json("{\"cpfNumber\":\"12345678901\"}")));
        var longo = Mascarador.ValorDeExemplo("/data", Json($"[\"{new string('a', 300)}\"]"));
        Assert.Equal(Mascarador.TamanhoMaximoDoExemplo + 1, longo.Length);
        Assert.EndsWith("…", longo, StringComparison.Ordinal);
    }

    [Fact]
    public void Configuracao_sem_companyCnpj_e_recusada()
    {
        Assert.Throws<ArgumentException>(() => new ConfiguracaoDaMascara(["cpfNumber"]));
        var so = new ConfiguracaoDaMascara([ConfiguracaoDaMascara.CompanyCnpj]);
        Assert.False(new Mascarador(so).DeveMascarar("cpfNumber"));
        Assert.Contains("transactionName", (IReadOnlySet<string>)ConfiguracaoDaMascara.Padrao.Atributos);
        Assert.Equal("0", Mascarador.Mascarar(Json("150.25")));
        Assert.Equal("", Mascarador.MascararTexto(""));
    }
}

public sealed class AmostragemTests
{
    [Fact]
    public void Decisao_repetivel_e_perto_do_percentual()
    {
        Assert.Equal(AmostradorPorHash.DeveValidar("id-1", 50), AmostradorPorHash.DeveValidar("id-1", 50));
        var dentro = Enumerable.Range(0, 10_000).Count(i => AmostradorPorHash.DeveValidar(Guid.CreateVersion7().ToString(), 50));
        Assert.InRange(dentro, 4_700, 5_300);
        Assert.InRange(AmostradorPorHash.Posicao("qualquer"), 0, 9_999);
    }

    [Fact]
    public void Zero_e_cem_decidem_sem_hash()
    {
        Assert.True(AmostradorPorHash.DeveValidar("x", 100));
        Assert.False(AmostradorPorHash.DeveValidar("x", 0));
        var posicao = AmostradorPorHash.Posicao("x");
        Assert.Equal(posicao < 1, AmostradorPorHash.DeveValidar("x", 0.01m));
    }

    [Fact]
    public void Percentual_por_papel_e_classe()
    {
        var configuracao = new ConfiguracaoDaAmostragem(
        [
            new RegraDeAmostragem(Role.Client, "alta", 10),
            new RegraDeAmostragem(Role.Client, null, 50),
        ]);
        Assert.Equal(10, configuracao.Percentual(Role.Client, "alta"));
        Assert.Equal(50, configuracao.Percentual(Role.Client, "baixa"));
        Assert.Equal(100, configuracao.Percentual(Role.Server, "alta"));
        Assert.Equal(100, ConfiguracaoDaAmostragem.Padrao.Percentual(Role.Server, ""));
    }

    [Fact]
    public void Percentual_fora_da_faixa_ou_repetido_e_recusado()
    {
        Assert.Throws<ArgumentException>(() => new ConfiguracaoDaAmostragem([new RegraDeAmostragem(Role.Client, null, 101)]));
        Assert.Throws<ArgumentException>(() => new ConfiguracaoDaAmostragem([new RegraDeAmostragem(Role.Client, null, -1)]));
        Assert.Throws<ArgumentException>(() => new ConfiguracaoDaAmostragem(
            [new RegraDeAmostragem(Role.Client, null, 1), new RegraDeAmostragem(Role.Client, null, 2)]));
    }
}

public sealed class AgrupadorDeErrosTests
{
    [Fact]
    public void Mesma_regra_no_mesmo_campo_vira_uma_linha()
    {
        var valor = JsonDocument.Parse("\"1500.5\"").RootElement;
        var falhas = Enumerable.Range(0, 37)
            .Select(i => new FalhaDeSchema("pattern", "pattern", $"/data/{i}/transactionAmount/amount", null, valor, "^x$"))
            .Append(new FalhaDeSchema("required", "required", "/data/2", "creditDebitType", null, "campo obrigatório"))
            .Append(new FalhaDeSchema("required", "required", "/data/5", "creditDebitType", null, "campo obrigatório"));

        var erros = AgrupadorDeErros.Agrupar(falhas, new Mascarador(ConfiguracaoDaMascara.Padrao));

        Assert.Equal(2, erros.Count);
        Assert.Equal(new ErroDeQualidade(OrigemDaRegra.Schema, "data.transactionAmount.amount", "pattern", "pattern", 37, "/data/0/transactionAmount/amount", "1500.5", "^x$"), erros[0]);
        Assert.Equal(new ErroDeQualidade(OrigemDaRegra.Schema, "data", "required", "required", 2, "/data/2/creditDebitType", "", "campo obrigatório"), erros[1]);
    }
}

public sealed class EndpointsNaoSuportadosTests
{
    private static RespostaCapturada Resposta(string versao) => new()
    {
        Role = Role.Client,
        Endpoint = new EndpointTemplate("/open-banking/accounts/v3/accounts"),
        ApiVersion = versao,
        FapiInteractionId = "x",
    };

    private static ResultadoDaValidacao Resultado(MotivoNaoValidado? motivo) => new()
    {
        Resultado = motivo is null ? Mqd.Dominio.Validacao.Resultado.Valid : Mqd.Dominio.Validacao.Resultado.NotValidated,
        Motivo = motivo,
        ReguaId = "r",
    };

    [Fact]
    public void Conta_so_no_schema_por_endpoint_e_versao()
    {
        var lista = new EndpointsNaoSuportados();
        for (var i = 0; i < 12; i++)
        {
            lista.Registrar(Resposta("v3"), Resultado(MotivoNaoValidado.NoSchema));
        }

        lista.Registrar(Resposta("v1"), Resultado(MotivoNaoValidado.NoSchema));
        lista.Registrar(Resposta("v3"), Resultado(MotivoNaoValidado.NotJson));
        lista.Registrar(Resposta("v3"), Resultado(null));

        Assert.Equal(
            [new EndpointNaoSuportado("/open-banking/accounts/v3/accounts", "v1", 1), new EndpointNaoSuportado("/open-banking/accounts/v3/accounts", "v3", 12)],
            lista.Lista());
    }

    [Fact]
    public void Resultado_sabe_se_tem_erro_de_schema()
    {
        var erro = new ErroDeQualidade(OrigemDaRegra.Header, "x", "t", "p", 1, "/x", "", "");
        Assert.False(Resultado(null).TemErroDeSchema());
        Assert.False((Resultado(null) with { Erros = [erro] }).TemErroDeSchema());
        Assert.True((Resultado(null) with { Erros = [erro with { Origem = OrigemDaRegra.Schema }] }).TemErroDeSchema());
    }
}
