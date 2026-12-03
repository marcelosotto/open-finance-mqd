using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mqd.Servico.Armazenamento;

/// <summary>A gravação de linhas em lote, um insert por tabela.</summary>
public interface IGravadorDeLinhas
{
    Task Inserir(string tabela, IReadOnlyCollection<JsonObject> linhas, CancellationToken cancelamento);
}

/// <summary>O ClickHouse pela interface HTTP, como no Coletor: valores sempre como parâmetros, nunca na SQL.</summary>
public sealed class ClienteClickHouse(HttpClient http, OpcoesDoMqd opcoes) : IGravadorDeLinhas
{
    public string Banco => opcoes.ClickHouse.Banco;

    public Task Executar(string sql, CancellationToken cancelamento) => Enviar(sql, null, null, cancelamento);

    /// <summary>Um comando com os parâmetros <c>{nome:Tipo}</c>, como o <c>DELETE</c> leve do reprocessamento.</summary>
    public Task Executar(string sql, IReadOnlyDictionary<string, string> parametros, CancellationToken cancelamento) => Enviar(sql, null, parametros, cancelamento);

    /// <summary>Um insert por tabela, em <c>JSONEachRow</c>.</summary>
    public async Task Inserir(string tabela, IReadOnlyCollection<JsonObject> linhas, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(linhas);
        if (linhas.Count == 0)
        {
            return;
        }

        var corpo = new StringBuilder();
        foreach (var linha in linhas)
        {
            corpo.Append(linha.ToJsonString()).Append('\n');
        }

        await Enviar($"INSERT INTO {Banco}.{tabela} FORMAT JSONEachRow", corpo.ToString(), null, cancelamento).ConfigureAwait(false);
    }

    /// <summary>Uma consulta em <c>FORMAT JSON</c>, com os parâmetros <c>{nome:Tipo}</c>.</summary>
    public async Task<IReadOnlyList<JsonObject>> Consultar(string sql, IReadOnlyDictionary<string, string> parametros, CancellationToken cancelamento)
    {
        var texto = await Enviar(sql + " FORMAT JSON", null, parametros, cancelamento).ConfigureAwait(false);
        var json = JsonNode.Parse(texto)!;
        return json["data"]!.AsArray().Select(l => l!.AsObject()).ToList();
    }

    private async Task<string> Enviar(string sql, string? dados, IReadOnlyDictionary<string, string>? parametros, CancellationToken cancelamento)
    {
        var url = opcoes.ClickHouse.Url ?? throw new InvalidOperationException("Mqd:ClickHouse:Url não configurada.");
        var query = new StringBuilder("?date_time_input_format=best_effort&output_format_json_quote_64bit_integers=0");
        if (dados is not null)
        {
            query.Append("&query=").Append(Uri.EscapeDataString(sql));
        }

        foreach (var (nome, valor) in parametros ?? new Dictionary<string, string>())
        {
            query.Append(CultureInfo.InvariantCulture, $"&param_{nome}=").Append(Uri.EscapeDataString(valor));
        }

        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(url, query.ToString()))
        {
            Content = new StringContent(dados ?? sql, Encoding.UTF8, new MediaTypeHeaderValue("text/plain")),
        };
        pedido.Headers.Add("X-ClickHouse-User", opcoes.ClickHouse.Usuario);
        pedido.Headers.Add("X-ClickHouse-Key", opcoes.ClickHouse.Senha);
        using var resposta = await http.SendAsync(pedido, cancelamento).ConfigureAwait(false);
        var texto = await resposta.Content.ReadAsStringAsync(cancelamento).ConfigureAwait(false);
        if (!resposta.IsSuccessStatusCode)
        {
            throw new ClickHouseException($"ClickHouse respondeu {(int)resposta.StatusCode}: {texto[..Math.Min(texto.Length, 500)]}");
        }

        return texto;
    }

    /// <summary>Texto de uma lista de valores para um parâmetro <c>Array(String)</c>.</summary>
    public static string Lista(IEnumerable<string> valores) =>
        "[" + string.Join(',', valores.Select(v => "'" + v.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal) + "'")) + "]";

    /// <summary>Lê um inteiro que pode vir como número ou texto.</summary>
    public static long Inteiro(JsonNode? no) => no?.GetValueKind() == JsonValueKind.String
        ? long.Parse(no.GetValue<string>(), CultureInfo.InvariantCulture)
        : no?.GetValue<long>() ?? 0;
}

public sealed class ClickHouseException(string mensagem) : Exception(mensagem);
