namespace Mqd.Servico;

/// <summary>A seção <c>Mqd</c> da configuração.</summary>
public sealed class OpcoesDoMqd
{
    public const string Secao = "Mqd";

    /// <summary>Papéis do processo, separados por vírgula: <c>ingestor</c>, <c>worker</c> e <c>api</c>.</summary>
    public string Papeis { get; set; } = "ingestor,worker,api";

    /// <summary>Token de serviço do BFF e da biblioteca de captura (RN82). No local, o token fixo de teste.</summary>
    public string TokenDeServico { get; set; } = "";

    /// <summary>
    /// Chave de implantação da gravação de pseudônimos (RN17, RN18): desligada por padrão, ligada no local.
    /// Não é mudada pela configuração do back-office.
    /// </summary>
    public bool GravarPseudonimos { get; set; }

    public long LimiteDoCorpoEmBytes { get; set; } = Validacao.ConfiguracaoDaValidacao.DoisMegabytes;

    public OpcoesDoKafka Kafka { get; set; } = new();

    public OpcoesDoClickHouse ClickHouse { get; set; } = new();

    public OpcoesDoWorker Worker { get; set; } = new();

    public OpcoesDoRedis Redis { get; set; } = new();

    public OpcoesDoIngestor Ingestor { get; set; } = new();

    /// <summary>Amostras por erro e hora (RN43: de 1 a 10, padrão 5) e interações por erro e hora (RN29: 50).</summary>
    public int AmostrasPorErro { get; set; } = Dominio.Amostras.ConfiguracaoDasAmostras.PadraoPorErro;

    public int InteracoesPorErro { get; set; } = Dominio.Amostras.ConfiguracaoDasAmostras.PadraoDeInteracoes;

    public bool Tem(string papel) =>
        Papeis.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Contains(papel, StringComparer.OrdinalIgnoreCase);
}

/// <summary>Os tópicos do MQD no log (ADR-003).</summary>
public sealed class OpcoesDoKafka
{
    public string Servidores { get; set; } = "";

    public string TopicoDeRespostas { get; set; } = "mqd.resposta.capturada";

    public string TopicoDePaginacoes { get; set; } = "mqd.paginacao.concluida";

    public string Grupo { get; set; } = "mqd-validacao";

    /// <summary>Os registros do log de ingestão, só com metadados (RN44: 30 dias).</summary>
    public string TopicoDoLogDeIngestao { get; set; } = "mqd.log-ingestao";

    public int RetencaoDoLogDeIngestaoEmDias { get; set; } = 30;

    /// <summary>Cria os tópicos na subida, se não existirem. No ambiente local; em produção, a infraestrutura cria.</summary>
    public bool CriarTopicos { get; set; } = true;

    public int Particoes { get; set; } = 3;

    /// <summary>Retenção do corpo bruto no log: 7 dias, pendente do jurídico (RN44).</summary>
    public int RetencaoEmDias { get; set; } = 7;

    /// <summary>Tamanho máximo de uma mensagem: um evento com corpo de até 4 MB, o teto da biblioteca.</summary>
    public int MaxBytesDaMensagem { get; set; } = 5 * 1024 * 1024;

    /// <summary>Quanto o ingestor espera a confirmação do log antes de responder 503.</summary>
    public int TempoDeEntregaMs { get; set; } = 10_000;

    public string Topico(string eventType) =>
        eventType == Dominio.Ingestao.TiposDeEvento.RespostaCapturada ? TopicoDeRespostas : TopicoDePaginacoes;
}

/// <summary>O banco do MQD no ClickHouse (ADR-004).</summary>
public sealed class OpcoesDoClickHouse
{
    public Uri? Url { get; set; }

    public string Usuario { get; set; } = "default";

    public string Senha { get; set; } = "";

    public string Banco { get; set; } = "mqd";

    /// <summary>Retenção de resultados e erros: 90 dias (RN44).</summary>
    public int RetencaoEmDias { get; set; } = 90;

    /// <summary>Retenção das amostras mascaradas: 7 dias, pendente do jurídico (RN44, PA04).</summary>
    public int RetencaoDasAmostrasEmDias { get; set; } = 7;

    /// <summary>Retenção do log de ingestão: 30 dias (RN44).</summary>
    public int RetencaoDoLogDeIngestaoEmDias { get; set; } = 30;
}

/// <summary>Lote do worker de validação.</summary>
public sealed class OpcoesDoWorker
{
    public int TamanhoDoLote { get; set; } = 500;

    public TimeSpan EsperaMaxima { get; set; } = TimeSpan.FromSeconds(1);

    public TimeSpan EsperaDepoisDeFalha { get; set; } = TimeSpan.FromSeconds(5);
}

/// <summary>O Redis da idempotência e da cota de amostras (ADR-004). Sem conexão, o estado fica na memória da instância.</summary>
public sealed class OpcoesDoRedis
{
    public string Conexao { get; set; } = "";

    public string Prefixo { get; set; } = "mqd:";
}

/// <summary>Os produtores do ingestor e a taxa de cada um (RN11, UC01).</summary>
public sealed class OpcoesDoIngestor
{
    public const string ProdutorPadrao = "biblioteca-de-captura";

    public double EventosPorSegundo { get; set; } = 10_000;

    public double Rajada { get; set; } = 20_000;

    /// <summary>Nome → token. Vazio: o <c>TokenDeServico</c> vale como o produtor <c>biblioteca-de-captura</c>.</summary>
    public Dictionary<string, string> Produtores { get; set; } = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, string> ProdutoresOuPadrao(string tokenDeServico) =>
        Produtores.Count > 0 ? Produtores : new Dictionary<string, string>(StringComparer.Ordinal) { [ProdutorPadrao] = tokenDeServico };
}
