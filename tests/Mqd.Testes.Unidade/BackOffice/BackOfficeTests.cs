using System.Net;
using System.Text.Json.Nodes;

namespace Mqd.Testes.Unidade.BackOffice;

public sealed class BackOfficeTests : IDisposable
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 10, 14, 5, 0, TimeSpan.Zero);
    private readonly ApiEmMemoria _api = new(Agora);

    public void Dispose() => _api.Dispose();

    private static Dictionary<string, string> Engenharia(string? motivo = "chamado") =>
        motivo is null ? new() { ["X-Perfil"] = "engenharia" } : new() { ["X-Perfil"] = "engenharia", ["X-Motivo"] = motivo };

    private static JsonObject Pedido(string? acessoId = null, string justificativa = "investigar o defeito") =>
        new() { ["acessoId"] = acessoId ?? Guid.NewGuid().ToString(), ["justificativa"] = justificativa };

    [Fact]
    public async Task Quem_pede_e_obrigatorio_e_a_correlacao_ausente_e_gerada()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.Pedir(HttpMethod.Get, "/api/v1/alertas", null, new Dictionary<string, string> { ["X-Usuario"] = "" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.Pedir(HttpMethod.Get, "/api/v1/alertas", null, new Dictionary<string, string> { ["X-Perfil"] = "diretoria" })).Status);
        var (status, _, resposta) = await _api.Pedir(HttpMethod.Get, "/api/v1/alertas", null, new Dictionary<string, string> { ["X-Correlation-Id"] = "" });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(Guid.TryParse(resposta.Headers.GetValues("X-Correlation-Id").Single(), out _));
        Assert.Equal("c-1", (await _api.Pedir(HttpMethod.Get, "/api/v1/alertas")).Resposta.Headers.GetValues("X-Correlation-Id").Single());
    }

    [Fact]
    public async Task Motivo_codificado_por_percentual_chega_decodificado_ao_historico()
    {
        _api.Avaliacao.Opcoes.AcessoAoCorpoBruto = true;
        var evento = EventosDeTeste.Resposta();
        await _api.Gravar(Agora.AddHours(-1), evento);

        await _api.Pedir(HttpMethod.Post, $"/api/v1/respostas/{evento["fapiInteractionId"]}/corpo-bruto", Pedido(), Engenharia(Uri.EscapeDataString("análise do incidente")));

        var item = Assert.Single((await _api.Pedir(HttpMethod.Get, "/api/v1/configuracao/historico")).Corpo!["itens"]!.AsArray())!;
        Assert.Equal("análise do incidente", item["motivo"]!.GetValue<string>());
        Assert.Equal("100%", Mqd.Servico.Api.QuemPede.Decodificado("100%"));
    }

    [Fact]
    public async Task Corpo_bruto_ligado_recusa_sem_motivo_sem_justificativa_e_sem_resposta()
    {
        _api.Avaliacao.Opcoes.AcessoAoCorpoBruto = true;
        var evento = EventosDeTeste.Resposta();
        await _api.Gravar(Agora.AddDays(-10), evento);
        var caminho = $"/api/v1/respostas/{evento["fapiInteractionId"]}/corpo-bruto";
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.Pedir(HttpMethod.Post, caminho, Pedido(), Engenharia(null))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.Pedir(HttpMethod.Post, $"{caminho}?role=OUTRO", Pedido(), Engenharia())).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _api.Pedir(HttpMethod.Post, caminho, Pedido("nao-e-uuid"), Engenharia())).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _api.Pedir(HttpMethod.Post, caminho, Pedido(justificativa: "curta"), Engenharia())).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _api.Pedir(HttpMethod.Post, caminho, new JsonArray(), Engenharia())).Status);
        Assert.Empty((await _api.Pedir(HttpMethod.Get, "/api/v1/configuracao/historico")).Corpo!["itens"]!.AsArray());

        Assert.Equal(HttpStatusCode.NotFound, (await _api.Pedir(HttpMethod.Post, $"/api/v1/respostas/{Guid.NewGuid()}/corpo-bruto", Pedido(), Engenharia())).Status);
        Assert.Equal(HttpStatusCode.Gone, (await _api.Pedir(HttpMethod.Post, caminho, Pedido(), Engenharia())).Status);
        Assert.Single((await _api.Pedir(HttpMethod.Get, "/api/v1/configuracao/historico")).Corpo!["itens"]!.AsArray());

        var id = Guid.NewGuid().ToString();
        await _api.Gravar(Agora.AddHours(-1), EventosDeTeste.Resposta(fapiInteractionId: id), EventosDeTeste.Resposta(fapiInteractionId: id, role: "SERVER"));
        Assert.Equal(HttpStatusCode.Conflict, (await _api.Pedir(HttpMethod.Post, $"/api/v1/respostas/{id}/corpo-bruto", Pedido(), Engenharia())).Status);
        var texto = EventosDeTeste.Resposta();
        texto["body"] = "não é json";
        await _api.Gravar(Agora.AddHours(-1), texto);
        var (status, corpo, _) = await _api.Pedir(HttpMethod.Post, $"/api/v1/respostas/{texto["fapiInteractionId"]}/corpo-bruto", Pedido(), Engenharia());
        Assert.Equal((HttpStatusCode.OK, "não é json"), (status, corpo!["corpo"]!.GetValue<string>()));
    }

    [Fact]
    public async Task O_contrato_e_o_swagger_saem_sem_credencial()
    {
        var (status, _, resposta) = await _api.Enviar(HttpMethod.Get, Mqd.Servico.Api.Contrato.Caminho, null, comToken: false);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.StartsWith("openapi: 3.1.0", await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await _api.Enviar(HttpMethod.Get, "/swagger/index.html", null, comToken: false)).Status);
    }
}
