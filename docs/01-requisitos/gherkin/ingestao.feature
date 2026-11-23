# language: pt
# Casos de uso: UC01 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md · Contrato: ../contrato-de-entrada.md
Funcionalidade: Receber os eventos da biblioteca de captura
  Como biblioteca de captura
  Quero entregar as respostas ao ingestor do Validador MQD sem esperar a validação
  Para que o Validador MQD nunca atrase uma chamada Open Finance

  # RN10, RN11
  Cenário: Corpo fora do schema é aceito
    Dado um evento "resposta.capturada" com envelope completo
    E o corpo tem "transactionAmount.amount" igual a "1500.5"
    Quando a biblioteca envia o lote ao ingestor
    Então o evento deve ser aceito
    E a resposta do ingestor deve ser 202

  # RN11
  Cenário: Envelope sem campo obrigatório é recusado
    Dado um evento "resposta.capturada" sem o campo "role"
    Quando a biblioteca envia o lote ao ingestor
    Então o evento deve ser recusado com o motivo "role ausente"
    E os demais eventos do lote devem ser aceitos

  # RN11
  Cenário: Produtor sem credencial
    Quando um lote chega sem credencial
    Então a resposta deve ser 401
    E nada deve ser gravado no log

  # RN13
  Cenário: Evento repetido é descartado e contado
    Dado que o evento "6f1c2a7e-0b5d-5c3e-9a41-2d8e7f0b1c33" já foi validado
    Quando o mesmo evento chega de novo
    Então ele não deve gerar novo resultado
    E o contador de eventos repetidos deve aumentar em 1

  # RN12
  Esquema do Cenário: Só respostas GET 2XX com corpo entram
    Quando chega um evento com "httpMethod" "<metodo>" e "statusCode" <status>
    Então o evento deve ser recusado com o motivo "<motivo>"

    Exemplos:
      | metodo | status | motivo               |
      | GET    | 429    | status fora de 2XX   |
      | POST   | 201    | método fora de GET   |

  # RN17
  Cenário: Documento em claro fora do corpo é recusado
    Dado um evento "resposta.capturada" com um campo "cpf" no envelope
    Quando a biblioteca envia o lote ao ingestor
    Então o evento deve ser recusado com o motivo "campo fora do contrato"

  # RNF04
  Cenário: Sobrecarga pede para tentar de novo
    Dado que o Kafka está indisponível
    Quando a biblioteca envia um lote
    Então a resposta deve ser 503 com "Retry-After"
    E nenhum evento deve ser dado como aceito
