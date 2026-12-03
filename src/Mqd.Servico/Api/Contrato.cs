using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Mqd.Servico.Api;

/// <summary>O contrato da API publicado pelo próprio módulo, com o Swagger UI em <c>/swagger</c> (research R5 da spec 010).</summary>
public static class Contrato
{
    public const string Caminho = "/swagger/validador-mqd.yaml";

    /// <summary>O YAML embutido no assembly, a partir de <c>openapi/validador-mqd.yaml</c>.</summary>
    public static string Yaml()
    {
        using var recurso = typeof(Contrato).Assembly.GetManifestResourceStream("validador-mqd.yaml")
            ?? throw new InvalidOperationException("O contrato validador-mqd.yaml não foi embutido.");
        using var leitor = new StreamReader(recurso);
        return leitor.ReadToEnd();
    }

    /// <summary>Fora do grupo autenticado: o contrato não tem dado.</summary>
    public static void Publicar(WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var yaml = Yaml();
        app.MapGet(Caminho, () => Results.Text(yaml, "application/yaml; charset=utf-8"));
        app.UseSwaggerUI(ui =>
        {
            ui.RoutePrefix = "swagger";
            ui.DocumentTitle = "API do Validador MQD";
            ui.SwaggerEndpoint(Caminho, "API do Validador MQD");
        });
    }
}
