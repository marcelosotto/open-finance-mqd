namespace Mqd.Dominio.Validacao;

/// <summary>Endpoint que chegou sem schema na régua, como a <c>UnsupportedEndpoints</c> do oficial (RN16).</summary>
public sealed record EndpointNaoSuportado(string Endpoint, string ApiVersion, long Contagem);

/// <summary>Total dos resultados <c>no_schema</c> por endpoint × versão (RN16).</summary>
public sealed class EndpointsNaoSuportados
{
    private readonly Lock _trava = new();
    private readonly Dictionary<(string, string), long> _contagem = [];

    public void Registrar(RespostaCapturada resposta, ResultadoDaValidacao resultado)
    {
        ArgumentNullException.ThrowIfNull(resposta);
        ArgumentNullException.ThrowIfNull(resultado);
        if (resultado.Motivo != MotivoNaoValidado.NoSchema)
        {
            return;
        }

        lock (_trava)
        {
            var chave = (resposta.Endpoint.Valor, resposta.ApiVersion);
            _contagem[chave] = _contagem.GetValueOrDefault(chave) + 1;
        }
    }

    public IReadOnlyList<EndpointNaoSuportado> Lista()
    {
        lock (_trava)
        {
            return _contagem
                .Select(c => new EndpointNaoSuportado(c.Key.Item1, c.Key.Item2, c.Value))
                .OrderBy(e => e.Endpoint, StringComparer.Ordinal)
                .ThenBy(e => e.ApiVersion, StringComparer.Ordinal)
                .ToList();
        }
    }
}
