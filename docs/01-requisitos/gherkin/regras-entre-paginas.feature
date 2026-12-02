# language: pt
# Casos de uso: UC04 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Regras entre páginas
  Como analista de qualidade
  Quero achar erros que só aparecem na consulta inteira
  Para levar a evidência à transmissora

  # RN35
  Cenário: totalRecords diferente do entregue
    Dado uma paginação de 3 páginas com 25, 25 e 10 registros
    E "meta.totalRecords" igual a 61
    Quando chega "paginacao.concluida"
    Então deve haver um erro "business" em "meta.totalRecords" com esperado 60

  # RN36
  Cenário: transactionId repetido entre páginas
    Dado que o "transactionId" "T1" aparece nas páginas 1 e 2
    Quando chega "paginacao.concluida"
    Então deve haver um erro "business" em "data.transactionId" com 1 ocorrência

  # RN37
  Cenário: Erros entre páginas ficam na primeira página
    Dado uma paginação cuja primeira página tem o trace "p1"
    Quando há erro entre páginas
    Então o erro deve ser gravado no trace "p1"

  # RN37
  Cenário: Páginas coerentes não geram erro
    Dado uma paginação com totalRecords igual ao total entregue e ids distintos
    Quando chega "paginacao.concluida"
    Então nenhum erro deve ser gravado
