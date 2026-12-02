# 02 — Regras entre páginas

```mermaid
sequenceDiagram
  participant C as Biblioteca de captura
  participant L as Kafka (via ingestor)
  participant V as Worker de validação
  participant CH as ClickHouse

  loop Cada página
    C->>L: resposta.capturada (página n, trace pn)
    L->>V: Valida a página como em 01
  end
  alt Paginação abortada
    Note over C: Não envia paginacao.concluida
  else Chegou ao fim (sem links.next)
    C->>L: paginacao.concluida (resumo de cada página)
    L->>V: Evento de paginação
    V->>V: Total dos registros × meta.totalRecords
    V->>V: transactionId repetido entre páginas
    opt Há erro
      V->>CH: Erros business no trace da primeira página
    end
  end
```

<!-- svg: 03-design--sequencia--02-regras-entre-paginas--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/03-design--sequencia--02-regras-entre-paginas--1.svg)</sub>

O resumo leva só a contagem e os `transactionId`, não os corpos. As páginas já foram validadas uma a uma ([RN35](../../01-requisitos/regras-de-negocio.md#rn35) a [RN37](../../01-requisitos/regras-de-negocio.md#rn37)).
