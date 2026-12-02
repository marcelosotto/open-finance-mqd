using System.Text.Json;

namespace Mqd.Dominio.Ingestao;

/// <summary>
/// Lê só o <c>eventId</c> do primeiro nível de uma mensagem do log, sem montar o documento (RN13): o worker deduplica
/// antes de pagar a validação.
/// </summary>
public static class IdDoEvento
{
    public static string? Ler(ReadOnlySpan<byte> mensagem)
    {
        var leitor = new Utf8JsonReader(mensagem);
        try
        {
            leitor.Read();
            if (leitor.TokenType != JsonTokenType.StartObject)
            {
                return null;
            }

            while (true)
            {
                leitor.Read();
                if (leitor.TokenType != JsonTokenType.PropertyName)
                {
                    return null;
                }

                var ehOId = leitor.ValueTextEquals("eventId"u8);
                leitor.Read();
                if (ehOId)
                {
                    return leitor.TokenType == JsonTokenType.String ? leitor.GetString() : null;
                }

                leitor.Skip();
            }
        }
        catch (JsonException)
        {
            // Uma mensagem vazia ou truncada não tem id; o processador a conta como malformada.
        }

        return null;
    }
}
