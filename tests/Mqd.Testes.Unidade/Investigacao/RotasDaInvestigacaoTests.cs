using System.Net;
using System.Text.Json.Nodes;
using Mqd.Servico.Api;

namespace Mqd.Testes.Unidade.Investigacao;

public sealed class RotasDaInvestigacaoTests : IDisposable
{
    private const string OutraTransmissora = "cccccccc-3333-4333-8333-333333333333";
    private static readonly DateTimeOffset Agora = new(2026, 12, 10, 14, 5, 0, TimeSpan.Zero);
    private readonly ApiEmMemoria _api = new(Agora);

    public void Dispose() => _api.Dispose();

    private static JsonObject Invalida(string? contraparte = null, string role = "CLIENT")
    {
        var evento = EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido(), role: role);
        if (contraparte is not null)
        {
            evento["serverOrgId"] = contraparte;
        }

        return evento;
    }

    private async Task<string> ChaveDoAmount()
    {
        var (status, erros, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/erros?contraparte={EventosDeTeste.BancoBeta}");
        Assert.True(status == HttpStatusCode.OK, erros?.ToJsonString());
        var amount = erros!["itens"]!.AsArray().Where(e => e!["campo"]!.GetValue<string>().EndsWith("amount", StringComparison.Ordinal)).ToList();
        Assert.True(amount.Count == 1, erros.ToJsonString());
        return amount[0]!["chave"]!.GetValue<string>();
    }

    [Fact]
    public async Task Erros_no_periodo_e_por_impacto()
    {
        var corpo = EventosDeTeste.CorpoComAmountInvalido();
        corpo["data"]![0]!["creditDebitType"] = "X";
        await _api.Gravar(Agora.AddDays(-20), Invalida());
        await _api.Gravar(Agora.AddHours(-2), EventosDeTeste.Resposta(corpo), EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido()));
        await _api.Gravar(Agora.AddHours(-1), EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido()));

        var de = Uri.EscapeDataString(Agora.AddDays(-1).ToString("O"));
        var ate = Uri.EscapeDataString(Agora.ToString("O"));
        var (status, erros, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/erros?contraparte={EventosDeTeste.BancoBeta}&de={de}&ate={ate}&ordem=impacto");
        Assert.Equal(HttpStatusCode.OK, status);
        var itens = erros!["itens"]!.AsArray();
        Assert.Equal(2, itens.Count);
        Assert.EndsWith("amount", itens[0]!["campo"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(3, itens[0]!["respostas"]!.GetValue<int>());
        Assert.Equal(1, itens[1]!["respostas"]!.GetValue<int>());

        var (_, recentes, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/erros?contraparte={EventosDeTeste.BancoBeta}&de={de}");
        Assert.Equal(2, recentes!["itens"]!.AsArray().Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.Pedir(HttpMethod.Get, "/api/v1/erros?ordem=campo")).Status);

        // Spec 014: com a própria instituição configurada, os erros dela como contraparte CLIENT saem da lista.
        _api.Resultados.InstituicaoPropria = EventosDeTeste.BancoBeta;
        var (_, semAPropria, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/erros?contraparte={EventosDeTeste.BancoBeta}&de={de}");
        Assert.Empty(semAPropria!["itens"]!.AsArray());
        _api.Resultados.InstituicaoPropria = null;
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.Pedir(HttpMethod.Get, $"/api/v1/erros?de={ate}&ate={de}")).Status);
    }

    [Fact]
    public async Task O_erro_traz_a_evidencia_as_afetadas_e_as_interacoes_por_hora()
    {
        var primeira = Invalida();
        await _api.Gravar(Agora.AddHours(-3), primeira);
        await _api.Gravar(Agora.AddHours(-1), Invalida(), Invalida(OutraTransmissora));
        var chave = await ChaveDoAmount();

        var (status, erro, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/erros/{chave}");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(("pattern", "1500.5", primeira["fapiInteractionId"]!.GetValue<string>(), "novo"), (erro!["tipoOficial"]!.GetValue<string>(), erro["valorMascarado"]!.GetValue<string>(), erro["primeiraEvidencia"]!.GetValue<string>(), erro["estado"]!.GetValue<string>()));
        Assert.Equal("/data/0/transactionAmount/amount", erro["caminhoExemplo"]!.GetValue<string>());
        Assert.NotEmpty(erro["esperado"]!.GetValue<string>());
        Assert.Equal((2, 2), (erro["respostas"]!.GetValue<int>(), erro["ocorrencias"]!.GetValue<int>()));
        Assert.Equal([EventosDeTeste.BancoBeta, OutraTransmissora], erro["instituicoesAfetadas"]!.AsArray().Select(a => a!.GetValue<string>()));
        Assert.Equal([1, 1], erro["interacoesPorHora"]!.AsArray().Select(h => h!["fapiInteractionIds"]!.AsArray().Count));
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Pedir(HttpMethod.Get, "/api/v1/erros/naoexiste")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Pedir(HttpMethod.Get, $"/api/v1/erros/{(PartesDaChave.Ler(chave)! with { Campo = "outro" }).Chave}")).Status);
        Assert.Null(PartesDaChave.Ler("@@@"));
    }

    /// <summary>Spec 013: o detalhe do erro contado só no período do seletor.</summary>
    [Fact]
    public async Task O_erro_no_periodo_conta_so_as_ocorrencias_dele()
    {
        var primeira = Invalida();
        await _api.Gravar(Agora.AddHours(-3), primeira);
        await _api.Gravar(Agora.AddHours(-1), Invalida(), Invalida(OutraTransmissora));
        var chave = await ChaveDoAmount();
        string Instante(DateTimeOffset t) => Uri.EscapeDataString(t.ToString("O"));

        var (_, antigo, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/erros/{chave}?de={Instante(Agora.AddHours(-4))}&ate={Instante(Agora.AddHours(-2))}");
        Assert.Equal((1, primeira["fapiInteractionId"]!.GetValue<string>()), (antigo!["respostas"]!.GetValue<int>(), antigo["primeiraEvidencia"]!.GetValue<string>()));
        Assert.Equal([EventosDeTeste.BancoBeta], antigo["instituicoesAfetadas"]!.AsArray().Select(a => a!.GetValue<string>()));
        Assert.Equal([1], antigo["interacoesPorHora"]!.AsArray().Select(h => h!["fapiInteractionIds"]!.AsArray().Count));

        var (_, recente, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/erros/{chave}?de={Instante(Agora.AddHours(-2))}");
        Assert.Equal(1, recente!["respostas"]!.GetValue<int>());
        Assert.Equal([EventosDeTeste.BancoBeta, OutraTransmissora], recente["instituicoesAfetadas"]!.AsArray().Select(a => a!.GetValue<string>()));

        var (status, vazio, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/erros/{chave}?de={Instante(Agora.AddMinutes(-30))}&ate={Instante(Agora)}");
        Assert.Equal((HttpStatusCode.NotFound, "Erro sem ocorrência no período"), (status, vazio!["title"]!.GetValue<string>()));
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.Pedir(HttpMethod.Get, $"/api/v1/erros/{chave}?de={Instante(Agora)}&ate={Instante(Agora.AddHours(-1))}")).Status);
    }

    [Fact]
    public async Task O_corpo_sai_da_amostra_com_os_destaques_e_sem_cache()
    {
        var evento = Invalida();
        await _api.Gravar(Agora.AddHours(-1), evento);
        var id = evento["fapiInteractionId"]!.GetValue<string>();

        var (status, corpo, resposta) = await _api.Pedir(HttpMethod.Get, $"/api/v1/respostas/{id}/corpo");
        Assert.Equal((HttpStatusCode.OK, "amostra", true), (status, corpo!["origem"]!.GetValue<string>(), corpo["mascarado"]!.GetValue<bool>()));
        Assert.Equal(["/data/0/transactionAmount/amount"], corpo["destaques"]!.AsArray().Select(d => d!.GetValue<string>()));
        Assert.Equal("no-store", resposta.Headers.CacheControl!.ToString());
        Assert.Equal(0, _api.Log.Leituras);
    }

    [Fact]
    public async Task Sem_amostra_o_corpo_sai_do_log_mascarado_e_nada_e_gravado()
    {
        var evento = EventosDeTeste.Resposta();
        var original = evento["body"]!["data"]![0]!["transactionName"]!.GetValue<string>();
        await _api.Gravar(Agora.AddDays(-3), evento);
        var linhas = _api.Gravador.Tabelas.Sum(t => t.Value.Count);

        var (status, corpo, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/respostas/{evento["fapiInteractionId"]}/corpo?role=CLIENT");
        Assert.Equal((HttpStatusCode.OK, "log", 1), (status, corpo!["origem"]!.GetValue<string>(), _api.Log.Leituras));
        var mascarado = corpo["corpo"]!["data"]![0]!["transactionName"]!.GetValue<string>();
        Assert.NotEqual(original, mascarado);
        Assert.Contains('*', mascarado);
        Assert.Empty(corpo["destaques"]!.AsArray());
        Assert.Equal(linhas, _api.Gravador.Tabelas.Sum(t => t.Value.Count));
    }

    [Fact]
    public async Task Corpo_em_texto_ou_ausente_no_log()
    {
        var texto = EventosDeTeste.Resposta();
        texto["body"] = "não é json";
        var embutido = EventosDeTeste.Resposta();
        embutido["body"] = """{"cpfNumber":"12345678901"}""";
        await _api.Gravar(Agora.AddDays(-1), texto, embutido);
        var (_, deTexto, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/respostas/{texto["fapiInteractionId"]}/corpo");
        Assert.DoesNotContain("não é json", deTexto!["corpo"]!.GetValue<string>(), StringComparison.Ordinal);
        var (_, deEmbutido, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/respostas/{embutido["fapiInteractionId"]}/corpo");
        Assert.DoesNotContain("12345678901", deEmbutido!["corpo"]!.ToJsonString(), StringComparison.Ordinal);

        var semCorpo = EventosDeTeste.Resposta();
        semCorpo["body"] = null;
        semCorpo["bodySkipReason"] = "body_too_large";
        await _api.Gravar(Agora.AddDays(-1), semCorpo);
        var (status, vazio, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/respostas/{semCorpo["fapiInteractionId"]}/corpo");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Null(vazio!["corpo"]);
    }

    [Fact]
    public async Task Depois_da_retencao_o_corpo_responde_410_e_a_validacao_avisa()
    {
        var antiga = Invalida();
        var valida = EventosDeTeste.Resposta();
        await _api.Gravar(Agora.AddDays(-10), antiga, valida);
        var id = antiga["fapiInteractionId"]!.GetValue<string>();

        Assert.Equal(HttpStatusCode.Gone, (await _api.Pedir(HttpMethod.Get, $"/api/v1/respostas/{id}/corpo")).Status);
        var (_, validacao, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/validacoes/{id}");
        Assert.Equal([RotasDaInvestigacao.AvisoDeAmostraExpirada], validacao!["avisos"]!.AsArray().Select(a => a!.GetValue<string>()));
        Assert.Null(validacao["corpoDisponivelAte"]);
        Assert.NotEmpty(validacao["erros"]!.AsArray());
        var (_, semAviso, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/validacoes/{valida["fapiInteractionId"]}");
        Assert.Empty(semAviso!["avisos"]!.AsArray());

        var recente = EventosDeTeste.Resposta();
        await _api.Gravar(Agora.AddDays(-2), recente);
        var (_, comCorpo, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/validacoes/{recente["fapiInteractionId"]}");
        Assert.Equal("2026-12-15T14:05:00.000Z", comCorpo!["corpoDisponivelAte"]!.GetValue<string>());
    }

    [Fact]
    public async Task Corpo_inexistente_ambiguo_ou_com_role_invalido()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Pedir(HttpMethod.Get, $"/api/v1/respostas/{Guid.NewGuid()}/corpo")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.Pedir(HttpMethod.Get, $"/api/v1/respostas/{Guid.NewGuid()}/corpo?role=OUTRO")).Status);
        var id = Guid.NewGuid().ToString();
        await _api.Gravar(Agora.AddHours(-1), EventosDeTeste.Resposta(fapiInteractionId: id), EventosDeTeste.Resposta(fapiInteractionId: id, role: "SERVER"));
        Assert.Equal(HttpStatusCode.Conflict, (await _api.Pedir(HttpMethod.Get, $"/api/v1/respostas/{id}/corpo")).Status);
    }

    [Fact]
    public async Task O_corpo_bruto_fica_desligado()
    {
        var (status, problema, _) = await _api.Pedir(HttpMethod.Post, $"/api/v1/respostas/{Guid.NewGuid()}/corpo-bruto", new JsonObject { ["acessoId"] = Guid.NewGuid().ToString(), ["justificativa"] = "investigar o defeito" });
        Assert.Equal((HttpStatusCode.Forbidden, "urn:mqd:corpo-bruto-desligado"), (status, problema!["type"]!.GetValue<string>()));
        _api.Avaliacao.Opcoes.AcessoAoCorpoBruto = true;
        Assert.Equal(HttpStatusCode.Forbidden, (await _api.Pedir(HttpMethod.Post, $"/api/v1/respostas/{Guid.NewGuid()}/corpo-bruto", new JsonObject())).Status);
    }

    [Fact]
    public async Task Exporta_a_evidencia_da_familia_sem_dado_pessoal()
    {
        var evento = Invalida(role: "SERVER");
        evento["source"] = "trafego";
        evento["environment"] = "producao";
        var nome = evento["body"]!["data"]![0]!["transactionName"]!.GetValue<string>();
        var valida = EventosDeTeste.Resposta(role: "SERVER");
        valida["source"] = "trafego";
        valida["environment"] = "producao";
        await _api.Gravar(Agora.AddDays(-2), evento, valida);

        var de = Uri.EscapeDataString("2026-12-01T00:00:00Z");
        var ate = Uri.EscapeDataString("2026-12-11T00:00:00Z");
        var (status, evidencia, resposta) = await _api.Pedir(HttpMethod.Get, $"/api/v1/evidencias?family=accounts&de={de}&ate={ate}");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("attachment; filename=\"evidencia-accounts-20261201-20261211.json\"", resposta.Content.Headers.ContentDisposition!.ToString());
        var dia = Assert.Single(evidencia!["serieDoIc"]!.AsArray())!;
        Assert.Equal((2, 0.5), (dia["validadas"]!.GetValue<int>(), dia["ic"]!.GetValue<double>()));
        var erro = evidencia["erros"]!.AsArray().Single(e => e!["tipoOficial"]!.GetValue<string>() == "pattern")!;
        Assert.Equal(evento["fapiInteractionId"]!.GetValue<string>(), erro["primeiraEvidencia"]!.GetValue<string>());
        Assert.Null(erro["corrigidoEm"]);
        Assert.Empty(evidencia["tickets"]!.AsArray());
        Assert.Equal([RotasDaInvestigacao.AvisoDosTickets], evidencia["avisos"]!.AsArray().Select(a => a!.GetValue<string>()));
        Assert.DoesNotContain(nome, evidencia.ToJsonString(), StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.BadRequest, (await _api.Pedir(HttpMethod.Get, "/api/v1/evidencias?family=accounts")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.Pedir(HttpMethod.Get, $"/api/v1/evidencias?de={de}&ate={ate}")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.Pedir(HttpMethod.Get, $"/api/v1/evidencias?family=accounts&de={ate}&ate={de}")).Status);
    }
}
