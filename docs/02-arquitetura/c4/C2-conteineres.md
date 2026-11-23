# C2 — Contêineres

Níveis: [C1 — Contexto](C1-contexto.md) · [C3 — Componentes](C3-componentes.md) · [C4 — Código](C4-codigo.md)

```mermaid
flowchart TB
  lib["<b>Biblioteca de captura</b><br/><small>nos sistemas que chamam (CLIENT)<br/>e nas APIs que respondem (SERVER)</small>"]
  user(["<b>Analista, conformidade e operador</b>"])

  subgraph plat["Plataforma"]
    bo["<b>Back-office</b><br/><small>login único · menus MQD, PCM e Coletor</small>"]
  end

  subgraph mqd["Validador MQD"]
    ing["<b>Ingestor</b><br/><small>.NET 10 · N instâncias<br/>autentica, valida o envelope, 202</small>"]
    log[("<b>Kafka</b><br/><small>corpo bruto · 7 dias<br/>RabbitMQ Streams como alternativa</small>")]
    val["<b>Worker de validação</b><br/><small>.NET 10 · N instâncias por partição<br/>régua, regras, máscara, lote</small>"]
    agg["<b>Avaliador</b><br/><small>.NET 10 · worker<br/>ciclo de vida, alertas, prévia do IQD</small>"]
    api["<b>API do Validador MQD</b><br/><small>.NET 10 · leitura, configuração,<br/>retorno oficial, reprocessamento</small>"]
    ch[("<b>ClickHouse</b><br/><small>resultados, erros, amostras,<br/>agregados, log de ingestão</small>")]
    est[("<b>MongoDB</b><br/><small>régua ativa, configuração, alertas,<br/>retorno oficial, histórico</small>")]
    red[("<b>Redis</b><br/><small>idempotência, cotas de amostra</small>")]
  end

  pcm["<b>Validador PCM</b><br/><small>ingestor próprio, só metadados</small>"]
  specs["<b>open-finance-specs</b>"]
  cli["<b>Cliente oficial do MQD</b>"]
  chat["<b>Chat do time</b>"]
  inc["<b>Ferramenta de incidentes</b>"]

  lib -->|"HTTP · JSON gzip em lote<br/>GET 2XX com corpo"| ing --> log
  lib -.->|"só metadados"| pcm
  ing -->|"metadados do lote"| ch
  log -->|"grupo mqd-validacao"| val
  val -->|"lotes grandes"| ch
  val --> red
  val -.->|"régua ativa"| est
  agg --> ch
  agg --> est
  agg -->|"amarelo e vermelho"| chat
  agg -->|"vermelho"| inc
  agg -.->|"lê métricas (Prometheus), se houver"| cli
  user --> bo -->|"menu MQD"| api
  api --> ch
  api --> est
  api -->|"reprocessar: ler do offset"| log
  specs -.->|"Empacotadas na imagem"| val
```

| Contêiner | Por quê |
|---|---|
| Ingestor | O contrato é o endpoint, não o broker. Cada módulo tem o seu, e o corpo só existe no Validador MQD ([ADR-003](../../05-adr/ADR-003-ingestao.md)) |
| Kafka | Releitura para reprocessar ([ADR-003](../../05-adr/ADR-003-ingestao.md)) |
| Worker de validação | Consome CPU e escala sozinho, por partição do log. Fica fora do caminho da chamada ([PR04](../../00-visao-geral/premissas.md#pr04)) |
| Avaliador | Roda por janela, não por evento. Separado para que um alerta lento não atrase a validação |
| API do Validador MQD | Leitura para o menu MQD do back-office, configuração, carga do retorno oficial e pedido de reprocessamento |
| ClickHouse | Volume e agregados por hora ([ADR-004](../../05-adr/ADR-004-clickhouse-e-estado.md)) |
| MongoDB | Estado com transição atômica e histórico ([ADR-004](../../05-adr/ADR-004-clickhouse-e-estado.md)) |
| Redis | Idempotência e cota de amostras compartilhadas entre instâncias ([RN13](../../01-requisitos/regras-de-negocio.md#rn13), [RN43](../../01-requisitos/regras-de-negocio.md#rn43)) |

**Notas:**
- Na primeira versão, o worker de validação e o Avaliador podem ser um único processo com dois serviços em segundo plano.
- O Validador MQD não encaminha nada ao cliente oficial do MQD: o envio oficial continua no sistema atual ([PA11](../../01-requisitos/perguntas.md#pa11)).
- Os produtos (Kafka, ClickHouse e MongoDB) aguardam a confirmação do time de infraestrutura ([PA05](../../01-requisitos/perguntas.md#pa05)). Todos sobem localmente com docker compose ([RNF11](../../01-requisitos/requisitos.md#rnf11)).
