using Mqd.Ferramentas;
using Mqd.Ferramentas.Comandos;
using Mqd.Regua.Conversao;
using Mqd.Regua.Travamento;

return await Roteador.Executar(args, Console.Out).ConfigureAwait(false);

namespace Mqd.Ferramentas
{
    /// <summary>Despacha os comandos (specs/001-fundacao-e-regua/contracts/ferramentas.md).</summary>
    internal static class Roteador
    {
        public const string Ajuda = """
            Uso: dotnet run --project tools/Mqd.Ferramentas -- <comando> [opções]

              specs baixar        [--lock specs.lock.json] [--pasta .specs/<commit>] [--token <token>]
              specs verificar     [--lock specs.lock.json] [--pasta .specs/<commit>]
              regua gerar         [--lock specs.lock.json] [--pasta .specs/<commit>] [--saida <regua.json>]
              regua conferir      [--lock specs.lock.json] [--pasta .specs/<commit>] [--saida <regua.json>] [--avisos config/avisos-aceitos.json]
              cobertura conferir  --relatorios <glob> [--dominio 100] [--total 80] [--filtro-dominio "A.*;B.*"]
              anonimato varrer    [--termos <arquivo>] [--raiz .]
              paridade corpus     [--lock specs.lock.json] [--pasta .specs/<commit>] [--regua <regua.json>] [--saida tests/Paridade/corpus.json]
              paridade oficial    --url <cliente oficial> --relatorios <pasta> [--corpus tests/Paridade/corpus.json] [--saida tests/Paridade/resultado-do-oficial.json] [--cliente v.2.3.3] [--commit-do-cliente <sha>] [--espera 300]
            """;

        public static async Task<int> Executar(string[] args, TextWriter saida, HttpMessageHandler? handler = null)
        {
            var comando = string.Join(' ', args.Take(2));
            var opcoes = new Opcoes(args.Skip(2));
            try
            {
                return comando switch
                {
                    "specs baixar" => await BaixarSpecs.Executar(opcoes, saida, handler).ConfigureAwait(false),
                    "specs verificar" => await VerificarSpecs.Executar(opcoes, saida).ConfigureAwait(false),
                    "regua gerar" => await ComandosDaRegua.Gerar(opcoes, saida).ConfigureAwait(false),
                    "regua conferir" => await ComandosDaRegua.Conferir(opcoes, saida).ConfigureAwait(false),
                    "cobertura conferir" => await ConferirCobertura.Executar(opcoes, saida).ConfigureAwait(false),
                    "anonimato varrer" => await VarrerAnonimato.Executar(opcoes, saida).ConfigureAwait(false),
                    "paridade corpus" => await ComandosDaParidade.Corpus(opcoes, saida).ConfigureAwait(false),
                    "paridade oficial" => await ComandosDaParidade.Oficial(opcoes, saida, handler).ConfigureAwait(false),
                    _ => await MostrarAjuda(saida).ConfigureAwait(false),
                };
            }
            catch (Exception erro) when (erro is TravaInvalidaException or ConversaoInvalidaException or FileNotFoundException or DirectoryNotFoundException or InvalidDataException)
            {
                await saida.WriteLineAsync($"FALHA {erro.Message}").ConfigureAwait(false);
                return 1;
            }
        }

        private static async Task<int> MostrarAjuda(TextWriter saida)
        {
            await saida.WriteLineAsync(Ajuda).ConfigureAwait(false);
            return 2;
        }
    }
}
