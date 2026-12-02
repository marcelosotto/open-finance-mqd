namespace Mqd.Dominio.Ingestao;

/// <summary>
/// Taxa por produtor no recebimento (RN11, UC01 fluxo de sobrecarga): um balde de fichas por produtor, na instância. Cada
/// evento do lote custa uma ficha; sem fichas para o lote inteiro, nada é aceito e o produtor recebe o tempo de espera.
/// </summary>
public sealed class LimiteDeTaxa
{
    private readonly double _porSegundo;
    private readonly double _rajada;
    private readonly TimeProvider _tempo;
    private readonly Dictionary<string, (double Fichas, long Instante)> _baldes = new(StringComparer.Ordinal);
    private readonly Lock _trava = new();

    public LimiteDeTaxa(double eventosPorSegundo, double rajada, TimeProvider tempo)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(eventosPorSegundo);
        ArgumentOutOfRangeException.ThrowIfLessThan(rajada, eventosPorSegundo);
        ArgumentNullException.ThrowIfNull(tempo);
        _porSegundo = eventosPorSegundo;
        _rajada = rajada;
        _tempo = tempo;
    }

    /// <summary>Nulo quando o lote cabe na taxa (e as fichas são gastas); senão, quanto esperar, em segundos inteiros.</summary>
    public int? Consumir(string produtor, int eventos)
    {
        ArgumentNullException.ThrowIfNull(produtor);
        ArgumentOutOfRangeException.ThrowIfNegative(eventos);
        lock (_trava)
        {
            var agora = _tempo.GetTimestamp();
            var (fichas, antes) = _baldes.TryGetValue(produtor, out var balde) ? balde : (_rajada, agora);
            fichas = Math.Min(_rajada, fichas + (_tempo.GetElapsedTime(antes, agora).TotalSeconds * _porSegundo));

            // Um lote maior que a rajada passa com o balde cheio, para nunca ficar preso.
            var custo = Math.Min(eventos, _rajada);
            if (custo <= fichas)
            {
                _baldes[produtor] = (fichas - custo, agora);
                return null;
            }

            _baldes[produtor] = (fichas, agora);
            return Math.Max(1, (int)Math.Ceiling((custo - fichas) / _porSegundo));
        }
    }
}
