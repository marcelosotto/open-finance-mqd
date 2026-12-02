using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mqd.Dominio.Regua;
using Mqd.Dominio.Validacao;
using Mqd.Regua.Geracao;
using Mqd.Validacao;

namespace Mqd.Testes.Unidade.Validacao;

public sealed class ValidadorDeRespostaTests
{
    private const string Transacoes = "/open-banking/accounts/v2/accounts/{accountId}/transactions";
    private static readonly Mqd.Dominio.Regua.Regua Regua = FormatoDaRegua.Embutida();

    private static RespostaCapturada Resposta(JsonNode? corpo, string endpoint = Transacoes, string versao = "v2") => Resposta(corpo is null ? null : Encoding.UTF8.GetBytes(corpo.ToJsonString()), endpoint, versao);

    private static RespostaCapturada Resposta(byte[]? corpo, string endpoint = Transacoes, string versao = "v2") => new()
    {
        Role = Role.Server,
        Endpoint = new EndpointTemplate(endpoint),
        ApiVersion = versao,
        Family = "accounts",
        FrequencyClass = "alta",
        FapiInteractionId = "0b0a9c1e-1111-4111-8111-000000000001",
        Body = corpo,
        BodyBytes = corpo?.Length ?? 0,
    };

    private static ValidadorDeResposta Validador(ConfiguracaoDaValidacao? configuracao = null, IValidadorDeSchema? schema = null) =>
        new(Regua, configuracao ?? ConfiguracaoDaValidacao.Padrao, TimeProvider.System, schema);

    private static JsonNode Exemplo() => ExemplosDaRegua.De(Transacoes);

    [Fact]
    public void Exemplo_oficial_e_valido_com_a_regua_e_o_hash()
    {
        var resultado = Validador().Validar(Resposta(Exemplo()));
        var schema = Regua.Buscar(new EndpointTemplate(Transacoes), "v2")!;

        Assert.Equal(Resultado.Valid, resultado.Resultado);
        Assert.Null(resultado.Motivo);
        Assert.Empty(resultado.Erros);
        Assert.Equal(Regua.ReguaId, resultado.ReguaId);
        Assert.Equal(schema.SchemaHash, resultado.SchemaHash);
        Assert.Equal(schema.VersaoSpec, resultado.VersaoSpec);
        Assert.True(resultado.NoEscopoOficial);
        Assert.Equal(Exemplo()["data"]!.AsArray().Count, resultado.Registros);
        Assert.Null(resultado.PayloadMascarado);
        Assert.True(resultado.CustoMicros >= 0);
    }

    public static TheoryData<string, string, string, string> Defeitos => new()
    {
        { "remove:completedAuthorisedPaymentType", "required", "required", "data.completedAuthorisedPaymentType" },
        { "transactionAmount.amount=1500.5", "pattern", "pattern", "data.transactionAmount.amount" },
        { "creditDebitType=C", "enum", "enum", "data.creditDebitType" },
        { "transactionDateTime=2026-01-01T10:00:00Z", "pattern", "pattern", "data.transactionDateTime" },
    };

    [Theory]
    [MemberData(nameof(Defeitos))]
    public void Cada_defeito_vira_o_erro_esperado(string defeito, string tipo, string palavra, string campo)
    {
        var corpo = Exemplo();
        var registro = corpo["data"]![0]!.AsObject();
        if (defeito.StartsWith("remove:", StringComparison.Ordinal))
        {
            registro.Remove(defeito["remove:".Length..]);
        }
        else
        {
            var (caminho, valor) = (defeito.Split('=')[0].Split('.'), defeito.Split('=')[1]);
            var alvo = caminho.SkipLast(1).Aggregate((JsonNode)registro, (no, nome) => no[nome]!);
            alvo[caminho[^1]] = valor;
        }

        var resultado = Validador().Validar(Resposta(corpo));

        Assert.Equal(Resultado.Invalid, resultado.Resultado);
        Assert.Contains(resultado.Erros, e => e.TipoOficial == tipo && e.PalavraChave == palavra && e.Campo == campo && e.Origem == OrigemDaRegra.Schema);
        Assert.NotNull(resultado.PayloadMascarado);
        Assert.True(resultado.TemErroDeSchema());
    }

    [Fact]
    public void Numero_onde_a_spec_pede_texto()
    {
        const string pagamentos = "/open-banking/loans/v2/contracts/{contractId}/payments";
        var corpo = ExemplosDaRegua.De(pagamentos);
        corpo["data"]!["releases"]![0]!["paidAmount"] = 10;

        var resultado = Validador().Validar(Resposta(corpo, pagamentos));

        var erro = Assert.Single(resultado.Erros);
        Assert.Equal(("invalid_type", "type", "data.releases.paidAmount"), (erro.TipoOficial, erro.PalavraChave, erro.Campo));
    }

    [Fact]
    public void Trinta_e_sete_registros_com_o_mesmo_erro_viram_uma_linha()
    {
        var corpo = Exemplo();
        var modelo = corpo["data"]![0]!;
        var lista = new JsonArray();
        for (var i = 0; i < 37; i++)
        {
            var copia = modelo.DeepClone();
            copia["transactionAmount"]!["amount"] = "1500.5";
            lista.Add(copia);
        }

        corpo["data"] = lista;
        var resultado = Validador().Validar(Resposta(corpo));

        var erro = Assert.Single(resultado.Erros);
        Assert.Equal(37, erro.Ocorrencias);
        Assert.Matches("^/data/([0-9]|[12][0-9]|3[0-6])/transactionAmount/amount$", erro.CaminhoDeExemplo);
        Assert.Equal("1500.5", erro.ValorMascarado);
        Assert.Equal(37, resultado.Registros);
    }

    [Fact]
    public void Documento_nunca_aparece_no_resultado()
    {
        var corpo = Exemplo();
        var registro = corpo["data"]![0]!;
        registro["partieCnpjCpf"] = "12345678901";
        registro["transactionName"] = "Mariana Alves";
        registro["transactionAmount"]!["amount"] = "1500.5";
        corpo["data"]!.AsArray().Add(new JsonObject { ["partieCnpjCpf"] = 12345678901 });

        var resultado = Validador().Validar(Resposta(corpo));

        Assert.Equal(Resultado.Invalid, resultado.Resultado);
        var tudo = JsonSerializer.Serialize(resultado);
        Assert.DoesNotContain("12345678901", tudo, StringComparison.Ordinal);
        Assert.DoesNotContain("Mariana", tudo, StringComparison.Ordinal);
        Assert.Contains("1*********1", resultado.PayloadMascarado!, StringComparison.Ordinal);
    }

    [Fact]
    public void Corpo_grande_ou_ausente_por_tamanho()
    {
        var pequeno = new ConfiguracaoDaValidacao(10, ConfiguracaoDaAmostragem.Padrao, ConfiguracaoDaMascara.Padrao);
        Assert.Equal(MotivoNaoValidado.BodyTooLarge, Validador(pequeno).Validar(Resposta(Exemplo())).Motivo);
        Assert.Equal(MotivoNaoValidado.BodyTooLarge, Validador(pequeno).Validar(Resposta(Exemplo()) with { BodyBytes = 1 }).Motivo);
        Assert.Equal(MotivoNaoValidado.BodyTooLarge, Validador().Validar(Resposta(Exemplo()) with { BodyBytes = 3 * 1024 * 1024 }).Motivo);
        var semCorpo = Validador().Validar(Resposta((byte[]?)null) with { BodySkipReason = "corpo_grande_demais", BodyBytes = 0 });
        Assert.Equal((Resultado.NotValidated, MotivoNaoValidado.BodyTooLarge), (semCorpo.Resultado, semCorpo.Motivo));
        Assert.Null(semCorpo.SchemaHash);
    }

    [Fact]
    public void Fora_da_amostra_nao_e_lido()
    {
        var nada = new ConfiguracaoDaValidacao(ConfiguracaoDaValidacao.DoisMegabytes, new ConfiguracaoDaAmostragem([new RegraDeAmostragem(Role.Server, null, 0)]), ConfiguracaoDaMascara.Padrao);
        var resultado = Validador(nada).Validar(Resposta(Encoding.UTF8.GetBytes("não é JSON")));
        Assert.Equal((Resultado.NotValidated, MotivoNaoValidado.SampledOut), (resultado.Resultado, resultado.Motivo));
    }

    [Fact]
    public void Sem_schema_corpo_que_nao_e_json_e_falha_interna()
    {
        Assert.Equal(MotivoNaoValidado.NoSchema, Validador().Validar(Resposta(Exemplo(), versao: "v9")).Motivo);
        var naoJson = Validador().Validar(Resposta(Encoding.UTF8.GetBytes("<html>")));
        Assert.Equal(MotivoNaoValidado.NotJson, naoJson.Motivo);
        Assert.NotNull(naoJson.SchemaHash);
        Assert.Equal(MotivoNaoValidado.NotJson, Validador().Validar(Resposta((byte[]?)null)).Motivo);
        Assert.Equal(MotivoNaoValidado.ValidatorError, Validador(schema: new Quebrado()).Validar(Resposta(Exemplo())).Motivo);
    }

    [Theory]
    [InlineData("""{"data":{"a":1}}""", 1)]
    [InlineData("""{"data":"x"}""", 0)]
    [InlineData("""{"meta":{}}""", 0)]
    [InlineData("[]", 0)]
    public void Registros_de_data(string corpo, int registros) =>
        Assert.Equal(registros, Validador(schema: new SemFalha()).Validar(Resposta(Encoding.UTF8.GetBytes(corpo))).Registros);

    [Fact]
    public void Custo_vem_do_relogio_injetado()
    {
        var relogio = new RelogioQueAnda();
        var resultado = new ValidadorDeResposta(Regua, ConfiguracaoDaValidacao.Padrao, relogio).Validar(Resposta(Exemplo(), versao: "v9"));
        Assert.Equal(250, resultado.CustoMicros);
    }

    private sealed class Quebrado : IValidadorDeSchema
    {
        public IReadOnlyList<FalhaDeSchema> Validar(JsonElement corpo, SchemaDeEndpoint schema) => throw new InvalidOperationException("falha simulada");
    }

    private sealed class SemFalha : IValidadorDeSchema
    {
        public IReadOnlyList<FalhaDeSchema> Validar(JsonElement corpo, SchemaDeEndpoint schema) => [];
    }

    private sealed class RelogioQueAnda : TimeProvider
    {
        private long _agora;

        public override long TimestampFrequency => 1_000_000;

        public override long GetTimestamp() => (_agora += 250) - 250;
    }
}
