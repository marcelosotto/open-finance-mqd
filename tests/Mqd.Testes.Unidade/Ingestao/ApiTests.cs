using System.Text.Json.Nodes;
using Mqd.Servico;
using Mqd.Servico.Api;

namespace Mqd.Testes.Unidade.Ingestao;

public sealed class ApiTests
{
    private static JsonObject Consulta(string criterio, JsonNode valor) => new()
    {
        [criterio] = valor,
        ["de"] = "2026-12-01T00:00:00.000Z",
        ["ate"] = "2026-12-02T00:00:00.000Z",
    };

    [Fact]
    public void Consulta_com_um_criterio_e_janela_valida()
    {
        var (criterio, erros, indisponivel) = RotasDaApi.ConferenciaDaConsulta.Conferir(Consulta("consentId", "c-1"), pseudonimosLigados: false);
        Assert.False(indisponivel);
        Assert.Empty(erros);
        Assert.Equal(("consentId", "c-1", 100, 0), (criterio!.Tipo, criterio.Valores[0], criterio.Limite, criterio.Deslocamento));

        var hashes = Consulta("documentHashes", new JsonArray(new JsonObject { ["hash"] = "h", ["hmacKeyVersion"] = "local-1" }));
        hashes["role"] = "CLIENT";
        hashes["limite"] = 5;
        hashes["cursor"] = RotasDaApi.Cursor(10);
        var (porHash, _, _) = RotasDaApi.ConferenciaDaConsulta.Conferir(hashes, pseudonimosLigados: true);
        Assert.Equal(("documentHashes", "h|local-1", "CLIENT", 5, 10), (porHash!.Tipo, porHash.Valores[0], porHash.Role, porHash.Limite, porHash.Deslocamento));
    }

    [Fact]
    public void Pseudonimo_com_a_gravacao_desligada_fica_indisponivel()
    {
        var conta = Consulta("accountHashes", new JsonArray(new JsonObject { ["hash"] = "h", ["hmacKeyVersion"] = "v" }));
        Assert.True(RotasDaApi.ConferenciaDaConsulta.Conferir(conta, pseudonimosLigados: false).Indisponivel);
    }

    public static TheoryData<string> Invalidas => new()
    {
        """{"de":"2026-12-01T00:00:00Z","ate":"2026-12-02T00:00:00Z"}""",
        """{"consentId":"a","fapiInteractionId":"b","de":"2026-12-01T00:00:00Z","ate":"2026-12-02T00:00:00Z"}""",
        """{"consentId":"","de":"2026-12-01T00:00:00Z","ate":"2026-12-02T00:00:00Z"}""",
        """{"consentId":"a","de":"ontem","ate":"2026-12-02T00:00:00Z"}""",
        """{"consentId":"a","de":"2026-01-01T00:00:00Z","ate":"2026-12-02T00:00:00Z"}""",
        """{"consentId":"a","de":"2026-12-02T00:00:00Z","ate":"2026-12-01T00:00:00Z"}""",
        """{"consentId":"a","de":"2026-12-01T00:00:00Z","ate":"2026-12-02T00:00:00Z","role":"OUTRO"}""",
        """{"consentId":"a","de":"2026-12-01T00:00:00Z","ate":"2026-12-02T00:00:00Z","limite":501}""",
        """{"consentId":"a","de":"2026-12-01T00:00:00Z","ate":"2026-12-02T00:00:00Z","cursor":"???"}""",
        """{"documentHashes":[],"de":"2026-12-01T00:00:00Z","ate":"2026-12-02T00:00:00Z"}""",
        """{"documentHashes":[{"hash":"h"}],"de":"2026-12-01T00:00:00Z","ate":"2026-12-02T00:00:00Z"}""",
    };

    [Theory]
    [MemberData(nameof(Invalidas))]
    public void Consulta_invalida_volta_com_os_erros(string corpo)
    {
        var (criterio, erros, indisponivel) = RotasDaApi.ConferenciaDaConsulta.Conferir(JsonNode.Parse(corpo)!.AsObject(), pseudonimosLigados: true);
        Assert.Null(criterio);
        Assert.NotEmpty(erros);
        Assert.False(indisponivel);
    }

    [Fact]
    public void Cursor_opaco_e_reversivel()
    {
        Assert.Equal(0, RotasDaApi.DeslocamentoDo(null));
        Assert.Equal(300, RotasDaApi.DeslocamentoDo(RotasDaApi.Cursor(300)));
        Assert.Null(RotasDaApi.DeslocamentoDo("AAAAAAAAAAA="));
        Assert.Null(RotasDaApi.DeslocamentoDo(RotasDaApi.Cursor(-1)));
    }

    [Fact]
    public void Papeis_e_topicos_pela_configuracao()
    {
        var opcoes = new OpcoesDoMqd { Papeis = "worker, API" };
        Assert.True(opcoes.Tem("api"));
        Assert.False(opcoes.Tem("ingestor"));
        Assert.Equal("mqd.paginacao.concluida", opcoes.Kafka.Topico("paginacao.concluida"));
        Assert.Equal("mqd.resposta.capturada", opcoes.Kafka.Topico("resposta.capturada"));
    }
}
