using System.Text.Json;

namespace Mqd.Dominio.Regua;

/// <summary>Um JSON Schema da régua: endpoint × versão maior da URL (RN01, RN05 a RN07).</summary>
/// <param name="Api">Identificador da spec no travamento (<c>accounts</c>).</param>
/// <param name="Family">Família, com o mesmo valor que o Coletor envia no evento.</param>
/// <param name="Endpoint">Template completo, com o prefixo do servidor.</param>
/// <param name="VersaoApi">Versão maior da URL (<c>v2</c>).</param>
/// <param name="VersaoSpec">Versão da spec (<c>2.5.1</c>).</param>
/// <param name="SchemaHash">8 hexadecimais do SHA-256 do schema canônico.</param>
/// <param name="NoEscopoOficial">Se o endpoint está na tabela de endpoints validados pelo MQD oficial.</param>
/// <param name="Schema">JSON Schema 2020-12.</param>
public sealed record SchemaDeEndpoint(
    string Api,
    string Family,
    EndpointTemplate Endpoint,
    string VersaoApi,
    string VersaoSpec,
    string SchemaHash,
    bool NoEscopoOficial,
    JsonElement Schema);
