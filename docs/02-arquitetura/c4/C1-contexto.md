# C1 — Contexto

Níveis: [C2 — Contêineres](C2-conteineres.md) · [C3 — Componentes](C3-componentes.md) · [C4 — Código](C4-codigo.md)

Mostra quem usa o MQD e com o que ele fala.

```mermaid
flowchart TB
  ana(["<b>Analista e engenharia</b><br/><small>Acompanham e investigam</small>"])
  conf(["<b>Conformidade</b><br/><small>Prévia do IQD, retorno oficial</small>"])
  op(["<b>Operador</b><br/><small>Régua, configuração, reprocessamento</small>"])

  mqd["<b>Validador MQD</b><br/><small>Valida com a régua do MQD oficial e antecipa o IQD</small>"]

  col["<b>Biblioteca de captura (Coletor)</b><br/><small>Mede nos dois papéis: CLIENT e SERVER</small>"]
  pcm["<b>Validador PCM</b><br/><small>Métricas de desempenho do mesmo tráfego</small>"]
  bo["<b>Back-office da plataforma</b><br/><small>Menu MQD</small>"]
  specs["<b>open-finance-specs</b><br/><small>Specs oficiais fixadas por commit</small>"]
  cli["<b>Cliente oficial do MQD</b><br/><small>Roda na instituição e reporta ao servidor central</small>"]
  central["<b>Servidor central do MQD</b><br/><small>Estrutura de Governança: tickets e IQD</small>"]
  alerta["<b>Chat do time e ferramenta de incidentes</b>"]
  obs["<b>Observabilidade</b><br/><small>OTLP</small>"]

  col -->|"GET 2XX com corpo, no ingestor do Validador MQD"| mqd
  col -.->|"Só metadados, no ingestor do Validador PCM"| pcm
  specs -->|"Régua"| mqd
  cli -.->|"Métricas Prometheus (FC), se houver"| mqd
  cli -->|"Relatórios"| central
  central -.->|"Tickets e IQD, por arquivo"| conf
  conf --> bo
  ana --> bo
  op --> bo
  bo --> mqd
  mqd --> alerta
  mqd --> obs
```

<!-- svg: 02-arquitetura--c4--C1-contexto--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C1-contexto--1.svg)</sub>

| Relação | Observação |
|---|---|
| Biblioteca de captura → Validador MQD | Contrato em [contrato de entrada](../../01-requisitos/contrato-de-entrada.md), pendente de alinhamento com o Coletor. Ingestor próprio ([ADR-003](../../05-adr/ADR-003-ingestao.md)) |
| Cliente oficial → Validador MQD | Só leitura das métricas (Prometheus), quando disponíveis. O Validador MQD não encaminha nada ao cliente oficial ([PA11](../../01-requisitos/perguntas.md#pa11)) |
| Servidor central → Conformidade → Validador MQD | Sem integração: proposta de carga manual do arquivo no back-office ([RN70](../../01-requisitos/regras-de-negocio.md#rn70), [PA02](../../01-requisitos/perguntas.md#pa02)) |
| Validador MQD → servidor central | **Não existe.** O envio oficial continua no sistema atual ([PR01](../../00-visao-geral/premissas.md#pr01)) |

A medição roda em produção, com dado real. Em homologação e no ambiente local (docker compose), o Simulador faz o papel das outras instituições e injeta defeitos de dados. É assim que se prova, de ponta a ponta, que o Validador MQD encontra o defeito que foi injetado.
