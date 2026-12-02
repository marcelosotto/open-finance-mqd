# 03 — Troca de régua e reprocessamento

```mermaid
sequenceDiagram
  actor O as Operador
  participant A as API do MQD
  participant E as Banco de estado
  participant V as Validador
  participant L as Log
  participant CH as ClickHouse

  O->>A: Gerar régua do commit novo
  A->>A: Converte as specs, calcula os hashes e os avisos
  A->>E: Grava a régua (inativa)
  A-->>O: Diferenças com a régua ativa e avisos
  alt Aviso fora da lista aceita
    A-->>O: Ativação bloqueada
  else Sem aviso novo
    opt Testar antes de ativar
      O->>A: Reprocessar ontem com a régua nova (comparação)
      A->>V: Inicia o reprocessamento (grupo próprio, offset da data)
      V->>L: Relê o período
      V->>CH: Grava com o hash novo, marcado como comparação
      A-->>O: IC antes e depois, por endpoint
    end
    O->>A: Ativar
    A->>E: Régua ativa = nova (histórico)
    E-->>V: Recarrega a régua (até 1 min)
    Note over V: Os eventos novos já usam o hash novo
    opt Corrigir o passado
      O->>A: Reprocessar o período (dentro da retenção)
      A->>V: Reprocessamento
      V->>L: Relê
      V->>CH: Resultados novos, e os antigos marcados como substituídos
    end
  end
```

<!-- svg: 03-design--sequencia--03-troca-de-regua--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/03-design--sequencia--03-troca-de-regua--1.svg)</sub>

Reprocessar não gera alerta ([RN77](../../01-requisitos/regras-de-negocio.md#rn77)). O período fora da retenção do log é recusado ([RN76](../../01-requisitos/regras-de-negocio.md#rn76)).
