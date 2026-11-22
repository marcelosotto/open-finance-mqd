# language: pt
# Casos de uso: UC09, UC10 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Registrar o retorno oficial e conciliar
  Como responsável por conformidade
  Quero comparar a prévia com o resultado oficial
  Para saber se a régua interna está calibrada

  # RN70
  Cenário: O retorno é guardado como veio
    Quando Sílvia registra o arquivo do IQD de outubro
    Então o arquivo deve ser guardado sem alteração
    E não deve ser possível editá-lo

  # RN71
  Cenário: Ticket ligado ao erro interno
    Dado um ticket de "pattern" em "data.transactionAmount.amount" de contas
    E um erro interno com o mesmo endpoint, campo e tipo
    Quando o ticket é registrado
    Então ele deve ficar ligado ao erro interno

  # RN72
  Cenário: Diferença dentro da tolerância
    Dado o IC oficial de contas em outubro igual a 0,962
    E o IC da prévia igual a 0,968
    Quando a conciliação roda
    Então a diferença deve ser 0,6 ponto
    E nenhum item de calibragem deve abrir

  # RN72
  Cenário: Diferença acima da tolerância
    Dado o IC oficial de cartões igual a 0,940 e o da prévia igual a 0,965
    Quando a conciliação roda
    Então deve abrir um item de calibragem da régua para cartões

  # RN72
  Cenário: Ticket sem erro interno
    Dado um ticket sem erro interno equivalente
    Quando a conciliação roda
    Então deve abrir um item de investigação

  # UC09
  Cenário: Arquivo desconhecido
    Quando Sílvia envia um arquivo fora do formato esperado
    Então nada deve ser gravado
