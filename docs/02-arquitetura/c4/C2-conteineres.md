# C2 — Contêineres

Níveis: [C1 — Contexto](C1-contexto.md) · [C3 — Componentes](C3-componentes.md) · [C4 — Código](C4-codigo.md)

```mermaid
flowchart TB
  lib["<b>Biblioteca de captura</b><br/><small>nos sistemas que chamam (CLIENT)<br/>e nas APIs que respondem (SERVER)</small>"]
  user(["<b>Analista, conformidade e operador</b>"])

  subgraph plat["Plataforma"]
    bo["<b>Back-office</b><br/><small>portal interno · login único<br/>menus MQD, PCM e Coletor</small>"]
    bff["<b>BFF</b><br/><small>perfis atendimento, configuracao<br/>e engenharia</small>"]
  end

  subgraph mqd["Validador MQD"]
    ing["<b>Ingestor</b><br/><small>.NET 10 · N instâncias<br/>autentica, valida o envelope, 202</small>"]
    log[("<b>Kafka</b><br/><small>tópicos do MQD no cluster da plataforma<br/>corpo bruto · 7 dias</small>")]
    val["<b>Worker de validação</b><br/><small>.NET 10 · N instâncias por partição<br/>régua, regras, máscara, lote</small>"]
    agg["<b>Avaliador</b><br/><small>.NET 10 · worker<br/>ciclo de vida, alertas, prévia do IQD</small>"]
    api["<b>API do Validador MQD</b><br/><small>.NET 10 · leitura, configuração,<br/>retorno oficial, reprocessamento</small>"]
    ch[("<b>ClickHouse (BYOC)</b><br/><small>banco mqd · resultados, erros, amostras,<br/>agregados, log de ingestão</small>")]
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
  user --> bo --> bff -->|"token de serviço ou mTLS<br/>OpenAPI 3.1"| api
  api --> ch
  api --> est
  api -->|"reprocessar e ler o corpo pelo offset"| log
  specs -.->|"Empacotadas na imagem"| val
```

<!-- svg: 02-arquitetura--c4--C2-conteineres--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C2-conteineres--1.svg)</sub>

| Contêiner | Por quê |
|---|---|
| Ingestor | O contrato é o endpoint, não o broker. Cada módulo tem o seu, e o corpo só existe no Validador MQD ([ADR-003](../../05-adr/ADR-003-ingestao.md)) |
| Kafka | Releitura para reprocessar. Cluster compartilhado da plataforma, com tópicos, ACL e retenção do MQD ([ADR-003](../../05-adr/ADR-003-ingestao.md)) |
| Worker de validação | Consome CPU e escala sozinho, por partição do log. Fica fora do caminho da chamada ([PR04](../../00-visao-geral/premissas.md#pr04)) |
| Avaliador | Roda por janela, não por evento. Separado para que um alerta lento não atrase a validação |
| API do Validador MQD | Só o BFF chama. Busca, corpo mascarado e bruto, indicadores, configuração, carga do retorno oficial e reprocessamento ([ADR-009](../../05-adr/ADR-009-api-para-o-back-office.md), [contrato](../../../openapi/validador-mqd.yaml)) |
| ClickHouse | Volume e agregados por hora. Gerenciado em BYOC, na conta de nuvem da instituição, com um banco por módulo ([ADR-004](../../05-adr/ADR-004-clickhouse-e-estado.md)) |
| MongoDB | Estado com transição atômica e histórico ([ADR-004](../../05-adr/ADR-004-clickhouse-e-estado.md)) |
| Redis | Idempotência e cota de amostras compartilhadas entre instâncias ([RN13](../../01-requisitos/regras-de-negocio.md#rn13), [RN43](../../01-requisitos/regras-de-negocio.md#rn43)) |

**Notas:**
- Na primeira versão, o worker de validação e o Avaliador podem ser um único processo com dois serviços em segundo plano.
- O Validador MQD não encaminha nada ao cliente oficial do MQD: o envio oficial continua no sistema atual ([PA11](../../01-requisitos/perguntas.md#pa11)).
- Kafka, ClickHouse e MongoDB foram confirmados ([PA05](../../01-requisitos/perguntas.md#pa05)). Ainda faltam, do time de infraestrutura, onde tudo roda em produção, os serviços de apoio, o provedor da conta BYOC e o Redis ([PA12](../../01-requisitos/perguntas.md#pa12)).
- No ambiente local, tudo sobe com docker compose: Redpanda ou Kafka KRaft, contêiner ClickHouse, MongoDB e Redis ([RNF11](../../01-requisitos/requisitos.md#rnf11)).
