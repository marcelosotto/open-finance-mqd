using Microsoft.AspNetCore.Http;

namespace Mqd.Servico.Api;

/// <summary>
/// Quem pede, em todo pedido da API (RN82, research R1 da spec 010): <c>X-Usuario</c> e <c>X-Perfil</c> obrigatórios; o
/// <c>X-Correlation-Id</c> ausente é gerado e devolvido na resposta. O BFF manda texto com acento em <c>X-Motivo</c> e
/// <c>X-Aprovador</c> codificado por percentual (UTF-8, RFC 3986); o valor é decodificado aqui, antes do histórico.
/// </summary>
public static class QuemPede
{
    public const string Correlacao = "X-Correlation-Id";
    public const int TamanhoMaximoDoUsuario = 200;
    public const int TamanhoMaximoDaCorrelacao = 100;
    public static readonly IReadOnlySet<string> Perfis = new HashSet<string>(StringComparer.Ordinal) { "atendimento", "configuracao", "engenharia" };

    private static readonly string[] Codificados = ["X-Motivo", "X-Aprovador"];

    /// <summary>O problema quando falta quem pede; nulo quando o pedido segue.</summary>
    public static IResult? Conferir(HttpContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var cabecalhos = contexto.Request.Headers;
        if (cabecalhos[Correlacao].ToString() is not { Length: > 0 and <= TamanhoMaximoDaCorrelacao } correlacao)
        {
            correlacao = Guid.NewGuid().ToString();
            cabecalhos[Correlacao] = correlacao;
        }

        contexto.Response.Headers[Correlacao] = correlacao;
        foreach (var nome in Codificados)
        {
            if (cabecalhos[nome].ToString() is { } valor && valor.Contains('%', StringComparison.Ordinal))
            {
                cabecalhos[nome] = Decodificado(valor);
            }
        }

        if (cabecalhos["X-Usuario"].ToString() is not { Length: > 0 and <= TamanhoMaximoDoUsuario })
        {
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "cabecalho-invalido", "Informe X-Usuario, com até 200 caracteres");
        }

        return Perfis.Contains(cabecalhos["X-Perfil"].ToString())
            ? null
            : Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "cabecalho-invalido", "Informe X-Perfil: atendimento, configuracao ou engenharia");
    }

    /// <summary>O texto decodificado por percentual; uma sequência inválida, como um <c>%</c> solto, fica como veio.</summary>
    public static string Decodificado(string valor) => Uri.UnescapeDataString(valor);
}
