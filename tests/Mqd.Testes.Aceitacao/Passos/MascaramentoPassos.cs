using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mqd.Dominio.Regua;
using Mqd.Dominio.Validacao;
using Mqd.Regua.Geracao;
using Mqd.Validacao;
using Reqnroll;

namespace Mqd.Testes.Aceitacao.Passos;

/// <summary>
/// Passos de mascaramento.feature (spec 002). A busca do documento cobre o resultado da validação; a
/// gravação, os logs e os alertas entram nas specs que os criam. A cota de amostras é da spec 005.
/// </summary>
[Binding]
public sealed class MascaramentoPassos
{
    private const string Identificacoes = "/open-banking/customers/v2/personal/identifications";

    private string _mascarado = "";
    private string _documento = "";
    private JsonNode? _corpo;
    private string _saidas = "";
    private Exception? _recusa;

    [When(@"^o atributo ""(.*)"" com valor (.*) é mascarado$")]
    public void QuandoOAtributoEMascarado(string atributo, string valor)
    {
        // Os atributos da lista saem iguais pela configuração e pela regra; amount mostra a regra para número.
        var elemento = JsonDocument.Parse(valor).RootElement;
        _mascarado = Mascarador.Mascarar(elemento);
        if (ConfiguracaoDaMascara.Padrao.Atributos.Contains(atributo))
        {
            Assert.Equal(_mascarado, new Mascarador(ConfiguracaoDaMascara.Padrao).MascararValor(atributo, elemento));
        }
    }

    [Then(@"^o valor gravado deve ser (.*)$")]
    public void EntaoOValorGravadoE(string esperado) => Assert.Equal(esperado, _mascarado);

    [Given("uma resposta inválida com {string} igual a {string}")]
    public void DadoUmaRespostaInvalida(string atributo, string valor)
    {
        _documento = valor;
        _corpo = ExemplosDaRegua.De(Identificacoes);
        var registro = _corpo["data"]![0]!.AsObject();
        Trocar(registro, atributo, valor);
        // O erro fica noutro campo: o documento só aparece no corpo, que sai mascarado no payload.
        registro["birthDate"] = "01/01/1990";
    }

    [When("ela é validada e gravada")]
    public void QuandoEValidada()
    {
        var bytes = Encoding.UTF8.GetBytes(_corpo!.ToJsonString());
        var resultado = new ValidadorDeResposta(FormatoDaRegua.Embutida(), ConfiguracaoDaValidacao.Padrao, TimeProvider.System).Validar(new RespostaCapturada
        {
            Role = Role.Server,
            Endpoint = new EndpointTemplate(Identificacoes),
            ApiVersion = "v2",
            FapiInteractionId = "0b0a9c1e-1111-4111-8111-000000000002",
            Body = bytes,
            BodyBytes = bytes.Length,
        });
        Assert.Equal(Resultado.Invalid, resultado.Resultado);
        _saidas = JsonSerializer.Serialize(resultado);
    }

    [Then("{string} não deve aparecer em resultados, erros, amostras, logs nem alertas")]
    public void EntaoNaoAparece(string documento)
    {
        Assert.Equal(_documento, documento);
        Assert.DoesNotContain(documento, _saidas, StringComparison.Ordinal);
    }

    [When("Tiago tenta tirar {string} da lista de máscara")]
    public void QuandoTiraDaMascara(string atributo) =>
        _recusa = Record.Exception(() => new ConfiguracaoDaMascara(ConfiguracaoDaMascara.Padrao.Atributos.Where(a => a != atributo)));

    [Then("a mudança deve ser recusada")]
    public void EntaoAMudancaERecusada() => Assert.IsType<ArgumentException>(_recusa);

    private const string MotivoDaCota = "Adiado: a cota de amostras por erro e hora no ambiente é da spec 005 (spec 002, Assumptions).";

    [Given("o limite de {int} amostras por erro")]
    [When("{int} respostas têm o mesmo erro na mesma hora")]
    [Then("devem existir {int} amostras desse erro nessa hora")]
    public static void AdiadoComNumero(int numero) => Assert.Skip($"{MotivoDaCota} ({numero})");

    [Given("duas instâncias do validador")]
    public static void Adiado() => Assert.Skip(MotivoDaCota);

    private static void Trocar(JsonNode no, string atributo, string valor)
    {
        switch (no)
        {
            case JsonObject objeto:
                foreach (var (nome, filho) in objeto.ToList())
                {
                    if (nome == atributo)
                    {
                        objeto[nome] = valor;
                    }
                    else if (filho is not null)
                    {
                        Trocar(filho, atributo, valor);
                    }
                }

                break;
            case JsonArray lista:
                foreach (var item in lista)
                {
                    if (item is not null)
                    {
                        Trocar(item, atributo, valor);
                    }
                }

                break;
        }
    }
}
