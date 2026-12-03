using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Mqd.Dominio.Regua;
using Mqd.Dominio.Validacao;
using Mqd.Regua.Geracao;
using Mqd.Validacao;

namespace Mqd.Testes.Unidade.Validacao;

/// <summary>SC-003 da spec 002 (RNF13): página de 1.000 transações, com o dobro da meta de folga para o contêiner dos portões.</summary>
[Collection(SemParalelismo.Nome)]
public sealed class CustoDaValidacaoTests
{
    private const string Transacoes = "/open-banking/accounts/v2/accounts/{accountId}/transactions";

    private static RespostaCapturada Pagina(bool invalida)
    {
        var corpo = ExemplosDaRegua.De(Transacoes);
        var modelo = corpo["data"]![0]!;
        var lista = new JsonArray();
        for (var i = 0; i < 1000; i++)
        {
            var registro = modelo.DeepClone();
            registro["transactionId"] = $"T{i}";
            if (invalida)
            {
                registro["transactionAmount"]!["amount"] = "1500.5";
            }

            lista.Add(registro);
        }

        corpo["data"] = lista;
        var bytes = Encoding.UTF8.GetBytes(corpo.ToJsonString());
        return new RespostaCapturada
        {
            Role = Role.Server,
            Endpoint = new EndpointTemplate(Transacoes),
            ApiVersion = "v2",
            FapiInteractionId = "custo",
            Body = bytes,
            BodyBytes = bytes.Length,
        };
    }

    [Theory]
    [InlineData(false, 300)]
    [InlineData(true, 800)]
    public void Pagina_de_mil_transacoes_dentro_do_orcamento(bool invalida, int limiteEmMs)
    {
        var validador = new ValidadorDeResposta(FormatoDaRegua.Embutida(), ConfiguracaoDaValidacao.Padrao, TimeProvider.System);
        var pagina = Pagina(invalida);
        validador.Validar(pagina);

        var tempos = Enumerable.Range(0, 5).Select(_ =>
        {
            var relogio = Stopwatch.StartNew();
            var resultado = validador.Validar(pagina);
            Assert.Equal(invalida ? Resultado.Invalid : Resultado.Valid, resultado.Resultado);
            return relogio.ElapsedMilliseconds;
        }).Order().ToList();

        Assert.True(tempos[2] <= limiteEmMs, $"Mediana de {tempos[2]} ms, acima de {limiteEmMs} ms: {string.Join(", ", tempos)}.");
    }
}
