# language: pt
# Casos de uso: UC01 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md · Contrato: ../contrato-de-entrada.md
Funcionalidade: Receber os eventos do Coletor
  Como Coletor
  Quero entregar as respostas sem esperar a validação
  Para que o MQD nunca atrase uma chamada Open Finance

  # RN10, RN11
  Cenário: Corpo fora do schema é aceito
    Dado um evento "resposta.capturada" com envelope completo
    E o corpo tem "transactionAmount.amount" igual a "1500.5"
    Quando o Coletor envia o lote à ingestão
    Então o evento deve ser aceito
    E a resposta da ingestão deve ser 202

  # RN11
  Cenário: Envelope sem campo obrigatório é recusado
    Dado um evento "resposta.capturada" sem o campo "papel"
    Quando o Coletor envia o lote à ingestão
    Então o evento deve ser recusado com o motivo "papel ausente"
    E os demais eventos do lote devem ser aceitos

  # RN11
  Cenário: Produtor sem credencial
    Quando um lote chega sem credencial
    Então a resposta deve ser 401
    E nada deve ser gravado no log

  # RN13
  Cenário: Evento repetido é descartado e contado
    Dado que o evento "trace-1:1:resposta" já foi validado
    Quando o mesmo evento chega de novo
    Então ele não deve gerar novo resultado
    E o contador de eventos repetidos deve aumentar em 1

  # RN12
  Cenário: Só respostas de sucesso entram
    Quando chega um evento com status 429
    Então o evento deve ser recusado com o motivo "status fora de 2xx"

  # RNF04
  Cenário: Sobrecarga pede para tentar de novo
    Dado que o log está indisponível
    Quando o Coletor envia um lote
    Então a resposta deve ser 503 com "Retry-After"
    E nenhum evento deve ser dado como aceito
