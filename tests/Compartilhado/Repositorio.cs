namespace Mqd.Testes;

/// <summary>Caminhos a partir da raiz do repositório (a pasta que tem o Mqd.slnx).</summary>
internal static class Repositorio
{
    public static string Raiz { get; } = Achar();

    public static string Caminho(params string[] partes) => Path.Combine([Raiz, .. partes]);

    /// <summary>Pasta das specs baixadas no commit travado; os portões baixam antes dos testes.</summary>
    public static string PastaDasSpecs()
    {
        var trava = Mqd.Regua.Travamento.TravaDasSpecs.Ler(Caminho("specs.lock.json"));
        var pasta = Caminho(".specs", trava.Commit);
        Assert.True(Directory.Exists(pasta), $"Specs ausentes em {pasta}: rode 'specs baixar'.");
        return pasta;
    }

    private static string Achar()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta is not null && !File.Exists(Path.Combine(pasta.FullName, "Mqd.slnx")))
        {
            pasta = pasta.Parent;
        }

        return pasta?.FullName ?? throw new InvalidOperationException("Raiz do repositório não encontrada.");
    }
}
