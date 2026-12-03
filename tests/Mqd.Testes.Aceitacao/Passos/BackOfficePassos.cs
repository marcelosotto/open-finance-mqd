using System.Net;
using System.Text.Json.Nodes;
using Reqnroll;

namespace Mqd.Testes.Aceitacao.Passos;

/// <summary>
/// Passos de api-do-back-office.feature (spec 010), pela API do MQD em memória: quem pede, concorrência, busca por
/// pseudônimo sem o hash no log, corpo mascarado e corpo bruto. O cenário de RN11 fica nos passos da ingestão.
/// </summary>
[Binding]
public sealed class BackOfficePassos(ContextoDoCenario contexto) : IDisposable
{
    private const string Identificacoes = "/open-banking/customers/v2/personal/identifications";
    private const string Faturas = "/open-banking/credit-cards-accounts/v2/accounts/{creditCardAccountId}/bills";
    private static readonly DateTimeOffset Agora = new(2026, 12, 10, 14, 5, 0, TimeSpan.Zero);

    private readonly ApiEmMemoria _api = new(Agora);
    private readonly Dictionary<string, string> _cabecalhos = new(StringComparer.Ordinal);
    private readonly List<(HttpStatusCode Status, JsonNode? Corpo)> _respostas = [];
    private HttpResponseMessage? _resposta;
    private JsonNode? _corpo;
    private JsonObject? _evento;
    private string _hash = "";
    private string _etagAntigo = "";
    private JsonNode? _secaoDepoisDaMudanca;
    private bool _registradoAntesDaLeitura;

    public void Dispose() => _api.Dispose();

    private async Task Pedir(HttpMethod metodo, string caminho, JsonNode? corpo = null, IReadOnlyDictionary<string, string>? cabecalhos = null, bool comToken = true)
    {
        var (status, resposta, mensagem) = await _api.Enviar(metodo, caminho, corpo is null ? null : new StringContent(corpo.ToJsonString(), System.Text.Encoding.UTF8, "application/json"), cabecalhos, comToken);
        (_corpo, _resposta) = (resposta, mensagem);
        _respostas.Add((status, resposta));
        contexto.Status = (int)status;
    }

    private async Task<string> Etag(string secao) => (await _api.Pedir(HttpMethod.Get, $"/api/v1/configuracao/{secao}")).Resposta.Headers.ETag!.Tag;

    private async Task Trocar(string secao, Action<JsonObject> mudar, string? ifMatch, Dictionary<string, string>? cabecalhos = null)
    {
        var (_, atual, _) = await _api.Pedir(HttpMethod.Get, $"/api/v1/configuracao/{secao}");
        var nova = atual!.AsObject();
        mudar(nova);
        var todos = new Dictionary<string, string>(cabecalhos ?? new Dictionary<string, string> { ["X-Motivo"] = "ajuste" }, StringComparer.Ordinal);
        if (ifMatch is not null)
        {
            todos["If-Match"] = ifMatch;
        }

        await Pedir(HttpMethod.Put, $"/api/v1/configuracao/{secao}", nova, todos);
    }

    private static JsonObject Consulta(string criterio, string hash) => new()
    {
        [criterio] = new JsonArray(new JsonObject { ["hash"] = hash, ["hmacKeyVersion"] = "local-1" }),
        ["de"] = "2026-11-01T00:00:00Z",
        ["ate"] = "2026-12-11T00:00:00Z",
    };

    private static JsonObject PedidoDoCorpoBruto() => new() { ["acessoId"] = Guid.NewGuid().ToString(), ["justificativa"] = "investigar o defeito do chamado", ["chamado"] = "INC-1" };

    [Given("um pedido sem token de serviço")]
    public static void DadoSemToken()
    {
    }

    [When("ele chega em {string}")]
    public Task QuandoChegaEm(string rota)
    {
        var partes = rota.Split(' ');
        return Pedir(new HttpMethod(partes[0]), partes[1], comToken: false);
    }

    [Then("a resposta deve ser {int} em {string}")]
    public void EntaoARespostaEm(int status, string tipo)
    {
        Assert.Equal(status, contexto.Status);
        Assert.Equal(tipo, _resposta!.Content.Headers.ContentType!.MediaType);
    }

    [Given("o BFF com {string} igual a {string}, {string} igual a {string} e {string} igual a {string}")]
    public void DadoOBffCom(string c1, string v1, string c2, string v2, string c3, string v3)
    {
        _cabecalhos[c1] = v1;
        _cabecalhos[c2] = v2;
        _cabecalhos[c3] = v3;
    }

    [When("ele troca a seção {string} com o {string} atual")]
    public async Task QuandoTrocaComOAtual(string secao, string cabecalho)
    {
        Assert.Equal("If-Match", cabecalho);
        await Trocar(secao, s => s["verde"] = 0.98, await Etag(secao), _cabecalhos);
        Assert.Equal(200, contexto.Status);
    }

    [Then("o histórico deve ter {string}, {string}, {string}, o antes e o depois")]
    public async Task EntaoOHistoricoTem(string usuario, string aprovador, string motivo)
    {
        var (_, historico, _) = await _api.Pedir(HttpMethod.Get, "/api/v1/configuracao/historico");
        var item = Assert.Single(historico!["itens"]!.AsArray())!;
        Assert.Equal((usuario, aprovador, motivo), (item["usuario"]!.GetValue<string>(), item["aprovador"]!.GetValue<string>(), item["motivo"]!.GetValue<string>()));
        Assert.Equal((0.99, 0.98), (item["antes"]!["verde"]!.GetValue<double>(), item["depois"]!["verde"]!.GetValue<double>()));
    }

    [When("o BFF troca a seção {string} sem {string}")]
    public Task QuandoTrocaSem(string secao, string cabecalho)
    {
        Assert.Equal("If-Match", cabecalho);
        return Trocar(secao, _ => { }, null);
    }

    [Given("que a seção {string} mudou depois que o BFF a leu")]
    public async Task DadoQueASecaoMudou(string secao)
    {
        _etagAntigo = await Etag(secao);
        await Trocar(secao, s => s["validadasParaResolver"] = 40, _etagAntigo);
        Assert.Equal(200, contexto.Status);
        _secaoDepoisDaMudanca = (await _api.Pedir(HttpMethod.Get, $"/api/v1/configuracao/{secao}")).Corpo;
    }

    [When("o BFF troca a seção com o {string} antigo")]
    public Task QuandoTrocaComOAntigo(string cabecalho)
    {
        Assert.Equal("If-Match", cabecalho);
        return Trocar("gatilhos", s => s["validadasParaResolver"] = 50, _etagAntigo);
    }

    [Then("a seção não deve mudar")]
    public async Task EntaoASecaoNaoMuda() =>
        Assert.Equal(_secaoDepoisDaMudanca!.ToJsonString(), (await _api.Pedir(HttpMethod.Get, "/api/v1/configuracao/gatilhos")).Corpo!.ToJsonString());

    [When(@"^o BFF troca a seção ""(.*)"" com o amarelo em (\d+)%$")]
    public async Task QuandoTrocaOAmarelo(string secao, int percentual) =>
        await Trocar(secao, s => s["amarelo"] = percentual / 100.0, await Etag(secao));

    [Then("a resposta deve ser {int} com o erro no campo do amarelo")]
    public void EntaoErroNoAmarelo(int status)
    {
        Assert.Equal(status, contexto.Status);
        Assert.Equal("amarelo", Assert.Single(_corpo!["errors"]!.AsArray())!["campo"]!.GetValue<string>());
    }

    [When("o BFF troca a seção {string}")]
    public async Task QuandoTrocaASecao(string secao) => await Trocar(secao, s => s["corpoNoLogDias"] = 30, await Etag(secao));

    [Given("uma validação com {string} conhecido, gravada há {int} dias")]
    public async Task DadoUmaValidacaoComHash(string campo, int dias)
    {
        _api.Avaliacao.Opcoes.GravarPseudonimos = true;
        _hash = Convert.ToHexStringLower(Guid.NewGuid().ToByteArray()) + Convert.ToHexStringLower(Guid.NewGuid().ToByteArray());
        _evento = EventosDeTeste.Resposta();
        _evento[campo] = _hash;
        await _api.Gravar(Agora.AddDays(-dias), _evento);
    }

    [When("o BFF busca por esse {string} no corpo de {string}")]
    public Task QuandoBuscaPorEsse(string campo, string rota)
    {
        Assert.Equal(("documentHash", "POST /api/v1/validacoes/consultas"), (campo, rota));
        return Pedir(HttpMethod.Post, "/api/v1/validacoes/consultas", Consulta("documentHashes", _hash));
    }

    [Then("a validação deve voltar")]
    public void EntaoAValidacaoVolta()
    {
        Assert.Equal(200, contexto.Status);
        Assert.Equal(_evento!["fapiInteractionId"]!.GetValue<string>(), Assert.Single(_corpo!["itens"]!.AsArray())!["fapiInteractionId"]!.GetValue<string>());
    }

    [Then("o log da aplicação não deve conter o hash")]
    public void EntaoOLogNaoTemOHash()
    {
        Assert.NotEmpty(_api.Logs);
        Assert.DoesNotContain(_api.Logs, l => l.Contains(_hash, StringComparison.OrdinalIgnoreCase));
    }

    [Then("o histórico deve registrar a busca com o tipo de critério, sem o hash")]
    public async Task EntaoOHistoricoRegistraABusca()
    {
        var (_, historico, _) = await _api.Pedir(HttpMethod.Get, "/api/v1/configuracao/historico");
        var item = Assert.Single(historico!["itens"]!.AsArray())!;
        Assert.Equal(("consulta-por-pseudonimo", "documentHashes", 1), (item["tipo"]!.GetValue<string>(), item["depois"]!["criterio"]!.GetValue<string>(), item["depois"]!["linhas"]!.GetValue<int>()));
        Assert.DoesNotContain(_hash, historico.ToJsonString(), StringComparison.OrdinalIgnoreCase);
    }

    [Given("a gravação de pseudônimos desligada na implantação")]
    public void DadoPseudonimosDesligados() => Assert.False(_api.Avaliacao.Opcoes.GravarPseudonimos);

    [When("o BFF busca por {string} ou por {string}")]
    public async Task QuandoBuscaPorUmOuOutro(string documento, string conta)
    {
        await Pedir(HttpMethod.Post, "/api/v1/validacoes/consultas", Consulta($"{documento}es", new string('a', 64)));
        await Pedir(HttpMethod.Post, "/api/v1/validacoes/consultas", Consulta($"{conta}es", new string('b', 64)));
    }

    [Then("a resposta deve ser {int} com o tipo {string}")]
    public void EntaoARespostaComOTipo(int status, string tipo) =>
        Assert.All(_respostas, r => Assert.Equal(((HttpStatusCode)status, $"urn:mqd:{tipo}"), (r.Status, r.Corpo!["type"]!.GetValue<string>())));

    [Given("validações de {string} e de {string} do mesmo cliente")]
    public async Task DadoValidacoesDoMesmoCliente(string contas, string cartoes)
    {
        Assert.Equal(("accounts", "credit-cards-accounts"), (contas, cartoes));
        _api.Avaliacao.Opcoes.GravarPseudonimos = true;
        _hash = new string('c', 64);
        _evento = EventosDeTeste.Resposta();
        _evento["accountHash"] = _hash;
        var fatura = EventosDeTeste.Resposta(endpoint: Faturas);
        fatura["family"] = "credit-cards-accounts";
        await _api.Gravar(Agora.AddDays(-1), _evento, fatura);
    }

    [When("o BFF busca pelo {string} da conta")]
    public Task QuandoBuscaPelaConta(string campo) => Pedir(HttpMethod.Post, "/api/v1/validacoes/consultas", Consulta($"{campo}es", _hash));

    [Then("devem voltar só as validações de {string}")]
    public void EntaoVoltamSoAs(string familia) =>
        Assert.Equal([familia], _corpo!["itens"]!.AsArray().Select(i => i!["family"]!.GetValue<string>()));

    [Given("uma resposta válida de {int} dias atrás, sem amostra gravada")]
    public async Task DadoUmaRespostaValida(int dias)
    {
        _evento = EventosDeTeste.Resposta(ExemplosDaRegua.De(Identificacoes), role: "SERVER", endpoint: Identificacoes);
        await _api.Gravar(Agora.AddDays(-dias), _evento);
        Assert.Empty(_api.Gravador.Linhas("amostras"));
        var linhas = _api.Gravador.Tabelas.Sum(t => t.Value.Count);
        contexto.ConferirNadaGravado = () =>
        {
            Assert.Equal(linhas, _api.Gravador.Tabelas.Sum(t => t.Value.Count));
            return Task.CompletedTask;
        };
    }

    [When("o BFF pede {string}")]
    public Task QuandoPede(string rota) =>
        Pedir(HttpMethod.Get, rota.Split(' ')[1].Replace("{fapiInteractionId}", _evento!["fapiInteractionId"]!.GetValue<string>(), StringComparison.Ordinal));

    [Then("o corpo deve voltar com {string} mascarado")]
    public void EntaoOCorpoMascarado(string atributo)
    {
        var original = Valor(_evento!["body"]!, atributo);
        var mascarado = Valor(_corpo!["corpo"]!, atributo);
        Assert.Equal(("log", true), (_corpo["origem"]!.GetValue<string>(), _corpo["mascarado"]!.GetValue<bool>()));
        Assert.NotEqual(original, mascarado);
        Assert.Contains("*", mascarado, StringComparison.Ordinal);
    }

    [Then("a resposta deve ter {string}")]
    public void EntaoARespostaTem(string cabecalho)
    {
        var partes = cabecalho.Split(": ");
        Assert.Equal(partes[1], string.Join(",", _resposta!.Headers.GetValues(partes[0])));
    }

    [Given("uma resposta de {int} dias atrás")]
    public async Task DadoUmaRespostaAntiga(int dias)
    {
        _evento = EventosDeTeste.Resposta();
        await _api.Gravar(Agora.AddDays(-dias), _evento);
    }

    [When("o BFF pede o corpo mascarado")]
    public Task QuandoPedeOCorpoMascarado() => Pedir(HttpMethod.Get, $"/api/v1/respostas/{_evento!["fapiInteractionId"]}/corpo");

    [Given("o acesso ao corpo bruto desligado na implantação")]
    public void DadoCorpoBrutoDesligado() => Assert.False(_api.Avaliacao.Opcoes.AcessoAoCorpoBruto);

    [When("o BFF pede o corpo bruto com justificativa")]
    public Task QuandoPedeOCorpoBruto() =>
        Pedir(HttpMethod.Post, $"/api/v1/respostas/{Guid.NewGuid()}/corpo-bruto", PedidoDoCorpoBruto(), new Dictionary<string, string> { ["X-Motivo"] = "chamado", ["X-Perfil"] = "engenharia" });

    [Given("o acesso ao corpo bruto ligado")]
    public async Task DadoCorpoBrutoLigado()
    {
        _api.Avaliacao.Opcoes.AcessoAoCorpoBruto = true;
        _evento = EventosDeTeste.Resposta(ExemplosDaRegua.De(Identificacoes), role: "SERVER", endpoint: Identificacoes);
        await _api.Gravar(Agora.AddDays(-1), _evento);
    }

    [When("o BFF pede o corpo bruto com {string} igual a {string}")]
    public Task QuandoPedeComOPerfil(string cabecalho, string perfil) =>
        Pedir(HttpMethod.Post, $"/api/v1/respostas/{_evento!["fapiInteractionId"]}/corpo-bruto", PedidoDoCorpoBruto(), new Dictionary<string, string> { ["X-Motivo"] = "chamado", [cabecalho] = perfil });

    [When("o BFF pede o corpo bruto com {string} igual a {string} e uma justificativa")]
    public Task QuandoPedeComJustificativa(string cabecalho, string perfil)
    {
        _api.Log.AoLer = () => _registradoAntesDaLeitura = _api.Estado.Historico(["corpo-bruto"], null, 10, 0, CancellationToken.None).Result.Count == 1;
        return QuandoPedeComOPerfil(cabecalho, perfil);
    }

    [Then("o histórico deve ter o acesso, com o {string} e a justificativa, antes da leitura do log")]
    public async Task EntaoOHistoricoTemOAcesso(string campo)
    {
        Assert.True(_registradoAntesDaLeitura);
        var (_, historico, _) = await _api.Pedir(HttpMethod.Get, "/api/v1/configuracao/historico");
        var item = Assert.Single(historico!["itens"]!.AsArray())!;
        Assert.Equal(("corpo-bruto", "engenharia"), (item["tipo"]!.GetValue<string>(), item["perfil"]!.GetValue<string>()));
        Assert.NotNull(item["depois"]![campo]);
        Assert.Equal("investigar o defeito do chamado", item["depois"]!["justificativa"]!.GetValue<string>());
    }

    [Then("o corpo deve voltar sem máscara")]
    public void EntaoOCorpoSemMascara()
    {
        Assert.Equal((200, false), (contexto.Status, _corpo!["mascarado"]!.GetValue<bool>()));
        Assert.Equal(Valor(_evento!["body"]!, "cpfNumber"), Valor(_corpo["corpo"]!, "cpfNumber"));
        Assert.Equal("no-store", _resposta!.Headers.CacheControl!.ToString());
    }

    /// <summary>O primeiro valor do atributo em qualquer nível do corpo.</summary>
    private static string Valor(JsonNode no, string atributo) => no switch
    {
        JsonObject objeto when objeto[atributo] is JsonValue v => v.ToString(),
        JsonObject objeto => objeto.Select(p => p.Value is null ? "" : Valor(p.Value, atributo)).FirstOrDefault(v => v.Length > 0) ?? "",
        JsonArray lista => lista.OfType<JsonNode>().Select(i => Valor(i, atributo)).FirstOrDefault(v => v.Length > 0) ?? "",
        _ => "",
    };
}
