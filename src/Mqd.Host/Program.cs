using Mqd.Servico;

// Sonda de saúde do compose, sem curl na imagem: dotnet Mqd.Host.dll --verificar http://localhost:8080/saude/vivo
if (args is ["--verificar", var url])
{
    using var cliente = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
    try
    {
        using var resposta = await cliente.GetAsync(new Uri(url)).ConfigureAwait(false);
        return resposta.IsSuccessStatusCode ? 0 : 1;
    }
    catch (HttpRequestException)
    {
        return 1;
    }
    catch (TaskCanceledException)
    {
        return 1;
    }
}

var builder = WebApplication.CreateBuilder(args);
var opcoes = Composicao.Adicionar(builder);
var app = builder.Build();
Composicao.Mapear(app, opcoes);
await app.RunAsync().ConfigureAwait(false);
return 0;
