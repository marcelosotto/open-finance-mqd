namespace Mqd.Testes;

/// <summary>Pasta temporária apagada no fim do teste.</summary>
internal sealed class PastaTemporaria : IDisposable
{
    public PastaTemporaria()
    {
        Caminho = Path.Combine(Path.GetTempPath(), "mqd-testes", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Caminho);
    }

    public string Caminho { get; }

    public string Arquivo(string relativo, string conteudo)
    {
        var destino = Path.Combine(Caminho, relativo);
        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
        File.WriteAllText(destino, conteudo);
        return destino;
    }

    public void Dispose()
    {
        if (Directory.Exists(Caminho))
        {
            Directory.Delete(Caminho, recursive: true);
        }
    }
}
