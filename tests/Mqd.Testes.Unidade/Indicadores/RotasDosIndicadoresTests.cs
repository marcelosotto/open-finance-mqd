using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Mqd.Dominio.Alertas;
using Mqd.Dominio.Indicadores;
using Mqd.Dominio.Validacao;
using Mqd.Servico.Estado;
using Mqd.Servico.Indicadores;

namespace Mqd.Testes.Unidade.Indicadores;

public sealed class RotasDosIndicadoresTests : IDisposable
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 10, 14, 5, 0, TimeSpan.Zero);
    private readonly AvaliacaoEmMemoria _avaliacao = new(Agora);
    private readonly Fabrica _fabrica;

    public RotasDosIndicadoresTests() => _fabrica = new Fabrica(_avaliacao);

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    public void Dispose() => _fabrica.Dispose();

    private sealed class LagFixo : ILagDoLog
    {
        public Task<long?> Lag(CancellationToken cancelamento) => Task.FromResult<long?>(3);
    }

    private sealed class Fabrica(AvaliacaoEmMemoria avaliacao) : WebApplicationFactory<Mqd.Host.MarcaDoHost>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Mqd:Papeis", "api");
            builder.UseSetting("Mqd:TokenDeServico", EventosDeTeste.Token);
            builder.UseSetting("Mqd:ClickHouse:Url", "http://127.0.0.1:1/");
            builder.ConfigureServices(s =>
            {
                s.AddSingleton<TimeProvider>(avaliacao.Tempo);
                s.AddSingleton<ILeituraDeIndicadores>(avaliacao.Leitura);
                s.AddSingleton(avaliacao.Repositorio);
                s.AddSingleton<IClienteOficial>(avaliacao.Cliente);
                s.AddSingleton<ILagDoLog>(new LagFixo());
            });
        }
    }

    private async Task<(HttpStatusCode Status, JsonNode? Corpo, HttpResponseMessage Resposta)> Pedir(HttpMethod metodo, string caminho, Action<HttpRequestMessage>? ajustar = null)
    {
        using var cliente = _fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", EventosDeTeste.Token);
        using var pedido = new HttpRequestMessage(metodo, new Uri(caminho, UriKind.Relative));
        pedido.Headers.Add("X-Correlation-Id", "c-1");
        pedido.Headers.Add("X-Usuario", "renato");
        pedido.Headers.Add("X-Perfil", "engenharia");
        ajustar?.Invoke(pedido);
        var resposta = await cliente.SendAsync(pedido, Cancelamento);
        var texto = await resposta.Content.ReadAsStringAsync(Cancelamento);
        return (resposta.StatusCode, texto.Length > 0 ? JsonNode.Parse(texto) : null, resposta);
    }

    [Fact]
    public async Task Previa_conformidade_instituicoes_e_saude()
    {
        _avaliacao.Volume("SERVER", EventosDeTeste.Receptora, "accounts", "/contas", 600, 12, Agora.AddDays(-2));
        _avaliacao.Volume("SERVER", EventosDeTeste.Receptora, "credit-cards-accounts", "/bills", 400, 40, Agora.AddHours(-1).AddMinutes(10));
        _avaliacao.Volume("CLIENT", EventosDeTeste.BancoBeta, "accounts", "/contas", 50, 5, Agora.AddMinutes(-10));

        var (status, previa, _) = await Pedir(HttpMethod.Get, "/api/v1/indicadores/previa-iqd?mes=2026-12");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal((0.961, "CONFORME", false), (previa!["iqd"]!.GetValue<double>(), previa["classificacao"]!.GetValue<string>(), previa["riscoDeDesconformidade"]!.GetValue<bool>()));
        Assert.Equal(["IR não informado", "FC não informado"], previa["avisos"]!.AsArray().Select(a => a!.GetValue<string>()));
        Assert.Equal(2, previa["familias"]!.AsArray().Count);

        var (_, serie, _) = await Pedir(HttpMethod.Get, "/api/v1/indicadores/conformidade?role=SERVER&family=credit-cards-accounts&granularidade=hora");
        var item = Assert.Single(serie!["itens"]!.AsArray());
        Assert.Equal((0.9, "vermelho", false, 400), (item!["ic"]!.GetValue<double>(), item["semaforo"]!.GetValue<string>(), item["amostraInsuficiente"]!.GetValue<bool>(), item["validadas"]!.GetValue<int>()));
        var (_, porDia, _) = await Pedir(HttpMethod.Get, $"/api/v1/indicadores/conformidade?granularidade=dia&de={Uri.EscapeDataString("2026-12-01T00:00:00Z")}&ate={Uri.EscapeDataString("2026-12-11T00:00:00Z")}");
        Assert.Equal(2, porDia!["itens"]!.AsArray().Count);

        var (_, instituicoes, _) = await Pedir(HttpMethod.Get, "/api/v1/instituicoes?role=CLIENT&mes=2026-12");
        var beta = Assert.Single(instituicoes!["itens"]!.AsArray());
        Assert.Equal((EventosDeTeste.BancoBeta, 0.9), (beta!["contraparte"]!.GetValue<string>(), beta["ic"]!.GetValue<double>()));

        Assert.Equal(0.95, instituicoes["limiares"]!["amarelo"]!.GetValue<double>());
        Assert.Equal(30, instituicoes["limiares"]!["validadasMinimas"]!.GetValue<int>());

        var (_, porFamilia, _) = await Pedir(HttpMethod.Get, $"/api/v1/indicadores/conformidade?role=SERVER&agrupar=family&de={Uri.EscapeDataString("2026-12-01T00:00:00Z")}&ate={Uri.EscapeDataString("2026-12-11T00:00:00Z")}");
        Assert.Equal(["accounts", "credit-cards-accounts"], porFamilia!["itens"]!.AsArray().Select(i => i!["family"]!.GetValue<string>()).Order(StringComparer.Ordinal));
        Assert.Equal((0.99, 0.95, 0.8), (porFamilia["limiares"]!["verde"]!.GetValue<double>(), porFamilia["limiares"]!["oficial"]!.GetValue<double>(), porFamilia["limiares"]!["coberturaMinima"]!.GetValue<double>()));
        var (_, porEndpoint, _) = await Pedir(HttpMethod.Get, $"/api/v1/indicadores/conformidade?role=CLIENT&contraparte={EventosDeTeste.BancoBeta}&agrupar=endpoint");
        var contas = Assert.Single(porEndpoint!["itens"]!.AsArray());
        Assert.Equal(("/contas", EventosDeTeste.BancoBeta, 0.9), (contas!["endpoint"]!.GetValue<string>(), contas["contraparte"]!.GetValue<string>(), contas["ic"]!.GetValue<double>()));

        var (_, saude, _) = await Pedir(HttpMethod.Get, "/api/v1/indicadores/saude");
        Assert.Equal((3, false, true), (saude!["lagDoLog"]!.GetValue<int>(), saude["clienteOficial"]!["metricasDisponiveis"]!.GetValue<bool>(), saude["clienteOficial"]!["fcNaoInformado"]!.GetValue<bool>()));
        Assert.Equal(1.0, saude["cobertura"]!.GetValue<double>());
    }

    /// <summary>Spec 013: o período curto do seletor, nas instituições e na série por minuto.</summary>
    [Fact]
    public async Task Instituicoes_no_periodo_e_serie_por_minuto()
    {
        _avaliacao.Volume("CLIENT", EventosDeTeste.BancoBeta, "accounts", "/contas", 50, 5, Agora.AddMinutes(-10));
        string Instante(DateTimeOffset t) => Uri.EscapeDataString(t.ToString("O", System.Globalization.CultureInfo.InvariantCulture));

        var (status, ultimos15, _) = await Pedir(HttpMethod.Get, $"/api/v1/instituicoes?role=CLIENT&de={Instante(Agora.AddMinutes(-15))}&ate={Instante(Agora)}");
        Assert.Equal(HttpStatusCode.OK, status);
        var beta = Assert.Single(ultimos15!["itens"]!.AsArray());
        Assert.Equal((50, Agora.AddMinutes(-15)), (beta!["validadas"]!.GetValue<int>(), DateTimeOffset.Parse(beta["periodo"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture)));
        var (_, ultimos5, _) = await Pedir(HttpMethod.Get, $"/api/v1/instituicoes?role=CLIENT&mes=2026-12&de={Instante(Agora.AddMinutes(-5))}&ate={Instante(Agora)}");
        Assert.Empty(ultimos5!["itens"]!.AsArray());

        var (_, porMinuto, _) = await Pedir(HttpMethod.Get, "/api/v1/indicadores/conformidade?role=CLIENT&granularidade=minuto");
        var minuto = Assert.Single(porMinuto!["itens"]!.AsArray());
        Assert.Equal(Agora.AddMinutes(-10), DateTimeOffset.Parse(minuto!["periodo"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Spec 014: a própria instituição, quando a coleta busca os dados dela, sai da visão de cliente.</summary>
    [Fact]
    public async Task A_propria_instituicao_sai_das_outras_instituicoes()
    {
        const string Outra = "0e0e0e0e-1111-4111-8111-111111111111";
        _avaliacao.Volume("CLIENT", EventosDeTeste.BancoBeta, "accounts", "/contas", 50, 5, Agora.AddMinutes(-10));
        _avaliacao.Volume("CLIENT", Outra, "accounts", "/contas", 40, 0, Agora.AddMinutes(-10));
        _avaliacao.Leitura.InstituicaoPropria = EventosDeTeste.BancoBeta;

        var (_, instituicoes, _) = await Pedir(HttpMethod.Get, "/api/v1/instituicoes?role=CLIENT&mes=2026-12");
        Assert.Equal([Outra], instituicoes!["itens"]!.AsArray().Select(i => i!["contraparte"]!.GetValue<string>()));
        var (_, propria, _) = await Pedir(HttpMethod.Get, $"/api/v1/indicadores/conformidade?role=CLIENT&contraparte={EventosDeTeste.BancoBeta}");
        Assert.Empty(propria!["itens"]!.AsArray());
    }

    [Theory]
    [InlineData("/api/v1/instituicoes?role=CLIENT&de=2026-12-10T00:00:00Z")]
    [InlineData("/api/v1/instituicoes?role=CLIENT&ate=2026-12-10T00:00:00Z")]
    [InlineData("/api/v1/instituicoes?role=CLIENT&de=2026-12-10T00:00:00Z&ate=2026-12-10T00:00:00Z")]
    [InlineData("/api/v1/instituicoes?role=CLIENT&de=2026-01-01T00:00:00Z&ate=2026-12-10T00:00:00Z")]
    [InlineData("/api/v1/indicadores/previa-iqd")]
    [InlineData("/api/v1/indicadores/previa-iqd?mes=2026-13")]
    [InlineData("/api/v1/indicadores/conformidade?role=X")]
    [InlineData("/api/v1/indicadores/conformidade?granularidade=semana")]
    [InlineData("/api/v1/indicadores/conformidade?agrupar=campo")]
    [InlineData("/api/v1/indicadores/conformidade?de=2026-01-01T00:00:00Z&ate=2026-12-01T00:00:00Z")]
    [InlineData("/api/v1/instituicoes?role=SERVER&mes=2026-12")]
    [InlineData("/api/v1/alertas?estado=aberta")]
    [InlineData("/api/v1/alertas?nivel=1")]
    [InlineData("/api/v1/alertas?limite=0")]
    [InlineData("/api/v1/alertas?cursor=x")]
    public async Task Parametros_invalidos_400(string caminho) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Pedir(HttpMethod.Get, caminho)).Status);

    [Fact]
    public async Task Alertas_e_reconhecimento_com_if_match_e_historico()
    {
        var (alerta, _) = CicloDoAlerta.Aplicar(null, new Disparo(Gatilho.A2, Role.Server, "", "/contas", Nivel.Amarelo, false, new JsonObject { ["endpoint"] = "/contas" }), Agora, () => "al-1");
        await _avaliacao.Repositorio.Salvar(alerta!, Cancelamento);
        var (outro, _) = CicloDoAlerta.Aplicar(null, new Disparo(Gatilho.A4, Role.Client, EventosDeTeste.BancoBeta, "", Nivel.Informativo, false, []), Agora.AddMinutes(1), () => "al-2");
        await _avaliacao.Repositorio.Salvar(outro!, Cancelamento);

        var (_, lista, _) = await Pedir(HttpMethod.Get, "/api/v1/alertas?estado=aberto&limite=1");
        Assert.Equal("al-2", lista!["itens"]![0]!["alertaId"]!.GetValue<string>());
        Assert.NotNull(lista["proximoCursor"]);
        var (_, doBeta, _) = await Pedir(HttpMethod.Get, $"/api/v1/alertas?contraparte={EventosDeTeste.BancoBeta}");
        Assert.Equal("al-2", Assert.Single(doBeta!["itens"]!.AsArray())!["alertaId"]!.GetValue<string>());
        Assert.Equal(2, (await Pedir(HttpMethod.Get, "/api/v1/alertas?contraparte=")).Corpo!["itens"]!.AsArray().Count);
        var (_, amarelos, _) = await Pedir(HttpMethod.Get, "/api/v1/alertas?nivel=amarelo");
        var item = Assert.Single(amarelos!["itens"]!.AsArray());
        Assert.Equal(("/contas", "\"v1\"", "A2"), (item!["endpoint"]!.GetValue<string>(), item["versao"]!.GetValue<string>(), item["gatilho"]!.GetValue<string>()));

        Assert.Equal(HttpStatusCode.PreconditionRequired, (await Pedir(HttpMethod.Post, "/api/v1/alertas/al-1/reconhecimento", p => p.Headers.Add("X-Motivo", "corrigindo"))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Pedir(HttpMethod.Post, "/api/v1/alertas/al-1/reconhecimento", p => p.Headers.TryAddWithoutValidation("If-Match", "\"v1\""))).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Pedir(HttpMethod.Post, "/api/v1/alertas/nada/reconhecimento", Cabecalhos("\"v1\""))).Status);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Pedir(HttpMethod.Post, "/api/v1/alertas/al-1/reconhecimento", Cabecalhos("\"v9\""))).Status);

        var (status, reconhecido, resposta) = await Pedir(HttpMethod.Post, "/api/v1/alertas/al-1/reconhecimento", Cabecalhos("W/\"v1\""));
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(("reconhecido", "\"v2\""), (reconhecido!["estado"]!.GetValue<string>(), resposta.Headers.ETag!.Tag));
        var historico = Assert.Single(await _avaliacao.Repositorio.Historico("al-1", Cancelamento));
        Assert.Equal(("renato", "engenharia", "corrigindo", "c-1"), (historico.Usuario, historico.Perfil, historico.Motivo, historico.CorrelationId));

        Assert.Equal(HttpStatusCode.Conflict, (await Pedir(HttpMethod.Post, "/api/v1/alertas/al-1/reconhecimento", Cabecalhos("\"v2\""))).Status);
    }

    private static Action<HttpRequestMessage> Cabecalhos(string versao) => p =>
    {
        p.Headers.TryAddWithoutValidation("If-Match", versao);
        p.Headers.Add("X-Motivo", "corrigindo");
    };
}
