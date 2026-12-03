using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Mqd.Servico.Armazenamento;
using Testcontainers.ClickHouse;
using Testcontainers.MongoDb;
using Testcontainers.Redis;
using Testcontainers.Redpanda;

[assembly: AssemblyFixture(typeof(Mqd.Testes.Integracao.Infraestrutura))]

namespace Mqd.Testes.Integracao;

/// <summary>Redpanda, ClickHouse e Redis descartáveis (RNF11). Sem Docker, os testes falham, nunca pulam.</summary>
public sealed class Infraestrutura : IAsyncLifetime
{
    public RedpandaContainer Redpanda { get; } = new RedpandaBuilder("docker.redpanda.com/redpandadata/redpanda:v25.2.9").Build();

    public ClickHouseContainer ClickHouse { get; } = new ClickHouseBuilder("clickhouse/clickhouse-server:25.8").Build();

    public RedisContainer Redis { get; } = new RedisBuilder("redis:7.4").Build();

    public MongoDbContainer Mongo { get; } = new MongoDbBuilder("mongo:8.0").Build();

    public async ValueTask InitializeAsync() => await Task.WhenAll(Redpanda.StartAsync(), ClickHouse.StartAsync(), Redis.StartAsync(), Mongo.StartAsync());

    public async ValueTask DisposeAsync()
    {
        await Redpanda.DisposeAsync();
        await ClickHouse.DisposeAsync();
        await Redis.DisposeAsync();
        await Mongo.DisposeAsync();
    }

    public string UrlDoClickHouse => $"http://{ClickHouse.Hostname}:{ClickHouse.GetMappedPublicPort(8123)}/";
}

/// <summary>O Validador MQD inteiro, com os quatro papéis, contra a infraestrutura descartável.</summary>
internal sealed class FabricaCompleta(Infraestrutura infra, string banco) : WebApplicationFactory<Mqd.Host.MarcaDoHost>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Mqd:Papeis", "ingestor,worker,avaliador,api");
        builder.UseSetting("Mqd:Mongo:Conexao", infra.Mongo.GetConnectionString());
        builder.UseSetting("Mqd:Mongo:Banco", banco);
        builder.UseSetting("Mqd:Indicadores:AmbienteDaPrevia", "local");
        builder.UseSetting("Mqd:TokenDeServico", EventosDeTeste.Token);
        builder.UseSetting("Mqd:GravarPseudonimos", "true");
        builder.UseSetting("Mqd:Kafka:Servidores", infra.Redpanda.GetBootstrapAddress());
        builder.UseSetting("Mqd:Kafka:TopicoDeRespostas", $"{banco}.resposta.capturada");
        builder.UseSetting("Mqd:Kafka:TopicoDePaginacoes", $"{banco}.paginacao.concluida");
        builder.UseSetting("Mqd:Kafka:TopicoDoLogDeIngestao", $"{banco}.log-ingestao");
        builder.UseSetting("Mqd:Kafka:Grupo", $"{banco}-validacao");
        builder.UseSetting("Mqd:Redis:Conexao", infra.Redis.GetConnectionString());
        builder.UseSetting("Mqd:Redis:Prefixo", $"{banco}:");
        builder.UseSetting("Mqd:ClickHouse:Url", infra.UrlDoClickHouse);
        builder.UseSetting("Mqd:ClickHouse:Usuario", ClickHouseBuilder.DefaultUsername);
        builder.UseSetting("Mqd:ClickHouse:Senha", ClickHouseBuilder.DefaultPassword);
        builder.UseSetting("Mqd:ClickHouse:Banco", banco);
        builder.UseSetting("Mqd:Worker:EsperaMaxima", "00:00:00.200");
    }

    public HttpClient Cliente()
    {
        var cliente = CreateClient();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", EventosDeTeste.Token);
        cliente.DefaultRequestHeaders.Add("X-Correlation-Id", "teste");
        cliente.DefaultRequestHeaders.Add("X-Usuario", "paula");
        cliente.DefaultRequestHeaders.Add("X-Perfil", "atendimento");
        return cliente;
    }
}

public sealed class FatiaDePontaAPontaTests(Infraestrutura infra)
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    private static async Task<JsonNode> Esperar(HttpClient cliente, string caminho, Func<HttpResponseMessage, bool> pronto)
    {
        var limite = DateTime.UtcNow.AddSeconds(90);
        while (true)
        {
            using var resposta = await cliente.GetAsync(new Uri(caminho, UriKind.Relative), Cancelamento);
            if (pronto(resposta))
            {
                return JsonNode.Parse(await resposta.Content.ReadAsStringAsync(Cancelamento))!;
            }

            Assert.True(DateTime.UtcNow < limite, $"{caminho} não ficou pronto: {(int)resposta.StatusCode}");
            await Task.Delay(500, Cancelamento);
        }
    }

    [Fact]
    public async Task Do_lote_do_coletor_ao_erro_na_api()
    {
        await using var fabrica = new FabricaCompleta(infra, "mqd_fatia");
        using var cliente = fabrica.Cliente();
        var invalida = EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido());
        var valida = EventosDeTeste.Resposta();
        var id = invalida["fapiInteractionId"]!.GetValue<string>();

        // Corpo fora do schema é aceito (ingestao.feature).
        using var envio = await cliente.PostAsync(new Uri("/ingestao/v1/resposta.capturada", UriKind.Relative), EventosDeTeste.Lote(invalida, valida), Cancelamento);
        Assert.Equal(HttpStatusCode.Accepted, envio.StatusCode);

        var detalhe = await Esperar(cliente, $"/api/v1/validacoes/{id}", r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal("invalid", detalhe["resultado"]!.GetValue<string>());
        Assert.Equal(1, detalhe["errosSchema"]!.GetValue<int>());
        Assert.Equal("accounts", detalhe["family"]!.GetValue<string>());
        Assert.Matches("^[0-9a-f]{8}$", detalhe["regua"]!["schemaHash"]!.GetValue<string>());
        var erro = detalhe["erros"]![0]!;
        Assert.Equal(("schema", "data.transactionAmount.amount", "pattern", "1500.5"), (erro["origemRegra"]!.GetValue<string>(), erro["campo"]!.GetValue<string>(), erro["tipoOficial"]!.GetValue<string>(), erro["valorMascarado"]!.GetValue<string>()));

        // Do campo à resposta (investigacao.feature): o erro com a primeira e a última vez e a primeira evidência.
        var erros = await Esperar(cliente, $"/api/v1/erros?role=CLIENT&contraparte={EventosDeTeste.BancoBeta}", r => r.StatusCode == HttpStatusCode.OK);
        var item = Assert.Single(erros["itens"]!.AsArray());
        Assert.Equal(id, item!["primeiraEvidencia"]!.GetValue<string>());
        Assert.Equal("novo", item["estado"]!.GetValue<string>());
        Assert.NotNull(item["primeiraVez"]);
        Assert.NotNull(item["ultimaVez"]);

        // Busca do Atendimento pelo pseudônimo e pelo consentimento (M-03).
        var agora = DateTimeOffset.UtcNow;
        using var porDocumento = await cliente.PostAsJsonAsync(new Uri("/api/v1/validacoes/consultas", UriKind.Relative), new
        {
            documentHashes = new[] { new { hash = new string('a', 64), hmacKeyVersion = "local-1" } },
            de = agora.AddDays(-1),
            ate = agora.AddMinutes(1),
        }, Cancelamento);
        var itens = JsonNode.Parse(await porDocumento.Content.ReadAsStringAsync(Cancelamento))!["itens"]!.AsArray();
        Assert.Equal(2, itens.Count);
        Assert.Contains(itens, i => i!["resultado"]!.GetValue<string>() == "invalid" && i["serverOrgId"]!.GetValue<string>() == EventosDeTeste.BancoBeta);

        // Sem token, 401; rota de spec seguinte, 501; validação inexistente, 404.
        using var anonimo = fabrica.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.GetAsync(new Uri($"/api/v1/validacoes/{id}", UriKind.Relative), Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.NotImplemented, (await cliente.GetAsync(new Uri("/api/v1/reprocessamentos", UriKind.Relative), Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync(new Uri($"/api/v1/validacoes/{Guid.NewGuid()}", UriKind.Relative), Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync(new Uri("/saude/pronto", UriKind.Relative), Cancelamento)).StatusCode);
    }

    [Fact]
    public async Task Mesmo_id_nos_dois_papeis_pede_role()
    {
        await using var fabrica = new FabricaCompleta(infra, "mqd_papeis");
        using var cliente = fabrica.Cliente();
        var id = Guid.NewGuid().ToString();
        using var envio = await cliente.PostAsync(
            new Uri("/ingestao/v1/resposta.capturada", UriKind.Relative),
            EventosDeTeste.Lote(EventosDeTeste.Resposta(fapiInteractionId: id), EventosDeTeste.Resposta(fapiInteractionId: id, role: "SERVER")),
            Cancelamento);
        Assert.Equal(HttpStatusCode.Accepted, envio.StatusCode);

        await Esperar(cliente, $"/api/v1/validacoes/{id}", r => r.StatusCode == HttpStatusCode.Conflict);
        var servidor = await Esperar(cliente, $"/api/v1/validacoes/{id}?role=SERVER", r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal("valid", servidor["resultado"]!.GetValue<string>());
        Assert.Equal(EventosDeTeste.Receptora, servidor["clientOrgId"]!.GetValue<string>());
    }

    [Fact]
    public async Task Paginacao_incoerente_marca_a_primeira_pagina()
    {
        await using var fabrica = new FabricaCompleta(infra, "mqd_paginas");
        using var cliente = fabrica.Cliente();
        var primeira = EventosDeTeste.Resposta();
        var id = primeira["fapiInteractionId"]!.GetValue<string>();
        using var paginas = await cliente.PostAsync(new Uri("/ingestao/v1/resposta.capturada", UriKind.Relative), EventosDeTeste.Lote(primeira), Cancelamento);
        Assert.Equal(HttpStatusCode.Accepted, paginas.StatusCode);
        await Esperar(cliente, $"/api/v1/validacoes/{id}", r => r.StatusCode == HttpStatusCode.OK);

        var paginacao = EventosDeTeste.Paginacao();
        paginacao["firstFapiInteractionId"] = id;
        paginacao["pages"]![0]!["totalRecordsDeclared"] = 9;
        using var resumo = await cliente.PostAsync(new Uri("/ingestao/v1/paginacao.concluida", UriKind.Relative), EventosDeTeste.Lote(paginacao), Cancelamento);
        Assert.Equal(HttpStatusCode.Accepted, resumo.StatusCode);

        var detalhe = await Esperar(cliente, $"/api/v1/validacoes/{id}", r => r.StatusCode == HttpStatusCode.OK && r.Content.ReadAsStringAsync().Result.Contains("meta.totalRecords", StringComparison.Ordinal));
        Assert.Equal(("invalid", 1, 0), (detalhe["resultado"]!.GetValue<string>(), detalhe["errosNegocio"]!.GetValue<int>(), detalhe["errosSchema"]!.GetValue<int>()));
    }

    [Fact]
    public async Task Migracoes_sao_aplicadas_uma_vez()
    {
        await using var fabrica = new FabricaCompleta(infra, "mqd_migracoes");
        var cliente = fabrica.Services.GetRequiredService<ClienteClickHouse>();
        await fabrica.Services.GetRequiredService<AplicacaoDasMigracoes>().Pronto.WaitAsync(TimeSpan.FromSeconds(60), Cancelamento);

        Assert.Empty(await Migracoes.Aplicar(cliente, new Mqd.Servico.OpcoesDoClickHouse(), Cancelamento));
        var versoes = await cliente.Consultar("SELECT versao FROM mqd_migracoes.migracoes ORDER BY versao", new Dictionary<string, string>(), Cancelamento);
        Assert.Equal([1L, 2L, 3L, 4L, 5L, 6L, 7L, 8L, 9L, 10L, 11L, 12L], versoes.Select(v => ClienteClickHouse.Inteiro(v["versao"])));
    }
}
