using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Mqd.Dominio.Alertas;
using Mqd.Dominio.Ciclo;
using Mqd.Dominio.Indicadores;
using Mqd.Dominio.Validacao;
using Mqd.Servico;
using Mqd.Servico.Avaliacao;
using Mqd.Servico.Estado;
using Mqd.Servico.Indicadores;

namespace Mqd.Testes.Unidade.Indicadores;

public sealed class AvaliadorTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 10, 14, 5, 0, TimeSpan.Zero);
    private const string Transacoes = "/open-banking/accounts/v2/accounts/{accountId}/transactions";

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    private static JsonObject Erro(string traceId, DateTimeOffset quando, string role = "SERVER", string origem = "schema", string endpoint = Transacoes) => new()
    {
        ["trace_id"] = traceId,
        ["timestamp"] = quando.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture),
        ["role"] = role,
        ["contraparte"] = EventosDeTeste.Receptora,
        ["endpoint"] = endpoint,
        ["origem_regra"] = origem,
        ["campo"] = "data.transactionDateTime",
        ["tipo_oficial"] = "pattern",
        ["esperado"] = "^\\d{4}…\\.\\d{3}Z$",
        ["valor_mascarado"] = "2026-12-10T14:00:00Z",
    };

    [Fact]
    public async Task Erro_novo_de_schema_no_server_abre_a2_e_o_ciclo_do_erro_e_guardado()
    {
        var avaliacao = new AvaliacaoEmMemoria(Agora);
        await avaliacao.Gravador.Inserir("erros_validacao", [Erro("p1", Agora.AddMinutes(-3)), Erro("c1", Agora.AddMinutes(-3), role: "CLIENT"), Erro("h1", Agora, origem: "header")], Cancelamento);
        await avaliacao.Gravador.Inserir("xfapi_por_erro", [.. Enumerable.Range(0, 7).Select(i => new JsonObject { ["role"] = "SERVER", ["contraparte"] = EventosDeTeste.Receptora, ["endpoint"] = Transacoes, ["campo"] = "data.transactionDateTime", ["tipo_oficial"] = "pattern", ["trace_id"] = $"x{i}", ["timestamp"] = $"2026-12-10 14:0{i}:00.000" })], Cancelamento);

        var resumo = await avaliacao.Avaliador.AvaliarRitmoCurto(Cancelamento);

        Assert.Equal((3, 1), (resumo.ErrosMudados, resumo.Abertos));
        var alerta = Assert.Single(await avaliacao.Alertas());
        Assert.Equal((Gatilho.A2, Nivel.Amarelo, Transacoes), (alerta.Gatilho, alerta.Nivel, alerta.Alvo));
        var erro = alerta.Evidencia["erros"]![0]!;
        Assert.Equal(("data.transactionDateTime", "pattern", 5, "/api/v1/validacoes/p1"), (erro["campo"]!.GetValue<string>(), erro["tipoOficial"]!.GetValue<string>(), erro["fapiInteractionIds"]!.AsArray().Count, erro["investigacao"]!.GetValue<string>()));
        Assert.Equal("x6", erro["fapiInteractionIds"]![0]!.GetValue<string>());
        Assert.Equal([Destino.Painel, Destino.Chat], Assert.Single(avaliacao.Notificador.Enviados).Destinos);
        Assert.All((await avaliacao.Repositorio.Erros(Cancelamento)).Values, e => Assert.Equal(EstadoDoErro.Novo, e.Estado));
        Assert.Equal("aberto", Assert.Single(await avaliacao.Repositorio.Historico(alerta.Id, Cancelamento)).Acao);

        // A segunda avaliação não abre outro nem avisa de novo; o erro segue em aberto, então o A2 não fica normal.
        var segunda = await avaliacao.Avaliador.AvaliarRitmoCurto(Cancelamento);
        Assert.Equal((0, 0, 0), (segunda.ErrosMudados, segunda.Abertos, segunda.Encerrados));
        Assert.Single(avaliacao.Notificador.Enviados);
    }

    [Fact]
    public async Task Erro_resolvido_com_trafego_normaliza_o_a2_e_reaberto_dispara_de_novo()
    {
        var avaliacao = new AvaliacaoEmMemoria(Agora);
        await avaliacao.Gravador.Inserir("erros_validacao", [Erro("p1", Agora.AddMinutes(-3))], Cancelamento);
        await avaliacao.Avaliador.AvaliarRitmoCurto(Cancelamento);

        avaliacao.Tempo.Advance(TimeSpan.FromHours(25));
        avaliacao.Volume("SERVER", EventosDeTeste.Receptora, "accounts", Transacoes, 40, 0, avaliacao.Tempo.GetUtcNow().AddHours(-1));
        await avaliacao.Avaliador.AvaliarRitmoCurto(Cancelamento);
        Assert.Equal(EstadoDoErro.Resolvido, Assert.Single((await avaliacao.Repositorio.Erros(Cancelamento)).Values).Estado);
        avaliacao.Tempo.Advance(TimeSpan.FromMinutes(5));
        await avaliacao.Avaliador.AvaliarRitmoCurto(Cancelamento);
        Assert.Equal(EstadoDoAlerta.Encerrado, Assert.Single(await avaliacao.Alertas()).Estado);

        await avaliacao.Gravador.Inserir("erros_validacao", [Erro("p2", avaliacao.Tempo.GetUtcNow())], Cancelamento);
        await avaliacao.Avaliador.AvaliarRitmoCurto(Cancelamento);
        Assert.Equal(EstadoDoErro.Reaberto, Assert.Single((await avaliacao.Repositorio.Erros(Cancelamento)).Values).Estado);
        Assert.Equal(2, (await avaliacao.Alertas()).Count);
    }

    [Fact]
    public async Task Ritmo_longo_abre_a1_a3_e_a4_e_encerra_o_a1_depois_de_duas_horas_normais()
    {
        var avaliacao = new AvaliacaoEmMemoria(Agora);
        avaliacao.Volume("SERVER", EventosDeTeste.Receptora, "credit-cards-accounts", "/bills", 400, 28, Agora.AddMinutes(-30));
        avaliacao.Volume("CLIENT", EventosDeTeste.BancoBeta, "accounts", Transacoes, 100, 10, Agora.AddMinutes(-30));

        var resumo = await avaliacao.Avaliador.AvaliarRitmoLongo(Cancelamento);
        Assert.Equal(3, resumo.Abertos);
        var alertas = (await avaliacao.Alertas()).ToDictionary(a => a.Gatilho);
        Assert.Equal((Nivel.Amarelo, "/bills"), (alertas[Gatilho.A1].Nivel, alertas[Gatilho.A1].Alvo));
        Assert.Equal((Nivel.Vermelho, "credit-cards-accounts"), (alertas[Gatilho.A3].Nivel, alertas[Gatilho.A3].Alvo));
        Assert.Contains(Destino.Conformidade, alertas[Gatilho.A3].Destinos);
        Assert.Equal((Nivel.Informativo, EventosDeTeste.BancoBeta), (alertas[Gatilho.A4].Nivel, alertas[Gatilho.A4].Contraparte));

        // A mesma condição na hora seguinte atualiza o mesmo A1.
        avaliacao.Tempo.Advance(TimeSpan.FromHours(1));
        avaliacao.Volume("SERVER", EventosDeTeste.Receptora, "credit-cards-accounts", "/bills", 400, 28, avaliacao.Tempo.GetUtcNow().AddMinutes(-30));
        var repetida = await avaliacao.Avaliador.AvaliarRitmoLongo(Cancelamento);
        Assert.Equal(0, repetida.Abertos);
        Assert.Equal(3, (await avaliacao.Alertas()).Count);

        for (var hora = 0; hora < 2; hora++)
        {
            avaliacao.Tempo.Advance(TimeSpan.FromHours(1));
            avaliacao.Volume("SERVER", EventosDeTeste.Receptora, "credit-cards-accounts", "/bills", 400, 0, avaliacao.Tempo.GetUtcNow().AddMinutes(-30));
            await avaliacao.Avaliador.AvaliarRitmoLongo(Cancelamento);
        }

        Assert.Equal(EstadoDoAlerta.Encerrado, (await avaliacao.Alertas()).Single(a => a.Gatilho == Gatilho.A1).Estado);
    }

    [Fact]
    public async Task A5_pelo_cliente_oficial_e_conflito_com_outra_instancia()
    {
        var repositorio = new RepositorioEmMemoria();
        var primeira = new AvaliacaoEmMemoria(Agora, repositorio: repositorio);
        var segunda = new AvaliacaoEmMemoria(Agora, repositorio: repositorio);
        primeira.Cliente.Saude = (_, _, _) => new SaudeDoClienteOficial(true, 9, 5, 1);
        segunda.Cliente.Saude = primeira.Cliente.Saude;

        await Task.WhenAll(primeira.Avaliador.AvaliarRitmoCurto(Cancelamento), segunda.Avaliador.AvaliarRitmoCurto(Cancelamento));

        var alerta = Assert.Single(await primeira.Alertas());
        Assert.Equal((Gatilho.A5, Nivel.Vermelho, Gatilhos.CondicaoClienteOficial), (alerta.Gatilho, alerta.Nivel, alerta.Alvo));
        Assert.Contains(Destino.Conformidade, alerta.Destinos);
    }

    [Fact]
    public async Task Execucao_nos_dois_ritmos_e_falha_registrada()
    {
        var avaliacao = new AvaliacaoEmMemoria(Agora);
        using var parar = new CancellationTokenSource();
        await avaliacao.Avaliador.StartAsync(parar.Token);
        var limite = DateTime.UtcNow.AddSeconds(10);
        while ((await avaliacao.Repositorio.Erros(Cancelamento)).Count == 0 && DateTime.UtcNow < limite)
        {
            await avaliacao.Gravador.Inserir("erros_validacao", [Erro("p1", Agora)], Cancelamento);
            avaliacao.Tempo.Advance(TimeSpan.FromMinutes(5));
            await Task.Delay(50, Cancelamento);
        }

        avaliacao.Gravador.FalharEm = "nunca";
        await parar.CancelAsync();
        await avaliacao.Avaliador.StopAsync(Cancelamento);
        Assert.NotEmpty(await avaliacao.Repositorio.Erros(Cancelamento));

        var quebrada = new Avaliador(new OpcoesDoMqd(), new LeituraQuebrada(), avaliacao.Indicadores, avaliacao.Cliente, avaliacao.Repositorio, avaliacao.Notificador, avaliacao.Tempo, NullLogger<Avaliador>.Instance);
        using var parar2 = new CancellationTokenSource();
        await quebrada.StartAsync(parar2.Token);
        await Task.Delay(100, Cancelamento);
        await parar2.CancelAsync();
        await quebrada.StopAsync(Cancelamento);
    }

    [Fact]
    public async Task Notificador_por_webhook_so_nos_destinos_com_url()
    {
        var recebidos = new List<string>();
        using var http = new HttpClient(new Manipulador(async pedido =>
        {
            recebidos.Add($"{pedido.RequestUri} {await pedido.Content!.ReadAsStringAsync()}");
            return new HttpResponseMessage(pedido.RequestUri!.Host == "falha" ? HttpStatusCode.InternalServerError : HttpStatusCode.OK);
        }));
        var opcoes = new OpcoesDoMqd();
        opcoes.Alertas.Webhooks["Chat"] = new Uri("http://chat/alerta");
        opcoes.Alertas.Webhooks["Incidentes"] = new Uri("http://falha/alerta");
        var notificador = new NotificadorPorWebhook(http, opcoes, NullLogger<NotificadorPorWebhook>.Instance);
        var (alerta, _) = CicloDoAlerta.Aplicar(null, new Disparo(Gatilho.A3, Role.Server, "", "accounts", Nivel.Vermelho, true, new JsonObject { ["iqf"] = 0.8 }), Agora, () => "a3");

        await notificador.Notificar(alerta!, Cancelamento);

        Assert.Equal(2, recebidos.Count);
        Assert.Contains("\"gatilho\":\"A3\"", recebidos[0], StringComparison.Ordinal);
        await Assert.ThrowsAsync<ArgumentNullException>(() => notificador.Notificar(null!, Cancelamento));
    }

    [Fact]
    public async Task Cliente_oficial_pelo_prometheus()
    {
        var opcoes = new OpcoesDoMqd();
        var semUrl = new ClienteOficialNoPrometheus(new HttpClient(), opcoes, NullLogger<ClienteOficialNoPrometheus>.Instance);
        Assert.False((await semUrl.Saude(2026, 12, Agora, Cancelamento)).MetricasDisponiveis);

        opcoes.ClienteOficial.Prometheus = new Uri("http://prometheus/");
        var consultas = new List<string>();
        using var http = new HttpClient(new Manipulador(pedido =>
        {
            var url = pedido.RequestUri!.ToString();
            consultas.Add(url);
            var corpo = url.Contains("query_range", StringComparison.Ordinal)
                ? """{"status":"success","data":{"resultType":"matrix","result":[{"metric":{},"values":[[1,"2"],[2,"0"],[3,"1"],[4,"3"],[5,"1"],[6,"1"],[7,"0"],[8,"1"],[9,"4"]]}]}}"""
                : """{"status":"success","data":{"resultType":"vector","result":[{"metric":{},"value":[1,"0.97"]}]}}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") });
        }));
        var cliente = new ClienteOficialNoPrometheus(http, opcoes, NullLogger<ClienteOficialNoPrometheus>.Instance);

        var saude = await cliente.Saude(2026, 12, Agora, Cancelamento);
        Assert.Equal((true, 9, 7, 0.97), (saude.MetricasDisponiveis, saude.DiasFechados, saude.DiasComRelatorio, saude.Disponibilidade));
        Assert.Contains("step=86400", consultas[0], StringComparison.Ordinal);

        var diaUm = await cliente.Saude(2026, 12, new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero), Cancelamento);
        Assert.Equal((0, 1.0), (diaUm.DiasFechados, diaUm.Fc));

        using var quebrado = new HttpClient(new Manipulador(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway))));
        Assert.False((await new ClienteOficialNoPrometheus(quebrado, opcoes, NullLogger<ClienteOficialNoPrometheus>.Instance).Saude(2026, 12, Agora, Cancelamento)).MetricasDisponiveis);
    }

    [Fact]
    public async Task Repositorio_em_memoria_um_aberto_por_chave_e_versao()
    {
        var repositorio = new RepositorioEmMemoria();
        var disparo = new Disparo(Gatilho.A1, Role.Server, "", "/bills", Nivel.Amarelo, false, []);
        var (a, _) = CicloDoAlerta.Aplicar(null, disparo, Agora, () => "a");
        var (b, _) = CicloDoAlerta.Aplicar(null, disparo, Agora, () => "b");
        Assert.True(await repositorio.Salvar(a!, Cancelamento));
        Assert.False(await repositorio.Salvar(b!, Cancelamento));
        Assert.False(await repositorio.Salvar(a!, Cancelamento));
        var (a2, _) = CicloDoAlerta.Aplicar(a, disparo, Agora, () => "x");
        Assert.True(await repositorio.Salvar(a2!, Cancelamento));
        Assert.Equal(a2, await repositorio.Alerta("a", Cancelamento));
        Assert.Null(await repositorio.Alerta("z", Cancelamento));
        Assert.Single(await repositorio.Alertas(EstadoDoAlerta.Aberto, Nivel.Amarelo, 10, 0, Cancelamento));
        Assert.Empty(await repositorio.Alertas(EstadoDoAlerta.Encerrado, null, 10, 0, Cancelamento));
        await Assert.ThrowsAsync<ArgumentNullException>(() => repositorio.Salvar(null!, Cancelamento));
        await Assert.ThrowsAsync<ArgumentNullException>(() => repositorio.SalvarErros(null!, Cancelamento));
        Assert.Equal("amarelo", TextosDoEstado.De(Nivel.Amarelo));
        Assert.Equal(EstadoDoAlerta.Reconhecido, TextosDoEstado.Ler<EstadoDoAlerta>("reconhecido"));
    }

    private sealed class Manipulador(Func<HttpRequestMessage, Task<HttpResponseMessage>> resposta) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => resposta(request);
    }

    private sealed class LeituraQuebrada : ILeituraDeIndicadores
    {
        public Task<IReadOnlyList<(DateTimeOffset Periodo, Contagem Contagem)>> Serie(CorteDosIndicadores corte, DateTimeOffset de, DateTimeOffset ate, Granularidade granularidade, CancellationToken cancelamento) => throw new HttpRequestException("fora");

        public Task<IReadOnlyDictionary<string, Contagem>> Agrupada(CorteDosIndicadores corte, string coluna, DateTimeOffset de, DateTimeOffset ate, CancellationToken cancelamento) => throw new HttpRequestException("fora");

        public Task<IReadOnlyList<ErroObservado>> Erros(CancellationToken cancelamento) => throw new HttpRequestException("fora");

        public Task<long> ValidadasDesde(string role, string contraparte, string endpoint, DateTimeOffset desde, CancellationToken cancelamento) => throw new HttpRequestException("fora");

        public Task<IReadOnlyList<string>> Interacoes(ErroObservado erro, int limite, CancellationToken cancelamento) => throw new HttpRequestException("fora");

        public Task<TimeSpan?> Atraso(DateTimeOffset desde, CancellationToken cancelamento) => throw new HttpRequestException("fora");
    }
}
