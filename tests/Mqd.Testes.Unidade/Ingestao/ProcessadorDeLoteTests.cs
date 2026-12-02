using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Time.Testing;
using Mqd.Regua.Geracao;
using Mqd.Servico;
using Mqd.Servico.Ingestao;
using Mqd.Validacao;

namespace Mqd.Testes.Unidade.Ingestao;

public sealed class ProcessadorDeLoteTests
{
    private static readonly Mqd.Dominio.Regua.Regua Regua = FormatoDaRegua.Embutida();

    private static ProcessadorDeLote Processador(bool pseudonimos = true)
    {
        var tempo = new FakeTimeProvider(new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero));
        return new ProcessadorDeLote(Regua, Regua.CommitDasSpecs, new ValidadorDeResposta(Regua, ConfiguracaoDaValidacao.Padrao, tempo), new OpcoesDoMqd { GravarPseudonimos = pseudonimos }, tempo);
    }

    private static MensagemDoLog Mensagem(JsonNode evento, long offset = 7) => new("mqd.resposta.capturada", 2, offset, Encoding.UTF8.GetBytes(evento.ToJsonString()));

    [Fact]
    public void Resposta_invalida_vira_linha_de_validacao_e_de_erro()
    {
        var evento = EventosDeTeste.Resposta(EventosDeTeste.CorpoComAmountInvalido(), "11111111-1111-4111-8111-111111111111");
        evento["timestamp"] = "2026-12-02T09:59:00.500Z";

        var linhas = Processador().Processar([Mensagem(evento)]);

        var validacao = Assert.Single(linhas.Validacoes);
        Assert.Equal("11111111-1111-4111-8111-111111111111", validacao["trace_id"]!.GetValue<string>());
        Assert.Equal("invalid", validacao["resultado"]!.GetValue<string>());
        Assert.Equal(EventosDeTeste.BancoBeta, validacao["contraparte"]!.GetValue<string>());
        Assert.Equal("2026-12-02 09:59:00.500", validacao["timestamp"]!.GetValue<string>());
        Assert.Equal("2026-12-02 10:00:00.000", validacao["validado_em"]!.GetValue<string>());
        Assert.Equal(Regua.ReguaId, validacao["regua_id"]!.GetValue<string>());
        Assert.Equal(1, validacao["erros_schema"]!.GetValue<int>());
        Assert.Equal(new string('a', 64), validacao["document_hash"]!.GetValue<string>());
        Assert.Equal(("mqd.resposta.capturada", 2, 7L), (validacao["log_topico"]!.GetValue<string>(), validacao["log_particao"]!.GetValue<int>(), validacao["log_offset"]!.GetValue<long>()));
        var erro = Assert.Single(linhas.Erros);
        Assert.Equal(("data.transactionAmount.amount", "pattern", "1500.5"), (erro["campo"]!.GetValue<string>(), erro["tipo_oficial"]!.GetValue<string>(), erro["valor_mascarado"]!.GetValue<string>()));
        Assert.Equal(0, linhas.Malformados);
    }

    [Fact]
    public void Familia_oficial_vem_da_regua()
    {
        var contas = EventosDeTeste.Resposta();
        contas["family"] = "Contas";
        var semSchema = EventosDeTeste.Resposta();
        semSchema["family"] = "Contas";
        semSchema["apiVersion"] = "v9";
        var linhas = Processador().Processar([Mensagem(contas), Mensagem(semSchema)]);
        Assert.Equal("accounts", linhas.Validacoes[0]["familia"]!.GetValue<string>());
        Assert.Equal("Contas", linhas.Validacoes[1]["familia"]!.GetValue<string>());
    }

    [Fact]
    public void Pseudonimos_so_com_a_chave_de_implantacao()
    {
        var validacao = Assert.Single(Processador(pseudonimos: false).Processar([Mensagem(EventosDeTeste.Resposta())]).Validacoes);
        Assert.Equal("", validacao["document_hash"]!.GetValue<string>());
        Assert.Equal("", validacao["hmac_key_version"]!.GetValue<string>());
        Assert.Equal("valid", validacao["resultado"]!.GetValue<string>());
    }

    [Fact]
    public void Papel_servidor_corpo_em_texto_e_endpoint_desconhecido()
    {
        var servidor = EventosDeTeste.Resposta(role: "SERVER");
        servidor["body"] = "<html>";
        var desconhecido = EventosDeTeste.Resposta();
        desconhecido["endpoint"] = "";
        var semCorpo = EventosDeTeste.Resposta();
        semCorpo["body"] = null;

        var linhas = Processador().Processar([Mensagem(servidor), Mensagem(desconhecido), Mensagem(semCorpo)]);

        Assert.Equal(EventosDeTeste.Receptora, linhas.Validacoes[0]["contraparte"]!.GetValue<string>());
        Assert.Equal("not_json", linhas.Validacoes[0]["motivo"]!.GetValue<string>());
        Assert.Equal("no_schema", linhas.Validacoes[1]["motivo"]!.GetValue<string>());
        Assert.Equal("not_json", linhas.Validacoes[2]["motivo"]!.GetValue<string>());
    }

    [Fact]
    public void Evento_malformado_e_contado_e_pulado()
    {
        var semRole = EventosDeTeste.Resposta();
        semRole.Remove("role");
        var semHora = EventosDeTeste.Resposta();
        semHora["timestamp"] = "ontem";
        var linhas = Processador().Processar(
        [
            new MensagemDoLog("t", 0, 1, Encoding.UTF8.GetBytes("não é JSON")),
            new MensagemDoLog("t", 0, 2, Encoding.UTF8.GetBytes("[]")),
            Mensagem(semRole),
            Mensagem(semHora),
            Mensagem(EventosDeTeste.Resposta()),
        ]);

        Assert.Equal(4, linhas.Malformados);
        Assert.Single(linhas.Validacoes);
    }
}
