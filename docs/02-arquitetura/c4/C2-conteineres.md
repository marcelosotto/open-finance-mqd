# C2 — Contêineres

Níveis: [C1 — Contexto](C1-contexto.md) · [C3 — Componentes](C3-componentes.md) · [C4 — Código](C4-codigo.md)

```mermaid
flowchart TB
  col["<b>Coletor</b>"]
  user(["<b>Analista, conformidade e operador</b>"])

  subgraph plat["Plataforma (compartilhado com o PCM)"]
    ing["<b>API de ingestão</b><br/><small>.NET 10 · N instâncias<br/>autentica, valida o envelope, 202</small>"]
    log[("<b>Log durável</b><br/><small>Kafka ou RabbitMQ Streams<br/>retenção curta, corpo bruto</small>")]
    painel["<b>Painel da plataforma</b><br/><small>aba Qualidade</small>"]
  end

  subgraph mqd["MQD"]
    val["<b>Validador</b><br/><small>.NET 10 · worker · N instâncias por partição<br/>régua, regras, máscara, lote</small>"]
    agg["<b>Avaliador</b><br/><small>.NET 10 · worker<br/>ciclo de vida, alertas, prévia do IQD</small>"]
    api["<b>API do MQD</b><br/><small>.NET 10 · leitura, configuração,<br/>retorno oficial, reprocessamento</small>"]
    ch[("<b>ClickHouse</b><br/><small>resultados, erros, amostras,<br/>agregados por hora</small>")]
    est[("<b>Banco de estado</b><br/><small>régua ativa, configuração, alertas,<br/>retorno oficial, histórico</small>")]
    red[("<b>Redis</b><br/><small>idempotência, cotas de amostra</small>")]
  end

  specs["<b>open-finance-specs</b>"]
  cli["<b>Cliente oficial</b>"]
  alerta["<b>Canal de alertas</b>"]

  col -->|"HTTP/2 ou gRPC"| ing --> log
  log -->|"grupo mqd"| val
  val -->|"lotes grandes"| ch
  val --> red
  val -.->|"régua ativa"| est
  agg --> ch
  agg --> est
  agg --> alerta
  agg -.->|"métricas de saúde"| cli
  user --> painel --> api
  api --> ch
  api --> est
  api -->|"reprocessar: ler do offset"| log
  specs -.->|"Empacotadas na imagem"| val
```

| Contêiner | Por quê |
|---|---|
| API de ingestão | O contrato é o endpoint, não o broker ([ADR-003](../../05-adr/ADR-003-ingestao.md)). Proposta: compartilhada com o PCM |
| Log durável | Releitura para reprocessar e mais de um consumidor ([ADR-003](../../05-adr/ADR-003-ingestao.md)) |
| Validador | Consome CPU e escala sozinho, por partição do log. Fica fora do caminho da chamada ([PR04](../../00-visao-geral/premissas.md#pr04)) |
| Avaliador | Roda por janela, não por evento. Separado para que um alerta lento não atrase a validação |
| API do MQD | Leitura para o painel, configuração, carga do retorno oficial e pedido de reprocessamento |
| ClickHouse | Volume e agregados por hora ([ADR-004](../../05-adr/ADR-004-clickhouse-e-estado.md)) |
| Banco de estado | Estado com transição atômica e histórico ([ADR-004](../../05-adr/ADR-004-clickhouse-e-estado.md)) |
| Redis | Idempotência e cota de amostras compartilhadas entre instâncias ([RN13](../../01-requisitos/regras-de-negocio.md#rn13), [RN43](../../01-requisitos/regras-de-negocio.md#rn43)) |

Na primeira versão, o Validador e o Avaliador podem ser um único processo com dois serviços em segundo plano. A escolha do broker e do banco de estado depende de [PA05](../../01-requisitos/perguntas.md#pa05), e a do painel de [PA09](../../01-requisitos/perguntas.md#pa09).
