using System.Text.Json;
using Mqd.Dominio.Regras;
using Mqd.Dominio.Regua;
using Mqd.Dominio.Validacao;

namespace Mqd.Validacao;

/// <summary>Limite do corpo, amostragem e máscara da validação (RN27, RN28, RN40).</summary>
/// <param name="LimiteDoCorpoEmBytes">Acima disso, <c>body_too_large</c>; padrão 2 MB.</param>
/// <param name="Amostragem">Percentuais por papel e classe.</param>
/// <param name="Mascara">Atributos mascarados.</param>
public sealed record ConfiguracaoDaValidacao(long LimiteDoCorpoEmBytes, ConfiguracaoDaAmostragem Amostragem, ConfiguracaoDaMascara Mascara)
{
    public const long DoisMegabytes = 2 * 1024 * 1024;

    public static ConfiguracaoDaValidacao Padrao { get; } = new(DoisMegabytes, ConfiguracaoDaAmostragem.Padrao, ConfiguracaoDaMascara.Padrao);
}

/// <summary>
/// UC03: decide tamanho, amostragem, schema e JSON, nessa ordem (FR-014 da spec 002), valida, agrupa e
/// mascara. Nunca lança exceção para fora (RN26).
/// </summary>
public sealed class ValidadorDeResposta
{
    private readonly IReguaAtiva _regua;
    private readonly ConfiguracaoDaValidacao _configuracao;
    private readonly TimeProvider _tempo;
    private readonly IValidadorDeSchema _schema;
    private readonly Mascarador _mascarador;
    private readonly IReadOnlyList<IRegraDaResposta> _regras;

    /// <summary>As regras além do MQD da spec 004 (RN30, RN31).</summary>
    public static IReadOnlyList<IRegraDaResposta> RegrasPadrao { get; } = [new RegraInteractionId(), new RegraJanelaDeDatas()];

    public ValidadorDeResposta(
        IReguaAtiva regua, ConfiguracaoDaValidacao configuracao, TimeProvider tempo, IValidadorDeSchema? schema = null, IReadOnlyList<IRegraDaResposta>? regras = null)
    {
        ArgumentNullException.ThrowIfNull(regua);
        ArgumentNullException.ThrowIfNull(configuracao);
        ArgumentNullException.ThrowIfNull(tempo);
        _regua = regua;
        _configuracao = configuracao;
        _tempo = tempo;
        _schema = schema ?? new ValidadorDeSchema();
        _mascarador = new Mascarador(configuracao.Mascara);
        _regras = regras ?? RegrasPadrao;
    }

    public ResultadoDaValidacao Validar(RespostaCapturada resposta)
    {
        ArgumentNullException.ThrowIfNull(resposta);
        var inicio = _tempo.GetTimestamp();
        var resultado = Avaliar(resposta);
        return resultado with { CustoMicros = (long)_tempo.GetElapsedTime(inicio).TotalMicroseconds };
    }

    private ResultadoDaValidacao Avaliar(RespostaCapturada resposta)
    {
        if (!string.IsNullOrEmpty(resposta.BodySkipReason)
            || resposta.BodyBytes > _configuracao.LimiteDoCorpoEmBytes
            || resposta.Body?.Length > _configuracao.LimiteDoCorpoEmBytes)
        {
            return NaoValidado(MotivoNaoValidado.BodyTooLarge, null);
        }

        if (!AmostradorPorHash.DeveValidar(resposta.FapiInteractionId, _configuracao.Amostragem.Percentual(resposta.Role, resposta.FrequencyClass)))
        {
            return NaoValidado(MotivoNaoValidado.SampledOut, null);
        }

        var schema = _regua.Buscar(resposta.Endpoint, resposta.ApiVersion);
        if (schema is null)
        {
            return NaoValidado(MotivoNaoValidado.NoSchema, null);
        }

        if (resposta.Body is not { } corpo || !TentarLer(corpo, out var documento))
        {
            return NaoValidado(MotivoNaoValidado.NotJson, schema);
        }

        using (documento)
        {
            try
            {
                var raiz = documento.RootElement;
                var erros = AgrupadorDeErros.Agrupar(_schema.Validar(raiz, schema), _mascarador)
                    .Concat(_regras.SelectMany(r => r.Avaliar(resposta, raiz)))
                    .ToList();
                return Base(erros.Count == 0 ? Resultado.Valid : Resultado.Invalid, schema) with
                {
                    Erros = erros,
                    Registros = Registros(raiz),
                    PayloadMascarado = erros.Count == 0 ? null : _mascarador.MascararPayloadEmTexto(raiz),
                };
            }
#pragma warning disable CA1031 // RN26: a validação nunca lança erro para fora; a falha vira validator_error.
            catch (Exception)
#pragma warning restore CA1031
            {
                return NaoValidado(MotivoNaoValidado.ValidatorError, schema);
            }
        }
    }

    private static bool TentarLer(ReadOnlyMemory<byte> corpo, out JsonDocument documento)
    {
        try
        {
            documento = JsonDocument.Parse(corpo);
            return true;
        }
        catch (JsonException)
        {
            documento = null!;
            return false;
        }
    }

    private static int Registros(JsonElement raiz) =>
        raiz.ValueKind == JsonValueKind.Object && raiz.TryGetProperty("data", out var data)
            ? data.ValueKind switch
            {
                JsonValueKind.Array => data.GetArrayLength(),
                JsonValueKind.Object => 1,
                _ => 0,
            }
            : 0;

    private ResultadoDaValidacao NaoValidado(MotivoNaoValidado motivo, SchemaDeEndpoint? schema) =>
        Base(Resultado.NotValidated, schema) with { Motivo = motivo };

    private ResultadoDaValidacao Base(Resultado resultado, SchemaDeEndpoint? schema) => new()
    {
        Resultado = resultado,
        ReguaId = _regua.ReguaId,
        SchemaHash = schema?.SchemaHash,
        VersaoSpec = schema?.VersaoSpec,
        NoEscopoOficial = schema?.NoEscopoOficial,
    };
}
