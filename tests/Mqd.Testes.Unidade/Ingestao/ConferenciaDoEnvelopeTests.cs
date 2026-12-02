using System.Text.Json;
using System.Text.Json.Nodes;
using Mqd.Dominio.Ingestao;

namespace Mqd.Testes.Unidade.Ingestao;

public sealed class ConferenciaDoEnvelopeTests
{
    private static JsonObject Valido() => EventosDeTeste.Resposta(new JsonObject { ["data"] = new JsonArray() });

    private static string? Conferir(JsonNode evento, string rota = TiposDeEvento.RespostaCapturada) =>
        ConferenciaDoEnvelope.Conferir(JsonDocument.Parse(evento.ToJsonString()).RootElement, rota);

    [Fact]
    public void Evento_completo_e_aceito_mesmo_com_corpo_fora_do_schema_e_campo_desconhecido()
    {
        var evento = EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido());
        evento["campoDeUmaMinorNova"] = 1;
        Assert.Null(Conferir(evento));
        Assert.Null(Conferir(EventosDeTeste.Paginacao(), TiposDeEvento.PaginacaoConcluida));
    }

    public static TheoryData<string, string?, string?> Recusas => new()
    {
        { "role", null, "role ausente" },
        { "role", "\"OUTRO\"", "role inválido" },
        { "eventId", "\"nao-e-uuid\"", "eventId inválido" },
        { "producedAt", "\"2026-12-02T10:00:00Z\"", "producedAt inválido" },
        { "schemaVersion", "\"1.0.0\"", "versão do contrato não suportada" },
        { "schemaVersion", "\"0.4.9\"", "versão do contrato não suportada" },
        { "schemaVersion", "\"versao\"", "versão do contrato não suportada" },
        { "source", "\"outro\"", "source inválido" },
        { "eventType", "\"paginacao.concluida\"", "eventType diferente da rota" },
        { "httpMethod", "\"POST\"", "método fora de GET" },
        { "statusCode", "429", "status fora de 2XX" },
        { "statusCode", "199", "status fora de 2XX" },
        { "statusCode", "null", "status fora de 2XX" },
        { "statusCode", "\"200\"", "statusCode inválido" },
        { "page", "0", "page ou bodyBytes inválido" },
        { "bodyBytes", "-1", "page ou bodyBytes inválido" },
        { "bodyBytes", "1.5", "bodyBytes inválido" },
        { "body", null, "body ausente" },
        { "documentHash", "\"abc\"", "documentHash inválido" },
        { "hmacKeyVersion", null, "hmacKeyVersion ausente" },
        { "cpf", "\"12345678901\"", "campo fora do contrato" },
        { "receivedFapiInteractionId", "\"x\"", "receivedFapiInteractionId inválido" },
        { "query", "1", "query inválido" },
        { "correlationId", "1", "correlationId inválido" },
        { "environment", "\"\"", "environment inválido" },
        { "environment", "1", "environment inválido" },
        { "endpoint", "1", "endpoint inválido" },
        { "fapiInteractionId", "1", "fapiInteractionId inválido" },
        { "receivedFapiInteractionId", "1", "receivedFapiInteractionId inválido" },
        { "timestamp", "1", "timestamp inválido" },
        { "documentHash", "1", "documentHash inválido" },
        { "page", "\"1\"", "page inválido" },
        { "statusCode", "99999999999", "statusCode inválido" },
        { "bodyBytes", "99999999999999999999", "bodyBytes inválido" },
        { "receivedFapiInteractionId", "\"aaaaaaaa-1111-4111-8111-111111111111\"", null },
        { "receivedFapiInteractionId", "\"\"", null },
    };

    [Theory]
    [MemberData(nameof(Recusas))]
    public void Envelope_fora_do_contrato_e_recusado_com_o_motivo(string campo, string? valor, string? motivo)
    {
        var evento = Valido();
        if (valor is null)
        {
            evento.Remove(campo);
        }
        else
        {
            evento[campo] = JsonNode.Parse(valor);
        }

        Assert.Equal(motivo, Conferir(evento));
    }

    [Fact]
    public void Casos_de_borda()
    {
        Assert.Equal("evento não é objeto", Conferir(new JsonArray()));
        var semCorpo = Valido();
        semCorpo.Remove("body");
        semCorpo["bodySkipReason"] = "corpo_grande_demais";
        Assert.Null(Conferir(semCorpo));
        var nulo = Valido();
        nulo["consentId"] = null;
        nulo["documentHash"] = "";
        nulo.Remove("hmacKeyVersion");
        Assert.Null(Conferir(nulo));
        var conta = Valido();
        conta.Remove("documentHash");
        conta["accountHash"] = new string('b', 64);
        Assert.Null(Conferir(conta));
        conta.Remove("hmacKeyVersion");
        Assert.Equal("hmacKeyVersion ausente", Conferir(conta));
        Assert.Null(Conferir(Valido().Also(e => e["schemaVersion"] = "0.6.1")));
    }

    [Fact]
    public void Paginacao_fora_do_contrato()
    {
        var semPaginas = EventosDeTeste.Paginacao();
        semPaginas["pages"] = new JsonArray();
        Assert.Equal("pages vazio", Conferir(semPaginas, TiposDeEvento.PaginacaoConcluida));
        var servidor = EventosDeTeste.Paginacao();
        servidor["role"] = "SERVER";
        Assert.Equal("role inválido", Conferir(servidor, TiposDeEvento.PaginacaoConcluida));
        var semLista = EventosDeTeste.Paginacao();
        semLista["pages"] = 1;
        Assert.Equal("pages inválido", Conferir(semLista, TiposDeEvento.PaginacaoConcluida));
        var semCorrelacao = EventosDeTeste.Paginacao();
        semCorrelacao.Remove("correlationId");
        Assert.Equal("correlationId ausente", Conferir(semCorrelacao, TiposDeEvento.PaginacaoConcluida));
    }

    [Fact]
    public void Chave_de_particao_por_papel_contraparte_e_endpoint()
    {
        static string Chave(JsonNode e) => ChaveDaParticao.De(JsonDocument.Parse(e.ToJsonString()).RootElement);
        Assert.Equal($"CLIENT|{EventosDeTeste.BancoBeta}|{EventosDeTeste.Transacoes}", Chave(Valido()));
        Assert.Equal($"SERVER|{EventosDeTeste.Receptora}|{EventosDeTeste.Transacoes}", Chave(Valido().Also(e => e["role"] = "SERVER")));
        Assert.Equal("||", Chave(new JsonObject { ["role"] = 1 }));
    }
}

internal static class ExtensoesDeTeste
{
    public static JsonObject Also(this JsonObject objeto, Action<JsonObject> mudar)
    {
        mudar(objeto);
        return objeto;
    }
}
