using System.Globalization;
using System.Text.Json.Nodes;
using Mqd.Dominio.Alertas;
using Mqd.Dominio.Configuracao;
using Mqd.Dominio.Validacao;
using Mqd.Servico.Estado;

namespace Mqd.Servico.Configuracao;

/// <summary>Cada seção da configuração em JSON, como o contrato a lê e troca (research R1 da spec 007).</summary>
public static class FormatoDaConfiguracao
{
    /// <summary>Os valores da implantação, de onde parte a configuração editável.</summary>
    public static Dominio.Configuracao.Configuracao DaImplantacao(OpcoesDoMqd opcoes)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        var indicadores = opcoes.Indicadores;
        return new(
            new ConfiguracaoDoSemaforo(indicadores.Verde, indicadores.Amarelo, indicadores.CoberturaMinima, indicadores.ValidadasMinimas),
            new ConfiguracaoDosGatilhos(indicadores.LimiarDoA3, (int)opcoes.Alertas.AtrasoMaximo.TotalMinutes, (int)indicadores.JanelaSemOcorrencia.TotalHours, indicadores.ValidadasParaResolver),
            opcoes.Alertas.Niveis.ToDictionary(n => Enum.Parse<Gatilho>(n.Key), n => TextosDoEstado.Ler<Nivel>(n.Value)),
            [],
            opcoes.AmostrasPorErro,
            [.. ConfiguracaoDaMascara.Padrao.Atributos.Order(StringComparer.Ordinal)],
            new ConfiguracaoDosLimites(opcoes.LimiteDoCorpoEmBytes, opcoes.InteracoesPorErro),
            new ConfiguracaoDaRetencao(opcoes.Kafka.RetencaoEmDias, opcoes.ClickHouse.RetencaoDasAmostrasEmDias, opcoes.ClickHouse.RetencaoDoLogDeIngestaoEmDias, opcoes.ClickHouse.RetencaoEmDias));
    }

    public static JsonObject Escrever(string secao, Dominio.Configuracao.Configuracao configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        return secao switch
        {
            Secoes.Semaforo => new JsonObject
            {
                ["verde"] = configuracao.Semaforo.Verde,
                ["amarelo"] = configuracao.Semaforo.Amarelo,
                ["coberturaMinima"] = configuracao.Semaforo.CoberturaMinima,
                ["validadasMinimas"] = configuracao.Semaforo.ValidadasMinimas,
            },
            Secoes.Gatilhos => new JsonObject
            {
                ["limiarDoA3"] = configuracao.Gatilhos.LimiarDoA3,
                ["atrasoMaximoMinutos"] = configuracao.Gatilhos.AtrasoMaximoMinutos,
                ["janelaSemOcorrenciaHoras"] = configuracao.Gatilhos.JanelaSemOcorrenciaHoras,
                ["validadasParaResolver"] = configuracao.Gatilhos.ValidadasParaResolver,
            },
            Secoes.Destinos => new JsonObject
            {
                ["niveis"] = new JsonObject(Enum.GetValues<Gatilho>().Select(g => KeyValuePair.Create(g.ToString(), (JsonNode?)TextosDoEstado.De(configuracao.Politica().NivelDe(g))))),
            },
            Secoes.Amostragem => new JsonObject
            {
                ["regras"] = new JsonArray([.. configuracao.Amostragem.Select(r => (JsonNode)new JsonObject
                {
                    ["role"] = Codigos.De(r.Role),
                    ["frequencyClass"] = r.FrequencyClass,
                    ["percentual"] = r.Percentual,
                })]),
                ["amostrasPorErro"] = configuracao.AmostrasPorErro,
            },
            Secoes.Mascara => new JsonObject { ["atributos"] = new JsonArray([.. configuracao.Mascara.Select(a => (JsonNode)a)]) },
            Secoes.Limites => new JsonObject
            {
                ["limiteDoCorpoEmBytes"] = configuracao.Limites.LimiteDoCorpoEmBytes,
                ["interacoesPorErro"] = configuracao.Limites.InteracoesPorErro,
            },
            Secoes.Retencao => new JsonObject
            {
                ["corpoNoLogDias"] = configuracao.Retencao.CorpoNoLogDias,
                ["amostrasDias"] = configuracao.Retencao.AmostrasDias,
                ["logDeIngestaoDias"] = configuracao.Retencao.LogDeIngestaoDias,
                ["resultadosDias"] = configuracao.Retencao.ResultadosDias,
            },
            _ => throw new ArgumentException($"Seção desconhecida: {secao}", nameof(secao)),
        };
    }

    /// <summary>
    /// A configuração com a seção trocada pelo JSON, ou os campos com formato errado ou fora das regras (RN81). A seção
    /// é trocada inteira: um campo ausente é erro.
    /// </summary>
    public static (Dominio.Configuracao.Configuracao? Nova, IReadOnlyList<ErroDeCampo> Erros) Ler(string secao, JsonObject corpo, Dominio.Configuracao.Configuracao atual)
    {
        ArgumentNullException.ThrowIfNull(corpo);
        ArgumentNullException.ThrowIfNull(atual);
        var erros = new List<ErroDeCampo>();
        // Relido do texto: um nó montado em memória (JsonValue de int) não converte para long nem decimal.
        var leitor = new Leitor(JsonNode.Parse(corpo.ToJsonString())!.AsObject(), erros);
        var nova = secao switch
        {
            Secoes.Semaforo => atual with
            {
                Semaforo = new(leitor.Numero("verde"), leitor.Numero("amarelo"), leitor.Numero("coberturaMinima"), leitor.Inteiro("validadasMinimas")),
            },
            Secoes.Gatilhos => atual with
            {
                Gatilhos = new(leitor.Numero("limiarDoA3"), (int)leitor.Inteiro("atrasoMaximoMinutos"), (int)leitor.Inteiro("janelaSemOcorrenciaHoras"), leitor.Inteiro("validadasParaResolver")),
            },
            Secoes.Destinos => atual with { Niveis = leitor.Niveis("niveis") },
            Secoes.Amostragem => atual with { Amostragem = leitor.Regras("regras"), AmostrasPorErro = (int)leitor.Inteiro("amostrasPorErro") },
            Secoes.Mascara => atual with { Mascara = leitor.Textos("atributos") },
            Secoes.Limites => atual with { Limites = new(leitor.Inteiro("limiteDoCorpoEmBytes"), (int)leitor.Inteiro("interacoesPorErro")) },
            _ => throw new ArgumentException($"Seção que não se edita: {secao}", nameof(secao)),
        };
        if (erros.Count == 0)
        {
            erros.AddRange(nova.Conferir());
        }

        return erros.Count == 0 ? (nova, erros) : (null, erros);
    }

    private sealed class Leitor(JsonObject corpo, List<ErroDeCampo> erros)
    {
        public double Numero(string campo)
        {
            if (corpo[campo] is JsonValue valor && valor.TryGetValue<double>(out var numero))
            {
                return numero;
            }

            erros.Add(new ErroDeCampo(campo, "Número."));
            return 0;
        }

        public long Inteiro(string campo)
        {
            if (corpo[campo] is JsonValue valor && valor.TryGetValue<long>(out var numero))
            {
                return numero;
            }

            if (corpo[campo] is JsonValue decimalValor && decimalValor.TryGetValue<double>(out var real) && real == Math.Floor(real) && real is >= int.MinValue and <= int.MaxValue)
            {
                return (long)real;
            }

            erros.Add(new ErroDeCampo(campo, "Número inteiro."));
            return 0;
        }

        public Dictionary<Gatilho, Nivel> Niveis(string campo)
        {
            var niveis = new Dictionary<Gatilho, Nivel>();
            if (corpo[campo] is not JsonObject objeto)
            {
                erros.Add(new ErroDeCampo(campo, "Objeto de gatilho para nível."));
                return niveis;
            }

            foreach (var (gatilho, valor) in objeto)
            {
                var nivelTexto = valor is JsonValue v && v.TryGetValue<string>(out var t) ? t : null;
                if (!Enum.TryParse<Gatilho>(gatilho, out var g) || !Enum.IsDefined(g) || nivelTexto is not ("informativo" or "amarelo" or "vermelho"))
                {
                    erros.Add(new ErroDeCampo($"{campo}.{gatilho}", "Gatilho de A1 a A5 com informativo, amarelo ou vermelho."));
                    continue;
                }

                niveis[g] = TextosDoEstado.Ler<Nivel>(nivelTexto);
            }

            return niveis;
        }

        public List<RegraDeAmostragem> Regras(string campo)
        {
            if (corpo[campo] is not JsonArray lista)
            {
                erros.Add(new ErroDeCampo(campo, "Lista de regras."));
                return [];
            }

            var regras = new List<RegraDeAmostragem>();
            for (var i = 0; i < lista.Count; i++)
            {
                var item = lista[i] as JsonObject;
                var role = item?["role"] is JsonValue r && r.TryGetValue<string>(out var papel) ? papel : null;
                var classe = item?["frequencyClass"] is JsonValue c && c.TryGetValue<string>(out var texto) ? texto : null;
                var percentual = item?["percentual"] is JsonValue p && p.TryGetValue<decimal>(out var numero) ? numero : (decimal?)null;
                if (role is not ("CLIENT" or "SERVER") || percentual is null || (item!["frequencyClass"] is not null && classe is null))
                {
                    erros.Add(new ErroDeCampo(string.Create(CultureInfo.InvariantCulture, $"{campo}[{i}]"), "role CLIENT ou SERVER, frequencyClass opcional e percentual."));
                    continue;
                }

                regras.Add(new RegraDeAmostragem(Codigos.RoleDe(role), classe, percentual.Value));
            }

            return regras;
        }

        public IReadOnlyList<string> Textos(string campo)
        {
            if (corpo[campo] is JsonArray lista && lista.All(i => i is JsonValue v && v.TryGetValue<string>(out _)))
            {
                return [.. lista.Select(i => i!.GetValue<string>()).Distinct(StringComparer.Ordinal)];
            }

            erros.Add(new ErroDeCampo(campo, "Lista de nomes de atributo."));
            return [];
        }
    }
}
