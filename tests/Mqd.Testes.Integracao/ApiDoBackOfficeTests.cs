using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Mqd.Servico;

namespace Mqd.Testes.Integracao;

/// <summary>Spec 010 de ponta a ponta: a busca pela busca_validacoes no ClickHouse e o corpo bruto lido do Kafka.</summary>
public sealed class ApiDoBackOfficeTests(Infraestrutura infra)
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Busca_por_pseudonimo_pela_tabela_e_corpo_bruto_do_log()
    {
        await using var fabrica = new FabricaCompleta(infra, "mqd_backoffice");
        using var cliente = fabrica.Cliente();
        var hash = new string('d', 64);
        var conta = new string('e', 64);
        var evento = EventosDeTeste.Resposta();
        evento["documentHash"] = hash;
        evento["accountHash"] = conta;
        var id = evento["fapiInteractionId"]!.GetValue<string>();
        using var envio = await cliente.PostAsync(new Uri("/ingestao/v1/resposta.capturada", UriKind.Relative), EventosDeTeste.Lote(evento), Cancelamento);
        Assert.Equal(HttpStatusCode.Accepted, envio.StatusCode);
        await Esperar(cliente, $"/api/v1/validacoes/{id}");

        var de = DateTimeOffset.UtcNow.AddDays(-1).ToString("O");
        var ate = DateTimeOffset.UtcNow.AddDays(1).ToString("O");
        foreach (var (criterio, valor) in new (string, JsonNode)[]
        {
            ("documentHashes", new JsonArray(new JsonObject { ["hash"] = hash, ["hmacKeyVersion"] = "local-1" })),
            ("accountHashes", new JsonArray(new JsonObject { ["hash"] = conta, ["hmacKeyVersion"] = "local-1" })),
            ("consentId", "urn:banco-beta:consentimento-1"),
            ("fapiInteractionId", id),
        })
        {
            var consulta = new JsonObject { [criterio] = valor, ["de"] = de, ["ate"] = ate };
            using var resposta = await cliente.PostAsync(new Uri("/api/v1/validacoes/consultas", UriKind.Relative), new StringContent(consulta.ToJsonString(), Encoding.UTF8, "application/json"), Cancelamento);
            var corpo = JsonNode.Parse(await resposta.Content.ReadAsStringAsync(Cancelamento))!;
            Assert.True(corpo["itens"]!.AsArray().Any(i => i!["fapiInteractionId"]!.GetValue<string>() == id), $"{criterio}: {corpo.ToJsonString()}");
        }

        fabrica.Services.GetRequiredService<OpcoesDoMqd>().AcessoAoCorpoBruto = true;
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/v1/respostas/{id}/corpo-bruto", UriKind.Relative))
        {
            Content = new StringContent(new JsonObject { ["acessoId"] = Guid.NewGuid().ToString(), ["justificativa"] = "investigar o defeito" }.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        pedido.Headers.Remove("X-Perfil");
        pedido.Headers.Add("X-Perfil", "engenharia");
        pedido.Headers.Add("X-Motivo", "chamado");
        using var bruto = await cliente.SendAsync(pedido, Cancelamento);
        var json = JsonNode.Parse(await bruto.Content.ReadAsStringAsync(Cancelamento))!;
        Assert.Equal(HttpStatusCode.OK, bruto.StatusCode);
        Assert.Equal((false, evento["body"]!.ToJsonString()), (json["mascarado"]!.GetValue<bool>(), json["corpo"]!.ToJsonString()));
    }

    private static async Task Esperar(HttpClient cliente, string caminho)
    {
        var limite = DateTime.UtcNow.AddSeconds(90);
        while (true)
        {
            using var resposta = await cliente.GetAsync(new Uri(caminho, UriKind.Relative), Cancelamento);
            if (resposta.StatusCode == HttpStatusCode.OK)
            {
                return;
            }

            Assert.True(DateTime.UtcNow < limite, $"{caminho} não ficou pronto: {(int)resposta.StatusCode} {await resposta.Content.ReadAsStringAsync(Cancelamento)}");
            await Task.Delay(500, Cancelamento);
        }
    }
}
