using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Reqnroll;

namespace Mqd.Testes.Aceitacao.Passos;

/// <summary>
/// Passos de conciliacao.feature (spec 009), pela API em memória, com o arquivo no formato provisório (research R1 da
/// spec 009) e a prévia montada de linhas de volume no recorte de RN15.
/// </summary>
[Binding]
public sealed class ConciliacaoPassos(ContextoDoCenario contexto) : IDisposable
{
    private const string Faturas = "/open-banking/credit-cards-accounts/v2/accounts/{creditCardAccountId}/bills";
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly DateTimeOffset Agora = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Outubro = new(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);

    private readonly ApiEmMemoria _api = new(Agora);
    private readonly Dictionary<string, double> _oficial = new(StringComparer.Ordinal);
    private HttpStatusCode _status;
    private JsonNode? _resposta;
    private byte[] _arquivo = [];
    private string _ticket = "";
    private JsonNode? _conciliacao;

    public void Dispose() => _api.Dispose();

    private static string Familia(string nome) => nome switch
    {
        "contas" => "accounts",
        "cartões" => "credit-cards-accounts",
        _ => throw new ArgumentException($"Família sem nome oficial no teste: {nome}", nameof(nome)),
    };

    private static double Numero(string texto) => double.Parse(texto, Pt);

    private static byte[] Iqd(Dictionary<string, double> familias)
    {
        var texto = new StringBuilder("mes,family,ic,ir,fc,iqf,ia,iqd\n");
        foreach (var (familia, ic) in familias)
        {
            texto.Append(CultureInfo.InvariantCulture, $"2026-10,{familia},{ic},1,1,{(0.25 + (ic * 0.75)):0.####},{1.0 / familias.Count:0.####},0.97\n");
        }

        return Encoding.UTF8.GetBytes(texto.ToString());
    }

    private static byte[] Tickets(string codigo, string familia, string endpoint, string campo, string tipo) =>
        Encoding.UTF8.GetBytes($"codigo,family,endpoint,campo,tipoOficial,emitidoEm,prazo,resolvidoEm\n{codigo},{familia},{endpoint},{campo},{tipo},2026-10-10,2026-10-24,\n");

    /// <summary>A prévia de outubro com o IC pedido: 1000 respostas validadas, as inválidas por schema no que falta.</summary>
    private void Previa(string familia, double ic) =>
        _api.Avaliacao.Volume("SERVER", EventosDeTeste.Receptora, familia, familia == "accounts" ? EventosDeTeste.Transacoes : Faturas, 1000, (int)Math.Round((1 - ic) * 1000), Outubro);

    [When("Sílvia registra o arquivo do IQD de outubro")]
    public async Task QuandoRegistraOIqd()
    {
        _arquivo = Iqd(new Dictionary<string, double> { ["accounts"] = 0.962 });
        (_status, _resposta, _) = await _api.EnviarArquivo("iqd", _arquivo, "iqd-2026-10.csv");
        Assert.Equal(HttpStatusCode.Created, _status);
    }

    [Then("o arquivo deve ser guardado sem alteração")]
    public async Task EntaoGuardadoSemAlteracao()
    {
        var id = _resposta!["id"]!.GetValue<string>();
        var (status, _, resposta) = await _api.Pedir(HttpMethod.Get, $"/api/v1/retornos-oficiais/{id}/arquivo");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(_arquivo, await resposta.Content.ReadAsByteArrayAsync(CancellationToken.None));
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(_arquivo)), _resposta["sha256"]!.GetValue<string>());
        Assert.Equal(("iqd", "2026-10"), (_resposta["tipo"]!.GetValue<string>(), _resposta["periodo"]!.GetValue<string>()));
    }

    [Then("não deve ser possível editá-lo")]
    public async Task EntaoNaoEditavel()
    {
        var id = _resposta!["id"]!.GetValue<string>();
        foreach (var metodo in new[] { HttpMethod.Put, HttpMethod.Patch, HttpMethod.Delete })
        {
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await _api.Pedir(metodo, $"/api/v1/retornos-oficiais/{id}", new JsonObject())).Status);
        }

        Assert.Equal(HttpStatusCode.Conflict, (await _api.EnviarArquivo("iqd", _arquivo)).Status);
        Assert.Single(await _api.Retorno.Retornos(10, 0, CancellationToken.None));
    }

    [Given("um ticket de {string} em {string} de contas")]
    public void DadoUmTicket(string tipo, string campo)
    {
        _ticket = "TK-1";
        _arquivo = Tickets(_ticket, "accounts", EventosDeTeste.Transacoes, campo, tipo);
    }

    [Given("um erro interno com o mesmo endpoint, campo e tipo")]
    public async Task DadoUmErroInterno()
    {
        await _api.Gravar(Outubro, EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido(), role: "SERVER"));
        Assert.Contains(_api.Gravador.Linhas("erros_validacao"), e => e["campo"]!.GetValue<string>() == "data.transactionAmount.amount" && e["tipo_oficial"]!.GetValue<string>() == "pattern");
    }

    [When("o ticket é registrado")]
    public async Task QuandoOTicketERegistrado()
    {
        (_status, _resposta, _) = await _api.EnviarArquivo("tickets", _arquivo);
        Assert.Equal(HttpStatusCode.Created, _status);
    }

    [Then("ele deve ficar ligado ao erro interno")]
    public async Task EntaoLigado()
    {
        Assert.Equal((1, 0), (_resposta!["resumo"]!["ligados"]!.GetValue<int>(), _resposta["resumo"]!["semErroInterno"]!.GetValue<int>()));
        var ticket = Assert.Single(await _api.Retorno.Tickets(CancellationToken.None));
        Assert.Equal(_ticket, ticket.Ticket.Codigo);
        Assert.Single(ticket.ErrosLigados);
    }

    [Given("o IC oficial de {word} em outubro igual a {word}")]
    public void DadoOIcOficial(string familia, string ic) => _oficial[Familia(familia)] = Numero(ic);

    [Given("o IC da prévia igual a {word}")]
    public void DadoOIcDaPrevia(string ic) => Previa(_oficial.Keys.Single(), Numero(ic));

    [Given("o IC oficial de {word} igual a {word} e o da prévia igual a {word}")]
    public void DadoOficialEPrevia(string familia, string oficial, string previa)
    {
        _oficial[Familia(familia)] = Numero(oficial);
        Previa(Familia(familia), Numero(previa));
    }

    [Given("um ticket sem erro interno equivalente")]
    public async Task DadoTicketSemErro()
    {
        _ticket = "TK-9";
        Assert.Equal(HttpStatusCode.Created, (await _api.EnviarArquivo("tickets", Tickets(_ticket, "accounts", EventosDeTeste.Transacoes, "data.creditDebitType", "enum"))).Status);
    }

    [When("a conciliação roda")]
    public async Task QuandoAConciliacaoRoda()
    {
        if (_oficial.Count == 0)
        {
            _oficial["accounts"] = 0.97;
        }

        (_status, _conciliacao, _) = await _api.EnviarArquivo("iqd", Iqd(_oficial));
        Assert.Equal(HttpStatusCode.Created, _status);
        var (status, relida, _) = await _api.Pedir(HttpMethod.Post, "/api/v1/conciliacoes/2026-10", null, new Dictionary<string, string> { ["X-Motivo"] = "conferir" });
        Assert.Equal(HttpStatusCode.OK, status);
        (_, _conciliacao, _) = await _api.Pedir(HttpMethod.Get, "/api/v1/conciliacoes/2026-10");
        Assert.Equal(relida!["familias"]!.ToJsonString(), _conciliacao!["familias"]!.ToJsonString());
    }

    [Then("a diferença deve ser {word} ponto")]
    public void EntaoADiferenca(string diferenca)
    {
        var familia = _conciliacao!["familias"]!.AsArray().Single()!;
        Assert.Equal(Numero(diferenca), familia["diferencaDeIcEmPontos"]!.GetValue<double>(), 3);
    }

    [Then("nenhum item de calibragem deve abrir")]
    public void EntaoNenhumItemDeCalibragem() =>
        Assert.DoesNotContain(_conciliacao!["itens"]!.AsArray(), i => i!["tipo"]!.GetValue<string>() == "calibragem");

    [Then("deve abrir um item de calibragem da régua para cartões")]
    public void EntaoItemDeCalibragem()
    {
        var item = Assert.Single(_conciliacao!["itens"]!.AsArray(), i => i!["tipo"]!.GetValue<string>() == "calibragem")!;
        Assert.Equal("credit-cards-accounts", item["family"]!.GetValue<string>());
        Assert.Equal(2.5, _conciliacao["familias"]![0]!["diferencaDeIcEmPontos"]!.GetValue<double>(), 3);
    }

    [Then("deve abrir um item de investigação")]
    public void EntaoItemDeInvestigacao()
    {
        var item = Assert.Single(_conciliacao!["itens"]!.AsArray(), i => i!["tipo"]!.GetValue<string>() == "investigacao")!;
        Assert.Equal(_ticket, item["ticket"]!.GetValue<string>());
    }

    [When("Sílvia envia um arquivo fora do formato esperado")]
    public async Task QuandoEnviaForaDoFormato()
    {
        (_status, _resposta, _) = await _api.EnviarArquivo("tickets", Encoding.UTF8.GetBytes("isto,nao,e,o,formato\n1,2,3,4,5\n"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, _status);
        Assert.Equal("cabecalho", _resposta!["errors"]![0]!["campo"]!.GetValue<string>());
        contexto.ConferirNadaGravado = EntaoNadaGravado;
    }

    private async Task EntaoNadaGravado()
    {
        Assert.Empty(await _api.Retorno.Retornos(10, 0, CancellationToken.None));
        Assert.Empty(await _api.Retorno.Tickets(CancellationToken.None));
        Assert.Empty((await _api.Pedir(HttpMethod.Get, "/api/v1/configuracao/historico")).Corpo!["itens"]!.AsArray());
    }
}
