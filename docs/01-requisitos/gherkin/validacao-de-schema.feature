# language: pt
# Casos de uso: UC03 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Validar o corpo com a régua do MQD oficial
  Como analista de qualidade
  Quero o mesmo veredito do MQD oficial
  Para antecipar o que o IQD vai mostrar

  Contexto:
    Dado uma resposta válida de "/open-banking/accounts/v2/accounts/{accountId}/transactions" do "Banco Beta"

  # RN20, RN22, RN24
  Esquema do Cenário: Cada defeito vira o erro esperado
    Quando <alteracao>
    Então o resultado deve ser "invalid"
    E deve haver o erro "<tipo>" com a palavra-chave "<palavra>" no campo "<campo>"

    Exemplos:
      | alteracao                                              | tipo                            | palavra              | campo                               |
      | o campo "completedAuthorisedPaymentType" é removido    | required                        | required             | data                                |
      | "transactionAmount.amount" vira "1500.5"               | pattern                         | pattern              | data.transactionAmount.amount       |
      | "creditDebitType" vira "C"                             | enum                            | enum                 | data.creditDebitType                |
      | "transactionDateTime" perde os milissegundos           | pattern                         | pattern              | data.transactionDateTime            |
      | um campo "extra" entra onde a spec proíbe              | additional_property_not_allowed | additionalProperties | data                                |

  # RN24
  Cenário: Número onde a spec pede texto
    Dado uma resposta válida de "/open-banking/loans/v2/contracts/{contractId}/payments"
    Quando "paidAmount" vira o número 10
    Então deve haver o erro "invalid_type" com a palavra-chave "type"

  # RNF05, RN22, RN24 (spec 011)
  Cenário: O corpus de paridade dá o mesmo resultado do cliente oficial
    Dado o corpus de paridade e o resultado gravado do cliente oficial "v.2.3.3"
    Quando cada caso do corpus é validado
    Então nenhum caso deve divergir do cliente oficial no veredito, no campo ou no tipo

  # RN25
  Cenário: 37 registros com o mesmo erro viram uma linha
    Quando 37 transações têm "transactionAmount.amount" igual a "1500.5"
    Então deve haver 1 linha de erro com 37 ocorrências
    E o caminho de exemplo deve ser de um dos 37 registros

  # RN21
  Cenário: Erro de schema condicional é descartado
    Quando a resposta viola só o ramo "then" de um "if"
    Então o resultado deve ser "valid"

  # RN22
  Cenário: Caminho fora de "data" mantém os números
    Quando a resposta erra num item de lista fora de "data"
    Então o campo do erro deve manter o segmento numérico

  # RN26, RN27
  Esquema do Cenário: Respostas que não são validadas
    Quando <situacao>
    Então o resultado deve ser "not_validated" com o motivo "<motivo>"
    E a resposta deve contar só na cobertura

    Exemplos:
      | situacao                                | motivo         |
      | o corpo não é JSON                      | not_json       |
      | o endpoint não tem schema na régua      | no_schema      |
      | o corpo tem 3 MB e o limite é 2 MB      | body_too_large |
      | a resposta fica fora da amostra de 50%  | sampled_out    |

  # RN28
  Cenário: A amostragem é repetível
    Dado a amostragem de 50% no papel "CLIENT"
    Quando a mesma resposta é avaliada duas vezes
    Então a decisão de validar deve ser a mesma nas duas

  # RN16
  Cenário: Endpoint não suportado entra na lista
    Quando chegam 12 respostas de um endpoint sem schema, na versão "v3"
    Então a lista de endpoints não suportados deve ter esse endpoint, "v3" e 12
