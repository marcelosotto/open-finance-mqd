using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Time.Testing;
using Mqd.Regua.Geracao;
using Mqd.Servico.Ingestao;

namespace Mqd.Testes.Unidade.Ingestao;

public sealed class ProcessadorDePaginacoesTests
{
    private sealed class Leitura(JsonObject? linha) : ILeituraDaPrimeiraPagina
    {
        public Task<JsonObject?> Ler(string traceId, CancellationToken cancelamento) => Task.FromResult(linha?.DeepClone().AsObject());
    }

    private static ProcessadorDePaginacoes Processador(JsonObject? primeira) =>
        new(FormatoDaRegua.Embutida(), new Leitura(primeira), new FakeTimeProvider(new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero)));

    private static MensagemDoLog Mensagem(JsonNode evento) => new("mqd.paginacao.concluida", 0, 1, Encoding.UTF8.GetBytes(evento.ToJsonString()));

    private static JsonObject ComTotalErrado()
    {
        var evento = EventosDeTeste.Paginacao();
        evento["firstFapiInteractionId"] = "11111111-1111-4111-8111-111111111111";
        evento["family"] = "Contas";
        evento["pages"]![0]!["totalRecordsDeclared"] = 61;
        return evento;
    }

    [Fact]
    public async Task Erro_entre_paginas_fica_no_trace_da_primeira_e_regrava_a_linha()
    {
        var primeira = new JsonObject { ["trace_id"] = "11111111-1111-4111-8111-111111111111", ["timestamp"] = "2026-12-02 09:00:00.000", ["resultado"] = "valid", ["erros_paginacao"] = 0 };

        var linhas = await Processador(primeira).Processar([Mensagem(ComTotalErrado())], TestContext.Current.CancellationToken);

        var erro = Assert.Single(linhas.Erros);
        Assert.Equal(("11111111-1111-4111-8111-111111111111", "business", "meta.totalRecords", "2026-12-02 09:00:00.000", "accounts"), (erro["trace_id"]!.GetValue<string>(), erro["origem_regra"]!.GetValue<string>(), erro["campo"]!.GetValue<string>(), erro["timestamp"]!.GetValue<string>(), erro["familia"]!.GetValue<string>()));
        var regravada = Assert.Single(linhas.Validacoes);
        Assert.Equal(("invalid", 1, "2026-12-02 10:00:00.000"), (regravada["resultado"]!.GetValue<string>(), regravada["erros_paginacao"]!.GetValue<int>(), regravada["validado_em"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Sem_a_primeira_pagina_os_erros_saem_com_a_hora_do_evento()
    {
        var evento = ComTotalErrado();
        evento["endpoint"] = "";
        var linhas = await Processador(null).Processar([Mensagem(evento)], TestContext.Current.CancellationToken);
        Assert.Empty(linhas.Validacoes);
        var erro = Assert.Single(linhas.Erros);
        Assert.Equal(("2026-12-02 10:00:00.000", "Contas"), (erro["timestamp"]!.GetValue<string>(), erro["familia"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Paginacao_coerente_e_malformada()
    {
        var invalida = new JsonObject { ["resultado"] = "invalid" };
        var linhas = await Processador(invalida).Processar(
            [Mensagem(EventosDeTeste.Paginacao()), new MensagemDoLog("t", 0, 2, Encoding.UTF8.GetBytes("{}")), new MensagemDoLog("t", 0, 3, Encoding.UTF8.GetBytes("x"))],
            TestContext.Current.CancellationToken);
        Assert.Empty(linhas.Erros);
        Assert.Equal(2, linhas.Malformados);

        var jaInvalida = await Processador(invalida).Processar([Mensagem(ComTotalErrado())], TestContext.Current.CancellationToken);
        Assert.Equal("invalid", Assert.Single(jaInvalida.Validacoes)["resultado"]!.GetValue<string>());
    }
}
