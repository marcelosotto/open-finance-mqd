# 04 — Alerta de não conformidade

```mermaid
sequenceDiagram
  participant CH as ClickHouse
  participant AV as Avaliador
  participant E as Banco de estado
  participant N as Chat do time e ferramenta de incidentes
  actor R as Engenheiro

  loop A cada 5 minutos (A2, A5) e a cada hora fechada (A1, A3, A4)
    AV->>CH: Agregados da janela (IC, cobertura, erros novos)
    AV->>AV: Cobertura e volume suficientes?
    alt Amostra insuficiente
      AV->>AV: Não avalia o IC (só o gatilho A5, se for o caso)
    else Suficiente
      AV->>AV: Avalia os gatilhos da janela
      AV->>E: Alertas abertos com a mesma chave
      alt Já existe aberto
        AV->>E: Atualiza a evidência
      else Não existe
        AV->>CH: Até 5 interaction ids, valor mascarado, esperado
        AV->>E: Abre o alerta
        AV->>AV: Nível do gatilho (informativo, amarelo ou vermelho)
        opt Amarelo ou vermelho
          AV->>N: Notifica com a evidência e o link (vermelho também na ferramenta de incidentes)
        end
      end
      opt Condição normal
        AV->>E: Conta janela normal e, na segunda, encerra
      end
    end
  end
  R->>E: Reconhece (pela API)
  R->>CH: Investiga pelo interaction id (UC08)
```

<!-- svg: 03-design--sequencia--04-alerta--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/03-design--sequencia--04-alerta--1.svg)</sub>

Gatilhos e regras: [RN65](../../01-requisitos/regras-de-negocio.md#rn65) a [RN69](../../01-requisitos/regras-de-negocio.md#rn69). O alerta informativo fica só no painel.
