using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mqd.Regua.Geracao;
using Mqd.Servico;
using Mqd.Servico.Api;
using Mqd.Servico.Configuracao;
using Mqd.Servico.Estado;
using Mqd.Servico.Indicadores;
using Mqd.Servico.Ingestao;

namespace Mqd.Testes;

/// <summary>As colunas lidas do gravador em memória, com a semântica de <c>FINAL</c>: a última linha de cada chave vale.</summary>
internal static class LinhasEmMemoria
{
    public static string Texto(JsonObject linha, string coluna) => linha[coluna]?.ToString() ?? "";

    public static long Inteiro(JsonObject linha, string coluna) => linha[coluna] is JsonValue v && v.TryGetValue<long>(out var n) ? n : long.TryParse(Texto(linha, coluna), CultureInfo.InvariantCulture, out var lido) ? lido : 0;

    public static DateTimeOffset Instante(JsonObject linha, string coluna) =>
        DateTimeOffset.ParseExact(Texto(linha, coluna), "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    public static IEnumerable<JsonObject> Finais(GravadorEmMemoria gravador, string tabela, params string[] chave) =>
        gravador.Linhas(tabela).GroupBy(l => string.Join('|', chave.Select(c => Texto(l, c)))).Select(g => g.Last());
}

/// <summary>As leituras de <c>validacoes</c> e <c>erros_validacao</c> da API sobre o gravador em memória.</summary>
internal sealed class ResultadosEmMemoria(GravadorEmMemoria gravador) : ILeituraDeResultados
{
    private static readonly string[] ChaveDoErro = ["role", "contraparte", "endpoint", "origem_regra", "campo", "tipo_oficial"];

    /// <summary>Como <c>Mqd__Indicadores__InstituicaoPropria</c> (spec 014).</summary>
    public string? InstituicaoPropria { get; set; }

    public Task<IReadOnlyList<JsonObject>> Validacoes(string fapiInteractionId, string? role, CancellationToken cancelamento) =>
        Task.FromResult<IReadOnlyList<JsonObject>>([.. Validacoes().Where(l => LinhasEmMemoria.Texto(l, "trace_id") == fapiInteractionId && (role is null || LinhasEmMemoria.Texto(l, "role") == role)).OrderBy(l => LinhasEmMemoria.Texto(l, "role"), StringComparer.Ordinal).Select(Resumo)]);

    public Task<IReadOnlyList<JsonObject>> ErrosDaValidacao(string fapiInteractionId, string role, CancellationToken cancelamento) =>
        Task.FromResult<IReadOnlyList<JsonObject>>([.. Erros().Where(l => LinhasEmMemoria.Texto(l, "trace_id") == fapiInteractionId && LinhasEmMemoria.Texto(l, "role") == role)
            .Select(l => new JsonObject
            {
                ["origem_regra"] = LinhasEmMemoria.Texto(l, "origem_regra"),
                ["campo"] = LinhasEmMemoria.Texto(l, "campo"),
                ["tipo_oficial"] = LinhasEmMemoria.Texto(l, "tipo_oficial"),
                ["palavra_chave"] = LinhasEmMemoria.Texto(l, "palavra_chave"),
                ["ocorrencias"] = LinhasEmMemoria.Inteiro(l, "ocorrencias"),
                ["caminho_exemplo"] = LinhasEmMemoria.Texto(l, "caminho_exemplo"),
                ["valor_mascarado"] = LinhasEmMemoria.Texto(l, "valor_mascarado"),
                ["esperado"] = LinhasEmMemoria.Texto(l, "esperado"),
            })]);

    public Task<IReadOnlyList<JsonObject>> Erros(FiltroDosErros filtro, int limite, int deslocamento, CancellationToken cancelamento) =>
        Task.FromResult<IReadOnlyList<JsonObject>>([.. Erros()
            .Where(l => (filtro.Role is null || LinhasEmMemoria.Texto(l, "role") == filtro.Role) && (filtro.Contraparte is null || LinhasEmMemoria.Texto(l, "contraparte") == filtro.Contraparte) && (filtro.Endpoint is null || LinhasEmMemoria.Texto(l, "endpoint") == filtro.Endpoint))
            .Where(l => (filtro.De is null || LinhasEmMemoria.Instante(l, "timestamp") >= filtro.De) && (filtro.Ate is null || LinhasEmMemoria.Instante(l, "timestamp") < filtro.Ate))
            .Where(l => InstituicaoPropria is null || !(LinhasEmMemoria.Texto(l, "role") == "CLIENT" && LinhasEmMemoria.Texto(l, "contraparte") == InstituicaoPropria))
            .GroupBy(l => string.Join('|', ChaveDoErro.Select(c => LinhasEmMemoria.Texto(l, c))))
            .Select(g =>
            {
                var ordem = g.OrderBy(l => LinhasEmMemoria.Instante(l, "timestamp")).ToList();
                var linha = new JsonObject();
                foreach (var coluna in ChaveDoErro)
                {
                    linha[coluna] = LinhasEmMemoria.Texto(ordem[0], coluna);
                }

                linha["primeira"] = LinhasEmMemoria.Instante(ordem[0], "timestamp").ToUnixTimeMilliseconds();
                linha["ultima"] = LinhasEmMemoria.Instante(ordem[^1], "timestamp").ToUnixTimeMilliseconds();
                linha["evidencia"] = LinhasEmMemoria.Texto(ordem[0], "trace_id");
                linha["ocorrencias"] = ordem.Sum(l => LinhasEmMemoria.Inteiro(l, "ocorrencias"));
                linha["respostas"] = (long)ordem.Count;
                return linha;
            })
            .OrderByDescending(l => filtro.PorImpacto ? l["respostas"]!.GetValue<long>() : 0).ThenByDescending(l => l["ultima"]!.GetValue<long>()).Skip(deslocamento).Take(limite + 1)]);

    public Task<IReadOnlyList<JsonObject>> Consultar(CriterioDaConsulta criterio, CancellationToken cancelamento) =>
        Task.FromResult<IReadOnlyList<JsonObject>>([.. Validacoes()
            .Where(l => LinhasEmMemoria.Instante(l, "timestamp") >= criterio.De && LinhasEmMemoria.Instante(l, "timestamp") < criterio.Ate && (criterio.Role is null || LinhasEmMemoria.Texto(l, "role") == criterio.Role))
            .Where(l => criterio.Valores.Contains(criterio.Tipo switch
            {
                "documentHashes" => $"{LinhasEmMemoria.Texto(l, "document_hash")}|{LinhasEmMemoria.Texto(l, "hmac_key_version")}",
                "accountHashes" => $"{LinhasEmMemoria.Texto(l, "account_hash")}|{LinhasEmMemoria.Texto(l, "hmac_key_version")}",
                "consentId" => LinhasEmMemoria.Texto(l, "consent_id"),
                _ => LinhasEmMemoria.Texto(l, "trace_id"),
            }))
            .OrderByDescending(l => LinhasEmMemoria.Instante(l, "timestamp")).Skip(criterio.Deslocamento).Take(criterio.Limite + 1).Select(Resumo)]);

    public Task<bool> Disponivel(CancellationToken cancelamento) => Task.FromResult(true);

    private IEnumerable<JsonObject> Validacoes() => LinhasEmMemoria.Finais(gravador, "validacoes", "role", "trace_id");

    private IEnumerable<JsonObject> Erros() => LinhasEmMemoria.Finais(gravador, "erros_validacao", "role", "contraparte", "endpoint", "campo", "tipo_oficial", "origem_regra", "trace_id");

    private static JsonObject Resumo(JsonObject l)
    {
        var resumo = new JsonObject
        {
            ["ts"] = LinhasEmMemoria.Instante(l, "timestamp").ToUnixTimeMilliseconds(),
            ["vem"] = LinhasEmMemoria.Instante(l, "validado_em").ToUnixTimeMilliseconds(),
            ["erros_de_negocio"] = LinhasEmMemoria.Inteiro(l, "erros_negocio") + LinhasEmMemoria.Inteiro(l, "erros_paginacao"),
            ["erros_schema"] = LinhasEmMemoria.Inteiro(l, "erros_schema"),
            ["erros_cabecalho"] = LinhasEmMemoria.Inteiro(l, "erros_cabecalho"),
        };
        foreach (var coluna in new[] { "trace_id", "role", "source", "client_org_id", "server_org_id", "familia", "endpoint", "versao_api", "consent_id", "resultado", "motivo", "regua_id", "commit_specs", "schema_hash", "versao_spec" })
        {
            resumo[coluna] = LinhasEmMemoria.Texto(l, coluna);
        }

        return resumo;
    }
}

/// <summary>As leituras da investigação sobre o gravador em memória, com o TTL das amostras pelo relógio.</summary>
internal sealed class InvestigacaoEmMemoria(GravadorEmMemoria gravador, TimeProvider tempo, int amostrasDias = 7) : ILeituraDaInvestigacao
{
    private static readonly string[] ColunasDaChave = ["role", "contraparte", "endpoint", "origem_regra", "campo", "tipo_oficial"];

    public Task<ErroDetalhado?> Erro(PartesDaChave partes, DateTimeOffset? de, DateTimeOffset? ate, CancellationToken cancelamento) =>
        Task.FromResult(Agregados(l => Da(partes, l) && LinhasEmMemoria.Texto(l, "contraparte") == partes.Contraparte && NoPeriodo(l, de, ate)).FirstOrDefault());

    private static bool NoPeriodo(JsonObject linha, DateTimeOffset? de, DateTimeOffset? ate) =>
        (de is null || LinhasEmMemoria.Instante(linha, "timestamp") >= de) && (ate is null || LinhasEmMemoria.Instante(linha, "timestamp") < ate);

    public Task<IReadOnlyList<ErroDetalhado>> ErrosDaFamilia(string role, string familia, DateTimeOffset de, DateTimeOffset ate, CancellationToken cancelamento) =>
        Task.FromResult<IReadOnlyList<ErroDetalhado>>([.. Agregados(l => LinhasEmMemoria.Texto(l, "role") == role && LinhasEmMemoria.Texto(l, "familia") == familia
            && LinhasEmMemoria.Instante(l, "timestamp") >= de && LinhasEmMemoria.Instante(l, "timestamp") < ate).OrderBy(e => e.Erro.PrimeiraVez)]);

    public Task<IReadOnlyList<string>> Contrapartes(PartesDaChave partes, DateTimeOffset? de, DateTimeOffset? ate, CancellationToken cancelamento) =>
        Task.FromResult<IReadOnlyList<string>>([.. Erros().Where(l => Da(partes, l) && NoPeriodo(l, de, ate)).Select(l => LinhasEmMemoria.Texto(l, "contraparte")).Distinct().Order(StringComparer.Ordinal)]);

    public Task<IReadOnlyList<(DateTimeOffset Hora, IReadOnlyList<string> Ids)>> InteracoesPorHora(PartesDaChave partes, DateTimeOffset de, DateTimeOffset ate, int porHora, CancellationToken cancelamento) =>
        Task.FromResult<IReadOnlyList<(DateTimeOffset, IReadOnlyList<string>)>>([.. LinhasEmMemoria.Finais(gravador, "xfapi_por_erro", "role", "contraparte", "endpoint", "origem_regra", "campo", "tipo_oficial", "hora", "trace_id")
            .Where(l => Da(partes, l) && LinhasEmMemoria.Texto(l, "contraparte") == partes.Contraparte && LinhasEmMemoria.Instante(l, "timestamp") >= de && LinhasEmMemoria.Instante(l, "timestamp") < ate)
            .GroupBy(l => LinhasEmMemoria.Instante(l, "hora"))
            .OrderByDescending(g => g.Key)
            .Select(g => (g.Key, (IReadOnlyList<string>)[.. g.OrderByDescending(l => LinhasEmMemoria.Instante(l, "timestamp")).Take(porHora).Select(l => LinhasEmMemoria.Texto(l, "trace_id"))]))]);

    public Task<IReadOnlyList<PosicaoDaResposta>> Posicoes(string traceId, string? role, CancellationToken cancelamento) =>
        Task.FromResult<IReadOnlyList<PosicaoDaResposta>>([.. LinhasEmMemoria.Finais(gravador, "validacoes", "role", "trace_id")
            .Where(l => LinhasEmMemoria.Texto(l, "trace_id") == traceId && (role is null || LinhasEmMemoria.Texto(l, "role") == role))
            .Select(l => new PosicaoDaResposta(
                traceId, LinhasEmMemoria.Texto(l, "role"), LinhasEmMemoria.Instante(l, "timestamp"), LinhasEmMemoria.Texto(l, "resultado"),
                LinhasEmMemoria.Texto(l, "log_topico"), (int)LinhasEmMemoria.Inteiro(l, "log_particao"), LinhasEmMemoria.Inteiro(l, "log_offset")))]);

    public Task<string?> Amostra(string traceId, string role, CancellationToken cancelamento) =>
        Task.FromResult(gravador.Linhas("amostras")
            .Where(l => LinhasEmMemoria.Texto(l, "trace_id") == traceId && LinhasEmMemoria.Texto(l, "role") == role && LinhasEmMemoria.Instante(l, "timestamp").AddDays(amostrasDias) > tempo.GetUtcNow())
            .Select(l => LinhasEmMemoria.Texto(l, "payload_mascarado")).FirstOrDefault());

    public Task<IReadOnlyList<string>> Caminhos(string traceId, string role, CancellationToken cancelamento) =>
        Task.FromResult<IReadOnlyList<string>>([.. Erros().Where(l => LinhasEmMemoria.Texto(l, "trace_id") == traceId && LinhasEmMemoria.Texto(l, "role") == role)
            .Select(l => LinhasEmMemoria.Texto(l, "caminho_exemplo")).Where(c => c.Length > 0).Distinct().Order(StringComparer.Ordinal)]);

    private static bool Da(PartesDaChave partes, JsonObject l) =>
        LinhasEmMemoria.Texto(l, "role") == partes.Role && LinhasEmMemoria.Texto(l, "endpoint") == partes.Endpoint && LinhasEmMemoria.Texto(l, "origem_regra") == partes.Origem
        && LinhasEmMemoria.Texto(l, "campo") == partes.Campo && LinhasEmMemoria.Texto(l, "tipo_oficial") == partes.Tipo;

    private IEnumerable<JsonObject> Erros() => LinhasEmMemoria.Finais(gravador, "erros_validacao", "role", "contraparte", "endpoint", "campo", "tipo_oficial", "origem_regra", "trace_id");

    private IEnumerable<ErroDetalhado> Agregados(Func<JsonObject, bool> filtro) =>
        Erros().Where(filtro)
            .GroupBy(l => string.Join('|', ColunasDaChave.Select(c => LinhasEmMemoria.Texto(l, c))))
            .Select(g =>
            {
                var ordem = g.OrderBy(l => LinhasEmMemoria.Instante(l, "timestamp")).ToList();
                var (primeira, ultima) = (ordem[0], ordem[^1]);
                return new ErroDetalhado(
                    new ErroObservado(
                        LinhasEmMemoria.Texto(primeira, "role"), LinhasEmMemoria.Texto(primeira, "contraparte"), LinhasEmMemoria.Texto(primeira, "endpoint"),
                        LinhasEmMemoria.Texto(primeira, "origem_regra"), LinhasEmMemoria.Texto(primeira, "campo"), LinhasEmMemoria.Texto(primeira, "tipo_oficial"),
                        LinhasEmMemoria.Instante(primeira, "timestamp"), LinhasEmMemoria.Instante(ultima, "timestamp"), LinhasEmMemoria.Texto(primeira, "trace_id"),
                        LinhasEmMemoria.Texto(ultima, "esperado"), LinhasEmMemoria.Texto(ultima, "valor_mascarado")),
                    LinhasEmMemoria.Texto(primeira, "familia"),
                    LinhasEmMemoria.Texto(ultima, "caminho_exemplo"),
                    ordem.Select(l => LinhasEmMemoria.Texto(l, "trace_id")).Distinct().Count(),
                    ordem.Sum(l => LinhasEmMemoria.Inteiro(l, "ocorrencias")));
            });
}

/// <summary>O log do MQD em memória: o valor de cada evento pela posição, com o que já saiu da retenção removível.</summary>
internal sealed class LogDoCorpoEmMemoria : ILeituraDoLog
{
    private readonly Dictionary<(string, int, long), byte[]> _eventos = [];

    public int Leituras { get; private set; }

    /// <summary>Chamado antes de cada leitura, para conferir o que já estava registrado.</summary>
    public Action? AoLer { get; set; }

    public void Guardar(string topico, int particao, long offset, byte[] valor)
    {
        lock (_eventos)
        {
            _eventos[(topico, particao, offset)] = valor;
        }
    }

    public Task<byte[]?> Ler(string topico, int particao, long offset, CancellationToken cancelamento)
    {
        lock (_eventos)
        {
            AoLer?.Invoke();
            Leituras++;
            return Task.FromResult(_eventos.GetValueOrDefault((topico, particao, offset)));
        }
    }

    public IReadOnlyList<MensagemDoLog> Todos()
    {
        lock (_eventos)
        {
            return [.. _eventos.OrderBy(e => e.Key.Item3).Select(e => new MensagemDoLog(e.Key.Item1, e.Key.Item2, e.Key.Item3, e.Value))];
        }
    }
}

/// <summary>
/// A API do MQD com tudo em memória: indicadores, estado, investigação, log, configuração e catálogo de réguas, mais o
/// worker que grava eventos pela régua e configuração vigentes.
/// </summary>
internal sealed class ApiEmMemoria : IDisposable
{
    private readonly Fabrica _fabrica;
    private long _offset;

    public ApiEmMemoria(DateTimeOffset agora, params Dominio.Regua.Regua[] reguasExtras)
    {
        Avaliacao = new AvaliacaoEmMemoria(agora, opcoes: new OpcoesDoMqd { TokenDeServico = EventosDeTeste.Token });
        Catalogo = new CatalogoDeReguas([FormatoDaRegua.Embutida(), .. reguasExtras]);
        Vigente = new ConfiguracaoVigente(Avaliacao.Opcoes, Catalogo, Configuracao);
        Resultados = new ResultadosEmMemoria(Avaliacao.Gravador);
        Investigacao = new InvestigacaoEmMemoria(Avaliacao.Gravador, Avaliacao.Tempo);
        var estado = new EstadoEmMemoria();
        Worker = new GravacaoDoLote(Avaliacao.Opcoes, new ValidacaoVigente(Vigente, Avaliacao.Gravador, Avaliacao.Opcoes, Avaliacao.Tempo), estado, estado, Avaliacao.Gravador, new MetricasDoWorker());
        Avaliador = new Mqd.Servico.Avaliacao.Avaliador(
            Avaliacao.Opcoes, Avaliacao.Leitura, Avaliacao.Indicadores, Avaliacao.Cliente, Avaliacao.Repositorio, Avaliacao.Notificador, Avaliacao.Tempo,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Mqd.Servico.Avaliacao.Avaliador>.Instance, Vigente);
        Executor = new Mqd.Servico.Reprocessamento.ExecutorDeReprocessamentos(
            Avaliacao.Opcoes, Reprocessamentos, new PeriodoEmMemoria(Log), new SubstituicaoEmMemoria(Avaliacao.Gravador), Avaliacao.Gravador, Avaliacao.Gravador,
            Avaliacao.Leitura, Vigente, Avaliacao.Tempo, Microsoft.Extensions.Logging.Abstractions.NullLogger<Mqd.Servico.Reprocessamento.ExecutorDeReprocessamentos>.Instance);
        _fabrica = new Fabrica(this);
    }

    public AvaliacaoEmMemoria Avaliacao { get; }

    public Microsoft.Extensions.Time.Testing.FakeTimeProvider Tempo => Avaliacao.Tempo;

    public GravadorEmMemoria Gravador => Avaliacao.Gravador;

    public IRepositorioDeEstado Estado => Avaliacao.Repositorio;

    public ConfiguracaoEmMemoria Configuracao { get; } = new();

    public CatalogoDeReguas Catalogo { get; }

    public ConfiguracaoVigente Vigente { get; }

    public ResultadosEmMemoria Resultados { get; }

    public InvestigacaoEmMemoria Investigacao { get; }

    public LogDoCorpoEmMemoria Log { get; } = new();

    public GravacaoDoLote Worker { get; }

    /// <summary>Tudo o que a aplicação escreveu no log, em qualquer nível.</summary>
    public System.Collections.Concurrent.ConcurrentQueue<string> Logs { get; } = new();

    /// <summary>O avaliador que lê a configuração vigente (RN80).</summary>
    public Mqd.Servico.Avaliacao.Avaliador Avaliador { get; }

    public Mqd.Servico.Reprocessamento.ReprocessamentosEmMemoria Reprocessamentos { get; } = new();

    public Mqd.Servico.RetornoOficial.RetornoEmMemoria Retorno { get; } = new();

    public Mqd.Servico.Reprocessamento.ExecutorDeReprocessamentos Executor { get; }

    public void Dispose() => _fabrica.Dispose();

    /// <summary>Grava os eventos pelo worker, com o <c>timestamp</c> dado, e guarda cada um no log pela posição.</summary>
    public async Task<ResumoDaGravacao> Gravar(DateTimeOffset quando, params JsonObject[] eventos)
    {
        var mensagens = eventos.Select(e =>
        {
            e["timestamp"] = quando.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
            var bytes = Encoding.UTF8.GetBytes(e.ToJsonString());
            var offset = Interlocked.Increment(ref _offset);
            var topico = e["eventType"]?.GetValue<string>() == "paginacao.concluida" ? "mqd.paginacao.concluida" : "mqd.resposta.capturada";
            Log.Guardar(topico, 0, offset, bytes);
            return new MensagemDoLog(topico, 0, offset, bytes);
        }).ToList();
        return await Worker.Gravar(mensagens, CancellationToken.None);
    }

    public Task<(HttpStatusCode Status, JsonNode? Corpo, HttpResponseMessage Resposta)> Pedir(HttpMethod metodo, string caminho, JsonNode? corpo = null, IReadOnlyDictionary<string, string>? cabecalhos = null) =>
        Enviar(metodo, caminho, corpo is null ? null : new StringContent(corpo.ToJsonString(), Encoding.UTF8, "application/json"), cabecalhos);

    /// <summary>O arquivo do retorno oficial em <c>multipart/form-data</c>, como o BFF envia.</summary>
    public Task<(HttpStatusCode Status, JsonNode? Corpo, HttpResponseMessage Resposta)> EnviarArquivo(string tipo, byte[] arquivo, string nome = "retorno.csv")
    {
        var formulario = new MultipartFormDataContent { { new StringContent(tipo), "tipo" }, { new ByteArrayContent(arquivo), "arquivo", nome } };
        return Enviar(HttpMethod.Post, "/api/v1/retornos-oficiais", formulario, new Dictionary<string, string> { ["X-Motivo"] = "retorno da semana" });
    }

    public async Task<(HttpStatusCode Status, JsonNode? Corpo, HttpResponseMessage Resposta)> Enviar(HttpMethod metodo, string caminho, HttpContent? conteudo, IReadOnlyDictionary<string, string>? cabecalhos = null, bool comToken = true)
    {
        using var cliente = _fabrica.CreateClient();
        if (comToken)
        {
            cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", EventosDeTeste.Token);
        }

        using var pedido = new HttpRequestMessage(metodo, new Uri(caminho, UriKind.Relative));
        pedido.Headers.Add("X-Correlation-Id", "c-1");
        pedido.Headers.Add("X-Usuario", "tiago");
        pedido.Headers.Add("X-Perfil", "configuracao");
        foreach (var (nome, valor) in cabecalhos ?? new Dictionary<string, string>())
        {
            pedido.Headers.Remove(nome);
            pedido.Headers.TryAddWithoutValidation(nome, valor);
        }

        pedido.Content = conteudo;
        var resposta = await cliente.SendAsync(pedido, CancellationToken.None);
        var texto = await resposta.Content.ReadAsStringAsync(CancellationToken.None);
        var json = resposta.Content.Headers.ContentType?.MediaType?.Contains("json", StringComparison.Ordinal) == true && texto.Length > 0 ? JsonNode.Parse(texto) : null;
        return (resposta.StatusCode, json, resposta);
    }

    private sealed class LagFixo : ILagDoLog
    {
        public Task<long?> Lag(CancellationToken cancelamento) => Task.FromResult<long?>(0);
    }

    private sealed class Fabrica(ApiEmMemoria api) : WebApplicationFactory<Mqd.Host.MarcaDoHost>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Mqd:Papeis", "api");
            builder.UseSetting("Mqd:TokenDeServico", EventosDeTeste.Token);
            builder.ConfigureLogging(l => l.SetMinimumLevel(Microsoft.Extensions.Logging.LogLevel.Trace).AddProvider(new CapturaDoLog(api.Logs)));
            builder.UseSetting("Mqd:ClickHouse:Url", "http://127.0.0.1:1/");
            builder.ConfigureServices(s =>
            {
                s.AddSingleton<TimeProvider>(api.Tempo);
                s.AddSingleton(api.Avaliacao.Opcoes);
                s.AddSingleton<ILeituraDeIndicadores>(api.Avaliacao.Leitura);
                s.AddSingleton(api.Estado);
                s.AddSingleton<IClienteOficial>(api.Avaliacao.Cliente);
                s.AddSingleton<ILagDoLog>(new LagFixo());
                s.AddSingleton<ILeituraDeResultados>(api.Resultados);
                s.AddSingleton<ILeituraDaInvestigacao>(api.Investigacao);
                s.AddSingleton<ILeituraDoLog>(api.Log);
                s.AddSingleton<IRepositorioDeConfiguracao>(api.Configuracao);
                s.AddSingleton(api.Catalogo);
                s.AddSingleton(api.Vigente);
                s.AddSingleton<Mqd.Servico.Reprocessamento.IRepositorioDeReprocessamentos>(api.Reprocessamentos);
                s.AddSingleton<Mqd.Servico.RetornoOficial.IRepositorioDoRetorno>(api.Retorno);
            });
        }
    }
}

/// <summary>O período lido do log em memória, em lotes, pela ordem dos offsets.</summary>
internal sealed class PeriodoEmMemoria(LogDoCorpoEmMemoria log) : Mqd.Servico.Reprocessamento.ILeituraDoPeriodo
{
    public async IAsyncEnumerable<IReadOnlyList<MensagemDoLog>> Ler(DateTimeOffset de, DateTimeOffset ate, int tamanhoDoLote, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancelamento)
    {
        await Task.Yield();
        foreach (var lote in log.Todos().Chunk(tamanhoDoLote))
        {
            yield return lote;
        }
    }
}

/// <summary>A substituição sobre o gravador em memória, com a mesma semântica da do ClickHouse.</summary>
internal sealed class SubstituicaoEmMemoria(GravadorEmMemoria gravador) : Mqd.Servico.Reprocessamento.ISubstituicaoDeResultados
{
    public async Task Substituir(string reprocessamentoId, string reguaNova, IReadOnlyList<JsonObject> validacoes, IReadOnlyList<JsonObject> erros, DateTimeOffset agora, CancellationToken cancelamento)
    {
        var chaves = validacoes.Select(v => (LinhasEmMemoria.Texto(v, "role"), LinhasEmMemoria.Texto(v, "trace_id"))).ToHashSet();
        bool Da(JsonObject l) => chaves.Contains((LinhasEmMemoria.Texto(l, "role"), LinhasEmMemoria.Texto(l, "trace_id")));
        var antigas = LinhasEmMemoria.Finais(gravador, "validacoes", "role", "trace_id").Where(Da).ToList();
        var reguas = antigas.ToDictionary(a => LinhasEmMemoria.Texto(a, "trace_id"), a => LinhasEmMemoria.Texto(a, "regua_id"));
        var errosAntigos = gravador.Linhas("erros_validacao").Where(Da).ToList();
        await gravador.Inserir(
            "resultados_substituidos",
            [.. antigas.Select(a => ("validacoes", a)).Concat(errosAntigos.Select(e => ("erros_validacao", e)))
                .Select(s => Mqd.Servico.Reprocessamento.SubstituicaoNoClickHouse.Substituida(reprocessamentoId, s.Item1, s.Item2, reguas.GetValueOrDefault(LinhasEmMemoria.Texto(s.Item2, "trace_id"), ""), reguaNova, agora))],
            cancelamento);
        if (gravador.Tabelas.TryGetValue("erros_validacao", out var linhas))
        {
            linhas.RemoveAll(Da);
        }

        await gravador.Inserir("validacoes", validacoes, cancelamento);
        await gravador.Inserir("erros_validacao", erros, cancelamento);
    }
}

/// <summary>Guarda cada mensagem de log, com os valores do escopo e da exceção, para conferir o que nunca pode aparecer.</summary>
internal sealed class CapturaDoLog(System.Collections.Concurrent.ConcurrentQueue<string> destino) : Microsoft.Extensions.Logging.ILoggerProvider
{
    public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName) => new Registro(destino, categoryName);

    public void Dispose()
    {
    }

    private sealed class Registro(System.Collections.Concurrent.ConcurrentQueue<string> destino, string categoria) : Microsoft.Extensions.Logging.ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            destino.Enqueue($"{categoria} escopo {state}");
            return null;
        }

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            destino.Enqueue($"{categoria} {formatter(state, exception)} {exception}");
    }
}
