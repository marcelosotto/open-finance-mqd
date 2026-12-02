# 01 — Validação de uma resposta

```mermaid
sequenceDiagram
  participant C as Biblioteca de captura
  participant I as Ingestor do Validador MQD
  participant L as Kafka
  participant V as Worker de validação
  participant R as Redis
  participant CH as ClickHouse

  C->>I: Lote de eventos resposta.capturada
  I->>I: Autentica e confere o envelope
  alt Envelope inválido
    I-->>C: Evento recusado, com o motivo (os demais seguem)
  end
  I->>L: Grava os aceitos
  I-->>C: 202 (aceitos e recusados)

  loop Lote de N eventos ou T segundos
    V->>L: Lê da partição
    V->>R: eventId já visto?
    alt Repetido
      V->>V: Descarta e conta
    else Novo
      V->>V: Escolhe o schema (template × versão)
      alt Sem schema
        V->>V: not_validated / no_schema
      else Com schema
        V->>V: Amostragem pelo hash do interaction id
        alt Fora da amostra
          V->>V: not_validated / sampled_out
        else Dentro
          V->>V: Primeira passada (sim ou não)
          opt Reprovou
            V->>V: Lista detalhada, descarta if, normaliza, tipo oficial, agrupa
          end
          V->>V: Regras de cabeçalho e janela de datas
          V->>V: Mascara o valor de exemplo
          opt Inválida
            V->>R: Reserva a cota de amostra (erro × hora)
            R-->>V: Cabe ou não cabe
            V->>V: Mascara o payload, se couber
          end
        end
      end
    end
    V->>CH: Insere o lote (resultados, erros, amostras)
    V->>L: Confirma o offset
  end
```

<!-- svg: 03-design--sequencia--01-validacao-de-resposta--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/03-design--sequencia--01-validacao-de-resposta--1.svg)</sub>

A biblioteca recebe 202 antes de qualquer validação ([RN11](../../01-requisitos/regras-de-negocio.md#rn11)). Se o worker de validação cair entre a gravação e a confirmação, o lote é relido, e a idempotência evita duplicar ([RNF04](../../01-requisitos/requisitos.md#rnf04)).
