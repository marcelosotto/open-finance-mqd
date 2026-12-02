using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mqd.Dominio.Regua;
using Mqd.Dominio.Validacao;
using Mqd.Regua.Geracao;
using Mqd.Validacao;
using Reqnroll;
using ReguaDoDominio = Mqd.Dominio.Regua.Regua;

namespace Mqd.Testes.Aceitacao.Passos;

/// <summary>
/// Passos de validacao-de-schema.feature e da parte de resultado de regua.feature (spec 002). Os schemas
/// que a régua fixada não tem são montados no passo (research R6 da spec 002).
/// </summary>
[Binding]
public sealed class ValidacaoPassos
{
    private const string Sintetico = "/open-banking/sintetico/v1/itens";
    private static readonly ReguaDoDominio Embutida = FormatoDaRegua.Embutida();

    private IReguaAtiva _regua = Embutida;
    private ConfiguracaoDaValidacao _configuracao = ConfiguracaoDaValidacao.Padrao;
    private string _endpoint = "";
    private string _versao = "v2";
    private string _fapiInteractionId = "0b0a9c1e-1111-4111-8111-000000000001";
    private Role _role = Role.Server;
    private JsonNode? _corpo;
    private byte[]? _bytes;
    private long? _tamanho;
    private ResultadoDaValidacao? _resultado;
    private readonly List<bool> _decisoes = [];
    private readonly EndpointsNaoSuportados _naoSuportados = new();

    private JsonObject Registro => _corpo!["data"]![0]!.AsObject();

    [Given("uma resposta válida de {string} do {string}")]
    public void DadoUmaRespostaValidaDoBanco(string endpoint, string banco)
    {
        Assert.NotEmpty(banco);
        DadoUmaRespostaValida(endpoint);
    }

    [Given("uma resposta válida de {string}")]
    public void DadoUmaRespostaValida(string endpoint)
    {
        _endpoint = endpoint;
        _versao = endpoint.Split('/')[3];
        _corpo = ExemplosDaRegua.De(endpoint, _versao);
    }

    [When("o campo {string} é removido")]
    public void QuandoOCampoERemovido(string campo) => Registro.Remove(campo);

    [When("{string} vira {string}")]
    public void QuandoViraTexto(string caminho, string valor) => Trocar(caminho, valor);

    [When("{string} vira o número {int}")]
    public void QuandoViraNumero(string campo, int valor) => Achar(_corpo!, campo)![campo] = valor;

    [When("{string} perde os milissegundos")]
    public void QuandoPerdeOsMilissegundos(string campo) => Registro[campo] = "2026-01-01T10:00:00Z";

    [When("um campo {string} entra onde a spec proíbe")]
    public void QuandoUmCampoExtraEntra(string campo)
    {
        // A spec de contas não fecha o registro: o passo fecha numa cópia do schema (research R6).
        var original = Embutida.Buscar(new EndpointTemplate(_endpoint), _versao)!;
        var schema = JsonNode.Parse(original.Schema.GetRawText())!;
        schema["$defs"]!["AccountTransactionsData"]!["additionalProperties"] = false;
        _regua = ReguaCom(original with { Schema = Elemento(schema) });
        Registro[campo] = 1;
    }

    [When("{int} transações têm {string} igual a {string}")]
    public void QuandoTransacoesTemOValor(int quantidade, string caminho, string valor)
    {
        var modelo = Registro.DeepClone();
        var lista = new JsonArray();
        for (var i = 0; i < quantidade; i++)
        {
            lista.Add(modelo.DeepClone());
        }

        _corpo!["data"] = lista;
        foreach (var registro in lista)
        {
            Trocar(caminho, valor, registro!.AsObject());
        }
    }

    [When("a resposta viola só o ramo {string} de um {string}")]
    public void QuandoViolaSoOThen(string ramo, string condicional)
    {
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject { ["tipo"] = new JsonObject { ["type"] = "string" } },
            [condicional] = new JsonObject { ["properties"] = new JsonObject { ["tipo"] = new JsonObject { ["const"] = "A" } } },
            [ramo] = new JsonObject { ["required"] = new JsonArray("detalhe") },
        };
        UsarSintetico(schema, new JsonObject { ["tipo"] = "A" });
    }

    [When("a resposta erra num item de lista fora de {string}")]
    public void QuandoErraForaDeData(string data)
    {
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                [data] = new JsonObject { ["type"] = "object" },
                ["links"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } },
            },
        };
        UsarSintetico(schema, new JsonObject { [data] = new JsonObject(), ["links"] = new JsonArray("a", 2) });
    }

    [When("o corpo não é JSON")]
    public void QuandoOCorpoNaoEJson() => _bytes = Encoding.UTF8.GetBytes("<html>erro</html>");

    [When("o endpoint não tem schema na régua")]
    public void QuandoOEndpointNaoTemSchema() => _versao = "v9";

    [When("o corpo tem {int} MB e o limite é {int} MB")]
    public void QuandoOCorpoEGrande(int corpo, int limite)
    {
        _tamanho = corpo * 1024L * 1024L;
        _configuracao = _configuracao with { LimiteDoCorpoEmBytes = limite * 1024L * 1024L };
    }

    [When("a resposta fica fora da amostra de {int}%")]
    public void QuandoFicaForaDaAmostra(int percentual)
    {
        Amostragem(_role, percentual);
        _fapiInteractionId = Enumerable.Range(0, 1000).Select(i => $"fora-{i}").First(id => !AmostradorPorHash.DeveValidar(id, percentual));
    }

    [Given("a amostragem de {int}% no papel {string}")]
    public void DadoAAmostragem(int percentual, string papel)
    {
        _role = Codigos.RoleDe(papel);
        Amostragem(_role, percentual);
    }

    [When("a mesma resposta é avaliada duas vezes")]
    public void QuandoAvaliadaDuasVezes()
    {
        for (var i = 0; i < 2; i++)
        {
            _decisoes.Add(Validar().Motivo != MotivoNaoValidado.SampledOut);
        }
    }

    [Then("a decisão de validar deve ser a mesma nas duas")]
    public void EntaoADecisaoEAMesma() => Assert.Equal(_decisoes[0], _decisoes[1]);

    [When("chegam {int} respostas de um endpoint sem schema, na versão {string}")]
    public void QuandoChegamRespostasSemSchema(int quantidade, string versao)
    {
        _versao = versao;
        for (var i = 0; i < quantidade; i++)
        {
            _naoSuportados.Registrar(Resposta(), Validar());
        }
    }

    [Then("a lista de endpoints não suportados deve ter esse endpoint, {string} e {int}")]
    public void EntaoAListaTemOEndpoint(string versao, int contagem) =>
        Assert.Equal([new EndpointNaoSuportado(_endpoint, versao, contagem)], _naoSuportados.Lista());

    [Given("um endpoint que não está na tabela de endpoints validados pelo MQD")]
    public void DadoUmEndpointForaDoEscopo()
    {
        DadoUmaRespostaValida("/open-banking/accounts/v2/accounts");
        var schema = Embutida.Buscar(new EndpointTemplate(_endpoint), _versao)!;
        _regua = ReguaCom(schema with { NoEscopoOficial = false });
    }

    [When("uma resposta dele é validada")]
    public void QuandoUmaRespostaDeleEValidada() => _resultado = Validar();

    [Then("o resultado deve ser marcado {string}")]
    public void EntaoOResultadoEMarcado(string marca)
    {
        Assert.Equal("fora_do_escopo_oficial", marca);
        Assert.False(_resultado!.NoEscopoOficial);
    }

    /// <summary>A resposta fora do escopo passa pelo worker e pela prévia (spec 006): a família não aparece.</summary>
    [Then("não deve entrar na prévia do IQD")]
    public async Task EntaoNaoEntraNaPrevia()
    {
        var tempo = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DateTimeOffset.UtcNow);
        var opcoes = new Mqd.Servico.OpcoesDoMqd();
        var processador = new Mqd.Servico.Ingestao.ProcessadorDeLote(_regua, "c", new ValidadorDeResposta(_regua, _configuracao, tempo), opcoes, tempo);
        var evento = EventosDeTeste.Resposta(_corpo, role: "SERVER", endpoint: _endpoint);
        evento["source"] = "trafego";
        evento["environment"] = opcoes.Indicadores.AmbienteDaPrevia;
        var linhas = processador.Processar([InstanciaDoWorker.Mensagem(evento)]);
        var gravador = new GravadorEmMemoria();
        await gravador.Inserir("validacoes", linhas.Validacoes, CancellationToken.None);
        Assert.Equal(0, Assert.Single(gravador.Linhas("validacoes"))["no_escopo_oficial"]!.GetValue<int>());

        var agora = tempo.GetUtcNow();
        var (previa, _) = await new Mqd.Servico.Indicadores.ServicoDeIndicadores(new LeituraEmMemoria(gravador), new ClienteOficialFixo()).Previa(agora.Year, agora.Month, agora, CancellationToken.None);
        Assert.Empty(previa.Familias);
        Assert.Null(previa.Iqd);
    }

    [Then("o resultado deve ser {string}")]
    public void EntaoOResultadoDeveSer(string resultado) => Assert.Equal(resultado, Codigos.De(Resultado().Resultado));

    [Then("o resultado deve ser {string} com o motivo {string}")]
    public void EntaoNaoValidadoComMotivo(string resultado, string motivo)
    {
        Assert.Equal(resultado, Codigos.De(Resultado().Resultado));
        Assert.Equal(motivo, Codigos.De(Resultado().Motivo!.Value));
    }

    [Then("a resposta deve contar só na cobertura")]
    public void EntaoContaSoNaCobertura()
    {
        Assert.Equal(Mqd.Dominio.Validacao.Resultado.NotValidated, Resultado().Resultado);
        Assert.False(Resultado().TemErroDeSchema());
    }

    [Then("deve haver o erro {string} com a palavra-chave {string} no campo {string}")]
    public void EntaoDeveHaverOErroNoCampo(string tipo, string palavra, string campo) =>
        Assert.Contains(Resultado().Erros, e => e.TipoOficial == tipo && e.PalavraChave == palavra && e.Campo == campo);

    [Then("deve haver o erro {string} com a palavra-chave {string}")]
    public void EntaoDeveHaverOErro(string tipo, string palavra) =>
        Assert.Contains(Resultado().Erros, e => e.TipoOficial == tipo && e.PalavraChave == palavra);

    [Then("deve haver {int} linha de erro com {int} ocorrências")]
    public void EntaoUmaLinhaComOcorrencias(int linhas, int ocorrencias)
    {
        Assert.Equal(linhas, Resultado().Erros.Count);
        Assert.Equal(ocorrencias, Resultado().Erros[0].Ocorrencias);
    }

    [Then("o caminho de exemplo deve ser de um dos {int} registros")]
    public void EntaoOCaminhoEDeUmDosRegistros(int registros)
    {
        var indice = int.Parse(CaminhoNormalizado.Segmentos(Resultado().Erros[0].CaminhoDeExemplo)[1], System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(indice, 0, registros - 1);
    }

    [Then("o campo do erro deve manter o segmento numérico")]
    public void EntaoOCampoMantemOIndice() => Assert.Equal("links.1", Assert.Single(Resultado().Erros).Campo);

    private ResultadoDaValidacao Resultado() => _resultado ??= Validar();

    private ResultadoDaValidacao Validar() => new ValidadorDeResposta(_regua, _configuracao, TimeProvider.System).Validar(Resposta());

    private RespostaCapturada Resposta()
    {
        var bytes = _bytes ?? Encoding.UTF8.GetBytes(_corpo!.ToJsonString());
        return new()
        {
            Role = _role,
            Endpoint = new EndpointTemplate(_endpoint),
            ApiVersion = _versao,
            FapiInteractionId = _fapiInteractionId,
            Body = bytes,
            BodyBytes = _tamanho ?? bytes.Length,
        };
    }

    private void Amostragem(Role role, int percentual) =>
        _configuracao = _configuracao with { Amostragem = new ConfiguracaoDaAmostragem([new RegraDeAmostragem(role, null, percentual)]) };

    private void UsarSintetico(JsonObject schema, JsonObject corpo)
    {
        schema["$schema"] = "https://json-schema.org/draft/2020-12/schema";
        _endpoint = Sintetico;
        _versao = "v1";
        _regua = ReguaCom(new SchemaDeEndpoint("sintetico", "sintetico", new EndpointTemplate(Sintetico), "v1", "1.0.0", "5157e71c", true, Elemento(schema)));
        _corpo = corpo;
    }

    private void Trocar(string caminho, string valor, JsonObject? registro = null)
    {
        var partes = caminho.Split('.');
        var alvo = partes.SkipLast(1).Aggregate((JsonNode)(registro ?? Registro), (no, nome) => no[nome]!);
        alvo[partes[^1]] = valor;
    }

    private static JsonObject? Achar(JsonNode no, string campo) => no switch
    {
        JsonObject objeto when objeto.ContainsKey(campo) => objeto,
        JsonObject objeto => objeto.Select(p => p.Value is null ? null : Achar(p.Value, campo)).FirstOrDefault(o => o is not null),
        JsonArray lista => lista.Select(i => i is null ? null : Achar(i, campo)).FirstOrDefault(o => o is not null),
        _ => null,
    };

    private static ReguaDoDominio ReguaCom(SchemaDeEndpoint schema) =>
        new(Embutida.ReguaId, Embutida.Repositorio, Embutida.CommitDasSpecs, Embutida.VersaoClienteOficial, [], [schema]);

    private static JsonElement Elemento(JsonNode no) => JsonDocument.Parse(no.ToJsonString()).RootElement;
}
