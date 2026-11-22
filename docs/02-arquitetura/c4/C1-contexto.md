# C1 — Contexto

Níveis: [C2 — Contêineres](C2-conteineres.md) · [C3 — Componentes](C3-componentes.md) · [C4 — Código](C4-codigo.md)

Mostra quem usa o MQD e com o que ele fala.

```mermaid
flowchart TB
  ana(["<b>Analista e engenharia</b><br/><small>Acompanham e investigam</small>"])
  conf(["<b>Conformidade</b><br/><small>Prévia do IQD, retorno oficial</small>"])
  op(["<b>Operador</b><br/><small>Régua, configuração, reprocessamento</small>"])

  mqd["<b>MQD</b><br/><small>Valida com a régua do MQD oficial e antecipa o IQD</small>"]

  col["<b>Coletor</b><br/><small>Captura o tráfego Open Finance nos dois papéis</small>"]
  pcm["<b>PCM</b><br/><small>Métricas de desempenho do mesmo tráfego</small>"]
  specs["<b>open-finance-specs</b><br/><small>Specs oficiais fixadas por commit</small>"]
  cli["<b>Cliente oficial do MQD</b><br/><small>Roda na instituição e reporta ao servidor central</small>"]
  central["<b>Servidor central do MQD</b><br/><small>Estrutura de Governança: tickets e IQD</small>"]
  alerta["<b>Canal de alertas</b>"]
  obs["<b>Observabilidade</b><br/><small>OTLP</small>"]

  col -->|"Eventos pela API de ingestão"| mqd
  col -.->|"Mesmo tráfego"| pcm
  specs -->|"Régua"| mqd
  cli -.->|"Métricas de saúde (FC)"| mqd
  cli -->|"Relatórios"| central
  central -.->|"Tickets e IQD, por arquivo"| conf
  conf --> mqd
  ana --> mqd
  op --> mqd
  mqd --> alerta
  mqd --> obs
```

| Relação | Observação |
|---|---|
| Coletor → MQD | Contrato em [contrato de entrada](../../01-requisitos/contrato-de-entrada.md), pendente de alinhamento |
| Cliente oficial → MQD | Só leitura das métricas de saúde, se for possível ([PA11](../../01-requisitos/perguntas.md#pa11)) |
| Servidor central → Conformidade → MQD | Sem integração: o retorno oficial é registrado à mão ([RN70](../../01-requisitos/regras-de-negocio.md#rn70)) |
| MQD → servidor central | **Não existe.** Quem reporta é o cliente oficial ([PR01](../../00-visao-geral/premissas.md#pr01)) |

Em homologação, o Coletor fala com o simulador, que faz o papel das outras instituições e injeta defeitos de dados. É assim que se prova, de ponta a ponta, que o MQD encontra o defeito que foi injetado.
