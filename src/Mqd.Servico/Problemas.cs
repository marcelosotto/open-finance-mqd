using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;

namespace Mqd.Servico;

/// <summary>Erros em <c>problem+json</c> (RFC 9457) e o token de serviço (RN82).</summary>
public static class Problemas
{
    public static IResult Criar(HttpContext contexto, int status, string tipo, string titulo, string? detalhe = null, object? erros = null)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var extensoes = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (contexto.Request.Headers.TryGetValue("X-Correlation-Id", out var correlacao))
        {
            extensoes["correlationId"] = correlacao.ToString();
        }

        if (erros is not null)
        {
            extensoes["errors"] = erros;
        }

        return Results.Problem(detalhe, contexto.Request.Path, status, titulo, $"urn:mqd:{tipo}", extensoes);
    }

    /// <summary>O nome do produtor cuja credencial veio no <c>Authorization: Bearer</c>, ou nulo.</summary>
    public static string? Produtor(HttpRequest pedido, IReadOnlyDictionary<string, string> produtores)
    {
        ArgumentNullException.ThrowIfNull(produtores);
        return produtores.FirstOrDefault(p => Autenticado(pedido, p.Value)).Key;
    }

    /// <summary>Confere o <c>Authorization: Bearer</c> em tempo constante.</summary>
    public static bool Autenticado(HttpRequest pedido, string token)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var cabecalho = pedido.Headers.Authorization.ToString();
        const string prefixo = "Bearer ";
        if (string.IsNullOrEmpty(token) || !cabecalho.StartsWith(prefixo, StringComparison.Ordinal))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(cabecalho[prefixo.Length..]), Encoding.UTF8.GetBytes(token));
    }
}
