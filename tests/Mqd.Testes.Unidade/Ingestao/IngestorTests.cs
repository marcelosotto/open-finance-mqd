using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Mqd.Servico.Ingestor;

namespace Mqd.Testes.Unidade.Ingestao;

public sealed class IngestorTests : IDisposable
{
    private readonly FabricaDoIngestor _fabrica = new();

    public void Dispose() => _fabrica.Dispose();

    private async Task<(HttpStatusCode Status, JsonNode? Corpo, HttpResponseMessage Resposta)> Enviar(HttpContent conteudo, string tipo = "resposta.capturada", bool comToken = true)
    {
        using var cliente = _fabrica.Cliente(comToken);
        var resposta = await cliente.PostAsync(new Uri($"/ingestao/v1/{tipo}", UriKind.Relative), conteudo, TestContext.Current.CancellationToken);
        var texto = await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        return (resposta.StatusCode, texto.Length > 0 ? JsonNode.Parse(texto) : null, resposta);
    }

    [Fact]
    public async Task Lote_aceito_com_recusas_por_posicao()
    {
        var semRole = EventosDeTeste.Resposta();
        semRole.Remove("role");
        var post = EventosDeTeste.Resposta().Also(e => { e["httpMethod"] = "POST"; e["statusCode"] = 201; });

        var (status, corpo, _) = await Enviar(EventosDeTeste.Lote(EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido()), semRole, post));

        Assert.Equal(HttpStatusCode.Accepted, status);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"rejected":[{"index":1,"reason":"role ausente"},{"index":2,"reason":"método fora de GET"}]}"""), corpo), corpo!.ToJsonString());
        var (topico, evento) = Assert.Single(_fabrica.Log.Gravados);
        Assert.Equal(("mqd.resposta.capturada", 0), (topico, evento.Posicao));
        Assert.Contains("1500.5", Encoding.UTF8.GetString(evento.Valor), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tudo_aceito_responde_rejected_nulo_e_paginacao_vai_para_o_seu_topico()
    {
        var (status, corpo, _) = await Enviar(EventosDeTeste.Lote(EventosDeTeste.Paginacao()), "paginacao.concluida");
        Assert.Equal(HttpStatusCode.Accepted, status);
        Assert.Equal("""{"rejected":null}""", corpo!.ToJsonString());
        Assert.Equal("mqd.paginacao.concluida", Assert.Single(_fabrica.Log.Gravados).Topico);
    }

    [Fact]
    public async Task Sem_credencial_401_e_nada_no_log()
    {
        var (status, _, _) = await Enviar(EventosDeTeste.Lote(EventosDeTeste.Resposta()), comToken: false);
        Assert.Equal(HttpStatusCode.Unauthorized, status);
        Assert.Empty(_fabrica.Log.Gravados);
    }

    [Fact]
    public async Task Log_fora_do_ar_503_com_retry_after()
    {
        _fabrica.Log.ForaDoAr = true;
        var (status, _, resposta) = await Enviar(EventosDeTeste.Lote(EventosDeTeste.Resposta()));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.Equal("5", resposta.Headers.GetValues("Retry-After").Single());
    }

    [Fact]
    public async Task Evento_grande_demais_para_o_log_e_recusado()
    {
        _fabrica.Log.LimiteDeBytes = 10;
        var (status, corpo, _) = await Enviar(EventosDeTeste.Lote(EventosDeTeste.Resposta()));
        Assert.Equal(HttpStatusCode.Accepted, status);
        Assert.Equal(RotasDoIngestor.MotivoDoCorpoGrande, corpo!["rejected"]![0]!["reason"]!.GetValue<string>());
    }

    [Fact]
    public async Task Lotes_invalidos()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Enviar(EventosDeTeste.Lote(EventosDeTeste.Resposta()), "chamada.capturada")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Enviar(new StringContent("[]", Encoding.UTF8, "application/json"))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Enviar(new StringContent("{}", Encoding.UTF8, "application/json"))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Enviar(new StringContent("não", Encoding.UTF8, "application/json"))).Status);
        var gzipQuebrado = new ByteArrayContent([1, 2, 3]);
        gzipQuebrado.Headers.ContentEncoding.Add("gzip");
        Assert.Equal(HttpStatusCode.BadRequest, (await Enviar(gzipQuebrado)).Status);
        var muitos = "[" + string.Join(',', Enumerable.Repeat("{}", RotasDoIngestor.MaxEventos + 1)) + "]";
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await Enviar(new StringContent(muitos, Encoding.UTF8, "application/json"))).Status);
        var grande = "[\"" + new string('x', RotasDoIngestor.MaxBytes) + "\"]";
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await Enviar(new StringContent(grande, Encoding.UTF8, "application/json"))).Status);
    }

    [Fact]
    public async Task Saude_do_ingestor()
    {
        using var cliente = _fabrica.Cliente(comToken: false);
        Assert.Equal("""{"estado":"vivo","destino":"mqd"}""", await cliente.GetStringAsync(new Uri("/saude", UriKind.Relative), TestContext.Current.CancellationToken));
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync(new Uri("/saude/vivo", UriKind.Relative), TestContext.Current.CancellationToken)).StatusCode);
    }
}
