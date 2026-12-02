using Mqd.Dominio.Indicadores;

namespace Mqd.Servico.Indicadores;

/// <summary>A prévia do IQD do mês: o recorte por família, o FC da saúde do cliente oficial e o IR, ainda sem tickets (spec 009).</summary>
public sealed class ServicoDeIndicadores(ILeituraDeIndicadores leitura, IClienteOficial cliente)
{
    public async Task<(PreviaDoIqd Previa, SaudeDoClienteOficial Saude)> Previa(int ano, int mes, DateTimeOffset agora, CancellationToken cancelamento)
    {
        var de = new DateTimeOffset(ano, mes, 1, 0, 0, 0, TimeSpan.Zero);
        var familias = await leitura.Agrupada(new CorteDosIndicadores(SoPrevia: true), "familia", de, de.AddMonths(1), cancelamento).ConfigureAwait(false);
        var saude = await cliente.Saude(ano, mes, agora, cancelamento).ConfigureAwait(false);
        return (PreviaDoIqd.Calcular(familias.Select(f => new FamiliaDoMes(f.Key, f.Value, null, saude.Fc))), saude);
    }
}
