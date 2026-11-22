# 04 — Alerta de não conformidade

```mermaid
sequenceDiagram
  participant CH as ClickHouse
  participant AV as Avaliador
  participant E as Banco de estado
  participant N as Canal de alertas
  actor R as Engenheiro

  loop A cada hora fechada
    AV->>CH: Agregados da hora (IC, cobertura, erros novos)
    AV->>AV: Cobertura e volume suficientes?
    alt Amostra insuficiente
      AV->>AV: Não avalia o IC (só o gatilho A5, se for o caso)
    else Suficiente
      AV->>AV: Avalia A1 a A5
      AV->>E: Alertas abertos com a mesma chave
      alt Já existe aberto
        AV->>E: Atualiza a evidência
      else Não existe
        AV->>CH: Até 5 interaction ids, valor mascarado, esperado
        AV->>E: Abre o alerta
        AV->>N: Notifica com a evidência e o link
      end
      opt Condição normal
        AV->>E: Conta janela normal; na segunda, encerra
      end
    end
  end
  R->>E: Reconhece (pela API)
  R->>CH: Investiga pelo interaction id (UC08)
```

Gatilhos e regras: [RN65](../../01-requisitos/regras-de-negocio.md#rn65) a [RN68](../../01-requisitos/regras-de-negocio.md#rn68).
