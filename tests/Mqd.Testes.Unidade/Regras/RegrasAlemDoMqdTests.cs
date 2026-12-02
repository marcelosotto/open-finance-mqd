using System.Text.Json;
using Mqd.Dominio.Regras;
using Mqd.Dominio.Regua;
using Mqd.Dominio.Validacao;

namespace Mqd.Testes.Unidade.Regras;

public sealed class RegraInteractionIdTests
{
    private static readonly JsonElement Vazio = JsonDocument.Parse("{}").RootElement;

    private static RespostaCapturada Resposta(Role role, string enviado, string recebido) => new()
    {
        Role = role,
        Endpoint = new EndpointTemplate("/open-banking/accounts/v2/accounts"),
        ApiVersion = "v2",
        FapiInteractionId = enviado,
        ReceivedFapiInteractionId = recebido,
    };

    [Fact]
    public void Divergente_ou_ausente_no_cliente_e_erro_de_cabecalho()
    {
        var regra = new RegraInteractionId();
        var divergente = Assert.Single(regra.Avaliar(Resposta(Role.Client, "abc", "xyz"), Vazio));
        Assert.Equal((OrigemDaRegra.Header, RegraInteractionId.Divergente, "xyz", "abc"), (divergente.Origem, divergente.TipoOficial, divergente.ValorMascarado, divergente.Esperado));
        Assert.Equal(RegraInteractionId.Ausente, Assert.Single(regra.Avaliar(Resposta(Role.Client, "abc", ""), Vazio)).TipoOficial);
        Assert.Empty(regra.Avaliar(Resposta(Role.Client, "ABC", "abc"), Vazio));
        Assert.Equal(OrigemDaRegra.Header, regra.Origem);
    }

    [Fact]
    public void No_servidor_o_recebido_vazio_nao_e_erro()
    {
        var regra = new RegraInteractionId();
        Assert.Empty(regra.Avaliar(Resposta(Role.Server, "gerado", ""), Vazio));
        Assert.Single(regra.Avaliar(Resposta(Role.Server, "abc", "xyz"), Vazio));
    }
}

public sealed class RegraJanelaDeDatasTests
{
    private static RespostaCapturada Resposta(string query) => new()
    {
        Role = Role.Client,
        Endpoint = new EndpointTemplate("/open-banking/accounts/v2/accounts/{accountId}/transactions"),
        ApiVersion = "v2",
        FapiInteractionId = "x",
        Query = query,
    };

    private static JsonElement Corpo(params string[] registros) => JsonDocument.Parse($"{{\"data\":[{string.Join(',', registros)}]}}").RootElement;

    [Fact]
    public void Registro_fora_da_janela_vira_erro_de_negocio_agrupado()
    {
        var erros = new RegraJanelaDeDatas().Avaliar(
            Resposta("?fromBookingDate=2026-11-01&toBookingDate=2026-11-10&page=1"),
            Corpo("""{"transactionDateTime":"2026-11-05T10:00:00.000Z"}""", """{"transactionDateTime":"2026-11-12T15:00:00.000Z"}""", """{"transactionDateTime":"2026-10-31T12:00:00.000Z"}""")).ToList();

        var erro = Assert.Single(erros);
        Assert.Equal((OrigemDaRegra.Business, "data.transactionDateTime", RegraJanelaDeDatas.Tipo, 2, "/data/1/transactionDateTime"), (erro.Origem, erro.Campo, erro.TipoOficial, erro.Ocorrencias, erro.CaminhoDeExemplo));
        Assert.Equal("de 2026-11-01 a 2026-11-10", erro.Esperado);
        Assert.Equal("2026-11-12T15:00:00.000Z", erro.ValorMascarado);
    }

    [Fact]
    public void Data_e_comparada_no_dia_de_Brasilia()
    {
        var regra = new RegraJanelaDeDatas();
        Assert.Empty(regra.Avaliar(Resposta("toBookingDate=2026-11-10"), Corpo("""{"transactionDateTime":"2026-11-11T02:30:00.000Z"}""")));
        Assert.Single(regra.Avaliar(Resposta("toBookingDate=2026-11-10"), Corpo("""{"transactionDateTime":"2026-11-11T03:30:00.000Z"}""")));
        Assert.Equal(new DateOnly(2026, 11, 10), RegraJanelaDeDatas.DiaEmBrasilia("2026-11-10"));
        Assert.Null(RegraJanelaDeDatas.DiaEmBrasilia("ontem à noite"));
    }

    [Fact]
    public void Outros_pares_e_casos_sem_janela()
    {
        var regra = new RegraJanelaDeDatas();
        Assert.Single(regra.Avaliar(Resposta("fromDueDate=2026-11-01&toDueDate=2026-11-30"), Corpo("""{"dueDate":"2026-12-05"}""")));
        Assert.Single(regra.Avaliar(Resposta("fromTransactionDate=2026-11-01"), Corpo("""{"transactionDate":"2026-10-05"}""")));
        Assert.Empty(regra.Avaliar(Resposta("fromTransactionDate=2026-11-01"), Corpo("""{"transactionDate":"2026-11-05"}""")));
        Assert.Empty(regra.Avaliar(Resposta("page=1"), Corpo("""{"transactionDateTime":"2020-01-01T00:00:00.000Z"}""")));
        Assert.Empty(regra.Avaliar(Resposta("fromBookingDate=data-ruim"), Corpo("""{"transactionDateTime":"2020-01-01T00:00:00.000Z"}""")));
        Assert.Empty(regra.Avaliar(Resposta("fromBookingDate=2026-11-01&flag"), Corpo("1", """{"outro":"2020-01-01"}""", """{"transactionDateTime":1}""", """{"transactionDateTime":"x"}""")));
        Assert.Empty(regra.Avaliar(Resposta("fromBookingDate=2026-11-01"), JsonDocument.Parse("""{"data":{}}""").RootElement));
        Assert.Empty(regra.Avaliar(Resposta("fromBookingDate=2026-11-01"), JsonDocument.Parse("[]").RootElement));
        Assert.Empty(regra.Avaliar(Resposta("fromBookingDate=2026-11-01"), JsonDocument.Parse("{}").RootElement));
        Assert.Equal(OrigemDaRegra.Business, regra.Origem);
    }
}

public sealed class RegrasEntrePaginasTests
{
    private static PaginacaoConcluida Paginacao(params PaginaResumida[] paginas) =>
        new("c-1", "banco", "/open-banking/accounts/v2/accounts/{accountId}/transactions", "v2", "accounts", "p1", paginas);

    private static PaginaResumida Pagina(int numero, int registros, int? total, params string[] ids) => new(numero, $"p{numero}", registros, total, 3, ids);

    [Fact]
    public void Total_declarado_diferente_do_entregue()
    {
        var erro = Assert.Single(RegrasEntrePaginas.Avaliar(Paginacao(Pagina(1, 25, 61), Pagina(2, 25, 61), Pagina(3, 10, 61))));
        Assert.Equal((OrigemDaRegra.Business, "meta.totalRecords", RegrasEntrePaginas.TotalDivergente, "61", "60"), (erro.Origem, erro.Campo, erro.TipoOficial, erro.ValorMascarado, erro.Esperado));
    }

    [Fact]
    public void Id_repetido_conta_uma_ocorrencia_por_pagina_a_mais()
    {
        var erro = Assert.Single(RegrasEntrePaginas.Avaliar(Paginacao(Pagina(1, 2, null, "T1", "T2"), Pagina(2, 2, null, "T1", "T3"), Pagina(3, 1, null, "T1"))));
        Assert.Equal(("data.transactionId", RegrasEntrePaginas.IdRepetido, 2, "T1", "page:1,2,3"), (erro.Campo, erro.TipoOficial, erro.Ocorrencias, erro.ValorMascarado, erro.CaminhoDeExemplo));
    }

    [Fact]
    public void Paginas_coerentes_nao_geram_erro()
    {
        Assert.Empty(RegrasEntrePaginas.Avaliar(Paginacao(Pagina(1, 2, 3, "T1", "T2"), Pagina(2, 1, 3, "T3"))));
        Assert.Empty(RegrasEntrePaginas.Avaliar(Paginacao(Pagina(1, 2, null, "T1", "T1"))));
    }
}
