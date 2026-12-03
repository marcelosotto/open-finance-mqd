using System.Globalization;
using System.Text.Json.Nodes;
using Mqd.Dominio.Indicadores;
using Mqd.Dominio.Validacao;
using Mqd.Servico.Indicadores;

namespace Mqd.Testes;

/// <summary>
/// As leituras dos indicadores sobre as linhas do <see cref="GravadorEmMemoria"/>, com a mesma semântica das consultas
/// no ClickHouse: a última linha de cada validação vale (<c>FINAL</c>) e o recorte da prévia é o de RN15.
/// </summary>
internal sealed class LeituraEmMemoria(GravadorEmMemoria gravador, string ambienteDaPrevia = "producao") : ILeituraDeIndicadores
{
    public Task<IReadOnlyList<(DateTimeOffset Periodo, Contagem Contagem)>> Serie(CorteDosIndicadores corte, DateTimeOffset de, DateTimeOffset ate, Granularidade granularidade, CancellationToken cancelamento) =>
        Task.FromResult<IReadOnlyList<(DateTimeOffset, Contagem)>>([.. Validacoes(corte, de, ate)
            .GroupBy(l =>
            {
                var t = Instante(l, "timestamp");
                return granularidade switch
                {
                    Granularidade.Dia => new DateTimeOffset(t.Year, t.Month, t.Day, 0, 0, 0, TimeSpan.Zero),
                    Granularidade.Minuto => new DateTimeOffset(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0, TimeSpan.Zero),
                    _ => new DateTimeOffset(t.Year, t.Month, t.Day, t.Hour, 0, 0, TimeSpan.Zero),
                };
            })
            .OrderBy(g => g.Key)
            .Select(g => (g.Key, Contar(g)))]);

    public Task<IReadOnlyDictionary<string, Contagem>> Agrupada(CorteDosIndicadores corte, string coluna, DateTimeOffset de, DateTimeOffset ate, CancellationToken cancelamento) =>
        Task.FromResult<IReadOnlyDictionary<string, Contagem>>(Validacoes(corte, de, ate).GroupBy(l => Texto(l, coluna)).ToDictionary(g => g.Key, Contar, StringComparer.Ordinal));

    public Task<IReadOnlyList<ErroObservado>> Erros(CancellationToken cancelamento) =>
        Task.FromResult<IReadOnlyList<ErroObservado>>([.. gravador.Linhas("erros_validacao")
            .GroupBy(l => (Texto(l, "role"), Texto(l, "contraparte"), Texto(l, "endpoint"), Texto(l, "origem_regra"), Texto(l, "campo"), Texto(l, "tipo_oficial")))
            .Select(g =>
            {
                var ordem = g.OrderBy(l => Instante(l, "timestamp")).ToList();
                var (role, contraparte, endpoint, origem, campo, tipo) = g.Key;
                return new ErroObservado(role, contraparte, endpoint, origem, campo, tipo, Instante(ordem[0], "timestamp"), Instante(ordem[^1], "timestamp"), Texto(ordem[0], "trace_id"), Texto(ordem[^1], "esperado"), Texto(ordem[^1], "valor_mascarado"), ordem.All(l => (l["reprocessamento_id"]?.ToString() ?? "").Length > 0));
            })]);

    public Task<long> ValidadasDesde(string role, string contraparte, string endpoint, DateTimeOffset desde, CancellationToken cancelamento) =>
        Task.FromResult((long)Finais().Count(l => Texto(l, "role") == role && Texto(l, "contraparte") == contraparte && Texto(l, "endpoint") == endpoint && Instante(l, "timestamp") > desde && Texto(l, "resultado") != "not_validated"));

    public Task<IReadOnlyList<string>> Interacoes(ErroObservado erro, int limite, CancellationToken cancelamento) =>
        Task.FromResult<IReadOnlyList<string>>([.. gravador.Linhas("xfapi_por_erro")
            .Where(l => Texto(l, "role") == erro.Role && Texto(l, "contraparte") == erro.Contraparte && Texto(l, "endpoint") == erro.Endpoint && Texto(l, "campo") == erro.Campo && Texto(l, "tipo_oficial") == erro.Tipo)
            .OrderByDescending(l => Instante(l, "timestamp")).Take(limite).Select(l => Texto(l, "trace_id"))]);

    public Task<TimeSpan?> Atraso(DateTimeOffset desde, CancellationToken cancelamento)
    {
        var recentes = Finais().Where(l => Instante(l, "validado_em") >= desde && (l["reprocessamento_id"]?.ToString() ?? "").Length == 0).ToList();
        return Task.FromResult<TimeSpan?>(recentes.Count == 0 ? null : recentes.Max(l => Instante(l, "validado_em") - Instante(l, "timestamp")));
    }

    /// <summary>Uma linha de <c>validacoes</c> como o worker grava, para montar cenários de volume sem validar.</summary>
    public static JsonObject Linha(string role, string contraparte, string familia, string endpoint, DateTimeOffset quando, string resultado = "valid", int errosSchema = 0, string source = "trafego", string environment = "producao", bool noEscopo = true) => new()
    {
        ["trace_id"] = Guid.NewGuid().ToString(),
        ["timestamp"] = Texto(quando),
        ["validado_em"] = Texto(quando.AddSeconds(5)),
        ["role"] = role,
        ["source"] = source,
        ["environment"] = environment,
        ["contraparte"] = contraparte,
        ["familia"] = familia,
        ["endpoint"] = endpoint,
        ["no_escopo_oficial"] = noEscopo ? 1 : 0,
        ["resultado"] = resultado,
        ["erros_schema"] = errosSchema,
    };

    private static string Texto(DateTimeOffset instante) => instante.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);

    private IEnumerable<JsonObject> Finais() =>
        gravador.Linhas("validacoes").GroupBy(l => (Texto(l, "role"), Texto(l, "trace_id"))).Select(g => g.Last());

    /// <summary>Como <c>Mqd__Indicadores__InstituicaoPropria</c> (spec 014).</summary>
    public string? InstituicaoPropria { get; set; }

    private IEnumerable<JsonObject> Validacoes(CorteDosIndicadores corte, DateTimeOffset de, DateTimeOffset ate) =>
        Finais().Where(l =>
        {
            var t = Instante(l, "timestamp");
            return t >= de && t < ate
                && !(InstituicaoPropria is not null && Texto(l, "role") == "CLIENT" && Texto(l, "contraparte") == InstituicaoPropria)
                && (corte.Role is null || Texto(l, "role") == corte.Role)
                && (corte.Contraparte is null || Texto(l, "contraparte") == corte.Contraparte)
                && (corte.Familia is null || Texto(l, "familia") == corte.Familia)
                && (corte.Endpoint is null || Texto(l, "endpoint") == corte.Endpoint)
                && (!corte.SoPrevia || (Texto(l, "role") == Codigos.De(Role.Server) && Texto(l, "source") == "trafego" && Texto(l, "environment") == ambienteDaPrevia && l["no_escopo_oficial"]!.GetValue<int>() == 1));
        });

    private static Contagem Contar(IEnumerable<JsonObject> linhas)
    {
        var lista = linhas.ToList();
        var validadas = lista.Where(l => Texto(l, "resultado") != "not_validated").ToList();
        return new Contagem(lista.Count, validadas.Count, validadas.Count(l => l["erros_schema"]!.GetValue<int>() > 0), lista.Count(l => Texto(l, "resultado") == "invalid"), lista.Count - validadas.Count);
    }

    private static string Texto(JsonObject linha, string coluna) => linha[coluna]!.GetValue<string>();

    private static DateTimeOffset Instante(JsonObject linha, string coluna) =>
        DateTimeOffset.ParseExact(Texto(linha, coluna), "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
}
