using System.Net;
using System.Text.Json.Nodes;
using Mqd.Regua.Geracao;
using Mqd.Servico.Api;

namespace Mqd.Testes.Unidade.Configuracao;

public sealed class RotasDaConfiguracaoTests : IDisposable
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 10, 14, 5, 0, TimeSpan.Zero);
    private readonly ApiEmMemoria _api = new(Agora, ConfiguracaoTests.ReguaComId(FormatoDaRegua.Embutida(), "e5f6a7b8"));

    public void Dispose() => _api.Dispose();

    private static Dictionary<string, string> Escrita(string? ifMatch, string? motivo = "ajuste do semáforo")
    {
        var cabecalhos = new Dictionary<string, string> { ["X-Aprovador"] = "bruno", ["X-Proposta-Id"] = "p-1" };
        if (ifMatch is not null)
        {
            cabecalhos["If-Match"] = ifMatch;
        }

        if (motivo is not null)
        {
            cabecalhos["X-Motivo"] = motivo;
        }

        return cabecalhos;
    }

    private static JsonObject Semaforo(double verde, double amarelo) => new() { ["verde"] = verde, ["amarelo"] = amarelo, ["coberturaMinima"] = 0.8, ["validadasMinimas"] = 30 };

    [Fact]
    public async Task Le_a_secao_com_o_etag_e_troca_com_historico()
    {
        var (status, secao, resposta) = await _api.Pedir(HttpMethod.Get, "/api/v1/configuracao/semaforo");
        Assert.Equal((HttpStatusCode.OK, "\"v0\"", 0.99), (status, resposta.Headers.ETag!.Tag, secao!["verde"]!.GetValue<double>()));

        var (trocada, nova, depois) = await _api.Pedir(HttpMethod.Put, "/api/v1/configuracao/semaforo", Semaforo(0.98, 0.95), Escrita("\"v0\""));
        Assert.Equal((HttpStatusCode.OK, "\"v1\"", 0.98), (trocada, depois.Headers.ETag!.Tag, nova!["verde"]!.GetValue<double>()));
        Assert.Equal(0.98, _api.Vigente.Atual.Semaforo.Verde);

        var (_, historico, _) = await _api.Pedir(HttpMethod.Get, "/api/v1/configuracao/historico?secao=semaforo");
        var item = Assert.Single(historico!["itens"]!.AsArray())!;
        Assert.Equal(("configuracao", "semaforo", "tiago", "bruno", "p-1", "ajuste do semáforo", "c-1"), (item["tipo"]!.GetValue<string>(), item["secao"]!.GetValue<string>(), item["usuario"]!.GetValue<string>(), item["aprovador"]!.GetValue<string>(), item["propostaId"]!.GetValue<string>(), item["motivo"]!.GetValue<string>(), item["correlationId"]!.GetValue<string>()));
        Assert.Equal((0.99, 0.98), (item["antes"]!["verde"]!.GetValue<double>(), item["depois"]!["verde"]!.GetValue<double>()));
    }

    [Fact]
    public async Task Escritas_recusadas_nao_mudam_nada()
    {
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await _api.Pedir(HttpMethod.Put, "/api/v1/configuracao/amostragem", new JsonObject(), Escrita(null))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.Pedir(HttpMethod.Put, "/api/v1/configuracao/semaforo", Semaforo(0.98, 0.95), Escrita("\"v0\"", motivo: null))).Status);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await _api.Pedir(HttpMethod.Put, "/api/v1/configuracao/retencao", new JsonObject(), Escrita("\"v0\""))).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Pedir(HttpMethod.Put, "/api/v1/configuracao/outra", new JsonObject(), Escrita("\"v0\""))).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Pedir(HttpMethod.Get, "/api/v1/configuracao/outra")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.Pedir(HttpMethod.Put, "/api/v1/configuracao/semaforo", new JsonArray(), Escrita("\"v0\""))).Status);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await _api.Pedir(HttpMethod.Put, "/api/v1/configuracao/semaforo", Semaforo(0.98, 0.95), Escrita("\"v7\""))).Status);

        var (status, problema, _) = await _api.Pedir(HttpMethod.Put, "/api/v1/configuracao/semaforo", Semaforo(0.99, 0.94), Escrita("W/\"v0\""));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        Assert.Equal("amarelo", Assert.Single(problema!["errors"]!.AsArray())!["campo"]!.GetValue<string>());
        Assert.Equal(0.95, _api.Vigente.Atual.Semaforo.Amarelo);
        Assert.Empty((await _api.Pedir(HttpMethod.Get, "/api/v1/configuracao/historico")).Corpo!["itens"]!.AsArray());
    }

    [Fact]
    public async Task Duas_escritas_com_a_mesma_versao_so_a_primeira_grava()
    {
        Assert.Equal(HttpStatusCode.OK, (await _api.Pedir(HttpMethod.Put, "/api/v1/configuracao/semaforo", Semaforo(0.98, 0.95), Escrita("\"v0\""))).Status);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await _api.Pedir(HttpMethod.Put, "/api/v1/configuracao/semaforo", Semaforo(0.97, 0.95), Escrita("\"v0\""))).Status);
        Assert.Equal(0.98, _api.Vigente.Atual.Semaforo.Verde);
        Assert.Equal(-1, RotasDaConfiguracao.VersaoDo("qualquer"));
    }

    [Fact]
    public async Task Historico_pagina_e_recusa_parametro_invalido()
    {
        await _api.Pedir(HttpMethod.Put, "/api/v1/configuracao/semaforo", Semaforo(0.98, 0.95), Escrita("\"v0\""));
        await _api.Pedir(HttpMethod.Put, "/api/v1/configuracao/mascara", new JsonObject { ["atributos"] = new JsonArray("companyCnpj", "email") }, Escrita("\"v0\""));
        var (_, primeira, _) = await _api.Pedir(HttpMethod.Get, "/api/v1/configuracao/historico?limite=1");
        Assert.Equal("mascara", Assert.Single(primeira!["itens"]!.AsArray())!["secao"]!.GetValue<string>());
        var cursor = primeira["proximoCursor"]!.GetValue<string>();
        var (_, segunda, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/configuracao/historico?limite=1&cursor={Uri.EscapeDataString(cursor)}");
        Assert.Equal("semaforo", Assert.Single(segunda!["itens"]!.AsArray())!["secao"]!.GetValue<string>());
        Assert.Null(segunda["proximoCursor"]);
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.Pedir(HttpMethod.Get, "/api/v1/configuracao/historico?limite=0")).Status);
    }

    [Fact]
    public async Task Ativa_a_regua_do_catalogo_com_historico()
    {
        var embutida = FormatoDaRegua.Embutida().ReguaId;
        var (_, lista, _) = await _api.Pedir(HttpMethod.Get, "/api/v1/reguas");
        var itens = lista!["itens"]!.AsArray();
        Assert.Equal(2, itens.Count);
        Assert.True(itens.Single(i => i!["reguaId"]!.GetValue<string>() == embutida)!["ativa"]!.GetValue<bool>());
        Assert.Equal("\"v0\"", itens[0]!["versao"]!.GetValue<string>());

        Assert.Equal(HttpStatusCode.NotFound, (await _api.Pedir(HttpMethod.Post, "/api/v1/reguas/nenhuma/ativacao", null, Escrita("\"v0\""))).Status);
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await _api.Pedir(HttpMethod.Post, "/api/v1/reguas/e5f6a7b8/ativacao", null, Escrita(null))).Status);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await _api.Pedir(HttpMethod.Post, "/api/v1/reguas/e5f6a7b8/ativacao", null, Escrita("\"v3\""))).Status);

        var (status, ativa, resposta) = await _api.Pedir(HttpMethod.Post, "/api/v1/reguas/e5f6a7b8/ativacao", null, Escrita("\"v0\"", "régua nova"));
        Assert.Equal((HttpStatusCode.OK, "\"v1\"", true), (status, resposta.Headers.ETag!.Tag, ativa!["ativa"]!.GetValue<bool>()));
        Assert.NotNull(ativa["ativadaEm"]);
        Assert.Equal("e5f6a7b8", _api.Vigente.Regua.ReguaId);
        var historico = (await _api.Pedir(HttpMethod.Get, "/api/v1/configuracao/historico")).Corpo!["itens"]!.AsArray();
        var registro = Assert.Single(historico)!;
        Assert.Equal(("regua", embutida, "e5f6a7b8"), (registro["tipo"]!.GetValue<string>(), registro["antes"]!["reguaId"]!.GetValue<string>(), registro["depois"]!["reguaId"]!.GetValue<string>()));
    }
}
