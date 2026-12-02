using Mqd.Dominio.Regua;

namespace Mqd.Dominio.Validacao;

/// <summary>Os campos do evento <c>resposta.capturada</c> que a validação usa (contrato de entrada).</summary>
public sealed record RespostaCapturada
{
    public required Role Role { get; init; }

    /// <summary>Template da rota, nunca a URL real (RN23).</summary>
    public required EndpointTemplate Endpoint { get; init; }

    /// <summary>Versão maior da URL (<c>v2</c>).</summary>
    public required string ApiVersion { get; init; }

    public string Family { get; init; } = "";

    /// <summary>Classe de frequência do endpoint, usada na amostragem (RN28).</summary>
    public string FrequencyClass { get; init; } = "";

    /// <summary>O <c>x-fapi-interaction-id</c>, que decide a amostragem e vira o <c>trace_id</c>.</summary>
    public required string FapiInteractionId { get; init; }

    /// <summary>
    /// No <c>CLIENT</c>, o valor que voltou na resposta; no <c>SERVER</c>, o que veio na requisição. Vazio no
    /// <c>SERVER</c> quer dizer que a instituição gerou o valor (RN30).
    /// </summary>
    public string ReceivedFapiInteractionId { get; init; } = "";

    /// <summary>A query string da requisição, sem o <c>?</c>, para a janela de datas (RN31).</summary>
    public string Query { get; init; } = "";

    /// <summary>Os bytes do corpo, ou nulo quando o evento chegou sem corpo.</summary>
    public ReadOnlyMemory<byte>? Body { get; init; }

    /// <summary>Tamanho declarado do corpo.</summary>
    public long BodyBytes { get; init; }

    /// <summary>Motivo do corpo ausente (<c>corpo_grande_demais</c>) ou vazio.</summary>
    public string? BodySkipReason { get; init; }
}
