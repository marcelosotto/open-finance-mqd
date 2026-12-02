# 05 — Retorno oficial e conciliação

```mermaid
sequenceDiagram
  actor S as Conformidade
  participant A as API do MQD
  participant E as Banco de estado
  participant CH as ClickHouse

  Note over S: Tickets toda semana (de sábado a sábado)<br/>IQD a partir do dia 15, sobre o mês anterior
  S->>A: Envia o arquivo (tickets ou IQD)
  A->>A: Confere o formato
  alt Formato desconhecido
    A-->>S: Recusado, nada gravado
  else Conhecido
    A->>E: Guarda o arquivo original (imutável)
    alt Tickets
      A->>E: Liga cada ticket ao erro interno (endpoint × campo × tipo)
      A->>A: Recalcula o IR da prévia
    else IQD do mês
      A->>CH: Prévia do mês (IC por família, IA)
      A->>A: Compara IC, IQF e IQD por família
      A->>E: Grava a conciliação
      opt Diferença de IC acima de 1 ponto
        A->>E: Abre item de calibragem da régua
      end
      opt Ticket sem erro interno
        A->>E: Abre item de investigação
      end
    end
    A-->>S: Resumo do registro
  end
```

<!-- svg: 03-design--sequencia--05-conciliacao--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/03-design--sequencia--05-conciliacao--1.svg)</sub>

Regras: [RN70](../../01-requisitos/regras-de-negocio.md#rn70) a [RN72](../../01-requisitos/regras-de-negocio.md#rn72). O formato do arquivo depende de [PA02](../../01-requisitos/perguntas.md#pa02).
