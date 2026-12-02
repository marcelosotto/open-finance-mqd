using System.Diagnostics.Metrics;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Time.Testing;
using Mqd.Dominio.Amostras;
using Mqd.Dominio.Ingestao;
using Mqd.Dominio.Validacao;
using Mqd.Servico;
using Mqd.Servico.Estado;
using Mqd.Servico.Ingestao;

namespace Mqd.Testes.Unidade.Ingestao;

public sealed class IngestaoEGravacaoTests
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public void Limite_de_taxa_por_produtor_com_rajada_e_reposicao()
    {
        var tempo = new FakeTimeProvider();
        var taxa = new LimiteDeTaxa(10, 20, tempo);

        Assert.Null(taxa.Consumir("a", 20));
        Assert.Equal(1, taxa.Consumir("a", 10));
        Assert.Null(taxa.Consumir("b", 5));
        tempo.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(taxa.Consumir("a", 10));
        Assert.Equal(2, taxa.Consumir("a", 15));
        tempo.Advance(TimeSpan.FromSeconds(10));
        Assert.Null(taxa.Consumir("a", 500));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LimiteDeTaxa(0, 10, tempo));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LimiteDeTaxa(10, 5, tempo));
        Assert.Throws<ArgumentOutOfRangeException>(() => taxa.Consumir("a", -1));
    }

    [Theory]
    [InlineData("""{"eventId":"e-1","x":1}""", "e-1")]
    [InlineData("""{"body":{"eventId":"dentro"},"lista":[1,2],"eventId":"e-2"}""", "e-2")]
    [InlineData("""{"eventId":3}""", null)]
    [InlineData("""{"x":1}""", null)]
    [InlineData("""[1]""", null)]
    [InlineData("""{"x":""", null)]
    [InlineData("", null)]
    public void Id_do_evento_so_no_primeiro_nivel(string mensagem, string? esperado) =>
        Assert.Equal(esperado, IdDoEvento.Ler(Encoding.UTF8.GetBytes(mensagem)));

    [Fact]
    public void Amostras_de_1_a_10_e_chave_por_erro_e_hora()
    {
        Assert.Equal((5, 50), (ConfiguracaoDasAmostras.Padrao.PorErro, ConfiguracaoDasAmostras.Padrao.InteracoesPorErro));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConfiguracaoDasAmostras(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConfiguracaoDasAmostras(11));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConfiguracaoDasAmostras(5, 0));
        var erro = new ErroDeQualidade(OrigemDaRegra.Schema, "data.amount", "pattern", "pattern", 1, "/data/0/amount", "1", "^x$");
        var naHora = ErroNaHora.De(Role.Server, "c", "/e", erro, new DateTimeOffset(2026, 12, 2, 6, 59, 59, TimeSpan.FromHours(-3)));
        Assert.Equal(new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero), naHora.Hora);
        Assert.Equal("amostra:SERVER:c:/e:data.amount:pattern:2026120209", naHora.Chave("amostra"));
        Assert.Throws<ArgumentNullException>(() => ErroNaHora.De(Role.Server, "c", "/e", null!, DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public async Task Estado_em_memoria()
    {
        var estado = new EstadoEmMemoria();
        await estado.Marcar(["a"], Cancelamento);
        Assert.Equal(["a"], await estado.Vistos(["a", "b"], Cancelamento));
        Assert.True(await estado.Reservar("k", 1, Cancelamento));
        Assert.False(await estado.Reservar("k", 1, Cancelamento));
        await Assert.ThrowsAsync<ArgumentNullException>(() => estado.Marcar(null!, Cancelamento));
    }

    [Fact]
    public async Task Evento_repetido_entre_lotes_e_no_mesmo_lote_e_descartado_e_contado()
    {
        var estado = new EstadoEmMemoria();
        var gravador = new GravadorEmMemoria();
        using var metricas = new MetricasDoWorker();
        var medidos = 0L;
        using var ouvinte = new MeterListener();
        ouvinte.InstrumentPublished = (instrumento, o) =>
        {
            if (instrumento.Meter.Name == MetricasDoWorker.NomeDoMedidor)
            {
                o.EnableMeasurementEvents(instrumento);
            }
        };
        ouvinte.SetMeasurementEventCallback<long>((_, valor, _, _) => Interlocked.Add(ref medidos, valor));
        ouvinte.Start();
        var gravacao = InstanciaDoWorker.Criar(estado, gravador, metricas);
        var evento = EventosDeTeste.Resposta();

        var primeiro = await gravacao.Gravar([InstanciaDoWorker.Mensagem(evento), InstanciaDoWorker.Mensagem(evento)], Cancelamento);
        var segundo = await gravacao.Gravar([InstanciaDoWorker.Mensagem(evento)], Cancelamento);

        Assert.Equal((1, 1), (primeiro.Respostas, primeiro.Repetidos));
        Assert.Equal((0, 1), (segundo.Respostas, segundo.Repetidos));
        Assert.Single(gravador.Linhas("validacoes"));
        Assert.Equal(2, metricas.Repetidos);
        Assert.Equal(2, medidos);
    }

    [Fact]
    public async Task Sem_event_id_segue_para_o_processador_e_falha_na_gravacao_nao_marca()
    {
        var estado = new EstadoEmMemoria();
        var gravador = new GravadorEmMemoria { FalharEm = "erros_validacao" };
        using var metricas = new MetricasDoWorker();
        var gravacao = InstanciaDoWorker.Criar(estado, gravador, metricas);
        var semId = EventosDeTeste.Resposta();
        semId.Remove("eventId");
        var evento = EventosDeTeste.Resposta();

        await Assert.ThrowsAsync<HttpRequestException>(() => gravacao.Gravar([InstanciaDoWorker.Mensagem(evento), InstanciaDoWorker.Mensagem(semId)], Cancelamento));
        Assert.Empty(await estado.Vistos([evento["eventId"]!.GetValue<string>()], Cancelamento));

        gravador.FalharEm = null;
        var resumo = await gravacao.Gravar([InstanciaDoWorker.Mensagem(evento), InstanciaDoWorker.Mensagem(semId)], Cancelamento);
        Assert.Equal((2, 0), (resumo.Respostas, resumo.Repetidos));
    }

    [Fact]
    public async Task Amostras_e_interacoes_na_cota_da_hora_entre_duas_instancias()
    {
        var estado = new EstadoEmMemoria();
        var gravador = new GravadorEmMemoria();
        using var metricas = new MetricasDoWorker();
        var instancias = new[] { InstanciaDoWorker.Criar(estado, gravador, metricas), InstanciaDoWorker.Criar(estado, gravador, metricas) };
        var hora = "2026-12-02T09:10:00.000Z";

        await Task.WhenAll(Enumerable.Range(0, 60).Select(i =>
        {
            var evento = EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido());
            evento["timestamp"] = hora;
            return instancias[i % 2].Gravar([InstanciaDoWorker.Mensagem(evento)], Cancelamento);
        }));
        await instancias[0].Gravar([InstanciaDoWorker.Mensagem(EventosDeTeste.Resposta())], Cancelamento);

        var amostras = gravador.Linhas("amostras");
        Assert.Equal(5, amostras.Count);
        Assert.Equal(50, gravador.Linhas("xfapi_por_erro").Count);
        Assert.All(amostras, a => Assert.Equal("2026-12-02 09:00:00.000", a["hora"]!.GetValue<string>()));
        Assert.All(amostras, a => Assert.Contains("\"amount\":\"1500.5\"", a["payload_mascarado"]!.GetValue<string>(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task Cota_negada_nao_grava_amostra_e_registros_de_ingestao_vao_para_a_tabela()
    {
        var estado = new EstadoEmMemoria();
        var gravador = new GravadorEmMemoria();
        using var metricas = new MetricasDoWorker();
        var gravacao = InstanciaDoWorker.Criar(estado, gravador, metricas, cota: new CotaFechada());
        var registro = new JsonObject { ["lote_id"] = "l-1", ["aceito"] = 1 };

        var resumo = await gravacao.Gravar(
            [
                InstanciaDoWorker.Mensagem(EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido())),
                InstanciaDoWorker.Mensagem(registro, "mqd.log-ingestao"),
                new MensagemDoLog("mqd.log-ingestao", 0, 2, Encoding.UTF8.GetBytes("x")),
                InstanciaDoWorker.Mensagem(EventosDeTeste.Paginacao(), "mqd.paginacao.concluida"),
            ],
            Cancelamento);

        Assert.Equal((0, 0, 1), (resumo.Amostras, resumo.Interacoes, resumo.RegistrosDeIngestao));
        Assert.Equal("l-1", Assert.Single(gravador.Linhas("log_ingestao"))["lote_id"]!.GetValue<string>());
        Assert.Throws<ArgumentOutOfRangeException>(() => InstanciaDoWorker.Criar(estado, gravador, metricas, amostrasPorErro: 11));
    }

    [Fact]
    public void Metricas_sem_repetidos_nao_contam()
    {
        using var metricas = new MetricasDoWorker();
        metricas.ContarRepetidos(0);
        Assert.Equal(0, metricas.Repetidos);
    }

    [Fact]
    public async Task Ingestor_aplica_a_taxa_por_produtor_com_429_e_registra_cada_evento()
    {
        using var fabrica = new FabricaDoIngestor(new Dictionary<string, string>
        {
            ["Mqd:Ingestor:EventosPorSegundo"] = "1",
            ["Mqd:Ingestor:Rajada"] = "2",
            ["Mqd:Ingestor:Produtores:coletor"] = EventosDeTeste.Token,
            ["Mqd:Ingestor:Produtores:carga"] = "token-da-carga",
        });
        using var coletor = fabrica.Cliente();
        using var carga = fabrica.Cliente(token: "token-da-carga");
        var semRole = EventosDeTeste.Resposta();
        semRole.Remove("role");

        using var aceito = await coletor.PostAsync(new Uri("/ingestao/v1/resposta.capturada", UriKind.Relative), EventosDeTeste.Lote(EventosDeTeste.Resposta(), semRole), Cancelamento);
        using var excedido = await coletor.PostAsync(new Uri("/ingestao/v1/resposta.capturada", UriKind.Relative), EventosDeTeste.Lote(EventosDeTeste.Resposta()), Cancelamento);
        using var outro = await carga.PostAsync(new Uri("/ingestao/v1/resposta.capturada", UriKind.Relative), EventosDeTeste.Lote(EventosDeTeste.Resposta()), Cancelamento);

        Assert.Equal((HttpStatusCode.Accepted, HttpStatusCode.TooManyRequests, HttpStatusCode.Accepted), (aceito.StatusCode, excedido.StatusCode, outro.StatusCode));
        Assert.Equal("1", excedido.Headers.RetryAfter!.ToString());
        Assert.Equal(2, fabrica.Log.Gravados.Count);
        var registros = fabrica.Log.Registros;
        Assert.Equal(3, registros.Count);
        Assert.Equal(("coletor", 1, ""), (registros[0]["produtor"]!.GetValue<string>(), registros[0]["aceito"]!.GetValue<int>(), registros[0]["motivo"]!.GetValue<string>()));
        Assert.Equal((0, "role ausente", 1), (registros[1]["aceito"]!.GetValue<int>(), registros[1]["motivo"]!.GetValue<string>(), registros[1]["posicao"]!.GetValue<int>()));
        Assert.Equal("carga", registros[2]["produtor"]!.GetValue<string>());
        Assert.Equal("coletor/0.2.0/teste", registros[0]["producer"]!.GetValue<string>());
        Assert.True(registros[0]["bytes"]!.GetValue<int>() > 0);
    }

    [Fact]
    public async Task Lote_so_com_recusas_registra_e_evento_que_nao_e_objeto_tem_campos_vazios()
    {
        using var fabrica = new FabricaDoIngestor();
        using var cliente = fabrica.Cliente();
        using var resposta = await cliente.PostAsync(new Uri("/ingestao/v1/resposta.capturada", UriKind.Relative), EventosDeTeste.Lote(JsonValue.Create(1)), Cancelamento);
        Assert.Equal(HttpStatusCode.Accepted, resposta.StatusCode);
        Assert.Empty(fabrica.Log.Gravados);
        var registro = Assert.Single(fabrica.Log.Registros);
        Assert.Equal(("", "", "biblioteca-de-captura"), (registro["event_id"]!.GetValue<string>(), registro["producer"]!.GetValue<string>(), registro["produtor"]!.GetValue<string>()));
    }

    private sealed class CotaFechada : ICotaPorHora
    {
        public Task<bool> Reservar(string chave, int limite, CancellationToken cancelamento) => Task.FromResult(false);
    }
}
