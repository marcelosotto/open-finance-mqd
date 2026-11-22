# language: pt
# Casos de uso: UC08, UC13 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Investigar e exportar evidência
  Como analista de qualidade
  Quero ir do indicador ao payload
  Para levar a evidência a quem corrige

  # RN25, RN62
  Cenário: Do campo à resposta
    Dado o erro "pattern" em "data.transactionAmount.amount" do "Banco Beta"
    Quando Paula abre o erro
    Então ela deve ver o esperado, o valor mascarado, a primeira e a última vez
    E o "x-fapi-interaction-id" da primeira ocorrência

  # RN42, RN43
  Cenário: Payload mascarado com o trecho destacado
    Dado uma resposta inválida com amostra guardada
    Quando Paula abre a resposta pelo "x-fapi-interaction-id"
    Então ela deve ver o payload mascarado com o valor inválido destacado

  # RN44
  Cenário: Amostra expirada
    Dado uma resposta inválida de 10 dias atrás
    Quando Paula abre a resposta
    Então ela deve ver os erros e o aviso "amostra expirada"

  # RN74
  Cenário: Exportar evidência da família
    Quando Sílvia exporta a evidência de cartões em outubro
    Então o arquivo deve ter a série do IC, os erros, a primeira evidência, a data da correção e os tickets ligados
    E nenhum dado pessoal sem máscara
