namespace Mqd.Dominio.Regua;

/// <summary>A régua que vale agora para validar as respostas.</summary>
public interface IReguaAtiva
{
    /// <summary>Identificador da régua, gravado em todo resultado (RN05).</summary>
    string ReguaId { get; }

    /// <summary>Commit das specs de onde a régua saiu.</summary>
    string CommitDasSpecs { get; }

    /// <summary>O schema do endpoint na versão maior, ou nulo quando não há (RN16).</summary>
    SchemaDeEndpoint? Buscar(EndpointTemplate endpoint, string versaoApi);
}

/// <summary>Conjunto de schemas gerados das specs fixadas por commit (RN01, ADR-002).</summary>
public sealed class Regua : IReguaAtiva
{
    private readonly Dictionary<(string Endpoint, string VersaoApi), SchemaDeEndpoint> _porChave;

    public Regua(
        string reguaId,
        string repositorio,
        string commitDasSpecs,
        string versaoClienteOficial,
        IReadOnlyList<AvisoDeConversao> avisos,
        IReadOnlyList<SchemaDeEndpoint> schemas)
    {
        ArgumentNullException.ThrowIfNull(schemas);
        ReguaId = reguaId;
        Repositorio = repositorio;
        CommitDasSpecs = commitDasSpecs;
        VersaoClienteOficial = versaoClienteOficial;
        Avisos = avisos;
        Schemas = schemas;
        _porChave = new();
        foreach (var schema in schemas)
        {
            if (!_porChave.TryAdd((schema.Endpoint.Valor, schema.VersaoApi), schema))
            {
                throw new ArgumentException($"Schema repetido: {schema.Endpoint} {schema.VersaoApi}.", nameof(schemas));
            }
        }
    }

    public string ReguaId { get; }

    public string Repositorio { get; }

    public string CommitDasSpecs { get; }

    /// <summary>Versão do cliente oficial usada como referência de paridade (RN09).</summary>
    public string VersaoClienteOficial { get; }

    public IReadOnlyList<AvisoDeConversao> Avisos { get; }

    public IReadOnlyList<SchemaDeEndpoint> Schemas { get; }

    public SchemaDeEndpoint? Buscar(EndpointTemplate endpoint, string versaoApi)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        return _porChave.GetValueOrDefault((endpoint.Valor, versaoApi));
    }
}
