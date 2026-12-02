namespace Mqd.Dominio.Validacao;

/// <summary>
/// Junta as falhas de uma resposta por origem × campo × tipo (RN25): uma linha com as ocorrências, o
/// primeiro caminho real, o valor encontrado já mascarado e o que a régua pede.
/// </summary>
public static class AgrupadorDeErros
{
    public static IReadOnlyList<ErroDeQualidade> Agrupar(IEnumerable<FalhaDeSchema> falhas, Mascarador mascarador)
    {
        ArgumentNullException.ThrowIfNull(falhas);
        ArgumentNullException.ThrowIfNull(mascarador);
        var linhas = new List<ErroDeQualidade>();
        var posicao = new Dictionary<(string Campo, string Tipo), int>();
        foreach (var falha in falhas)
        {
            var campo = CaminhoNormalizado.De(falha.CaminhoDaInstancia, falha.CampoAusente);
            if (posicao.TryGetValue((campo, falha.TipoOficial), out var indice))
            {
                linhas[indice] = linhas[indice] with { Ocorrencias = linhas[indice].Ocorrencias + 1 };
                continue;
            }

            posicao[(campo, falha.TipoOficial)] = linhas.Count;
            linhas.Add(new ErroDeQualidade(
                OrigemDaRegra.Schema,
                campo,
                falha.TipoOficial,
                falha.PalavraChave,
                1,
                CaminhoNormalizado.Exemplo(falha.CaminhoDaInstancia, falha.CampoAusente),
                mascarador.ValorDeExemplo(falha.CaminhoDaInstancia, falha.Valor),
                falha.Esperado));
        }

        return linhas;
    }
}
