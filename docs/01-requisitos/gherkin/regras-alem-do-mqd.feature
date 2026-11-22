# language: pt
# Casos de uso: UC03 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Regras que o MQD oficial não cobre
  Como analista de qualidade
  Quero ver problemas de cabeçalho e de negócio
  Sem que eles distorçam a prévia do índice oficial

  # RN30
  Cenário: Interaction id devolvido diferente
    Dado que a Instituição A enviou "x-fapi-interaction-id" igual a "abc"
    Quando o "Banco Alfa" responde com "xyz"
    Então deve haver um erro de origem "header"

  # RN31
  Cenário: Registro fora da janela pedida
    Dado a consulta com "fromBookingDate=2026-11-01" e "toBookingDate=2026-11-10"
    Quando um registro tem "transactionDateTime" igual a "2026-11-12T15:00:00.000Z"
    Então deve haver um erro de origem "business" em "data.transactionDateTime"

  # RN31
  Cenário: A data é comparada no dia de Brasília
    Dado a consulta com "toBookingDate=2026-11-10"
    Quando um registro tem "transactionDateTime" igual a "2026-11-11T02:30:00.000Z"
    Então o registro deve estar dentro da janela, porque em Brasília ainda é dia 10

  # RN32
  Cenário: Erro só de cabeçalho não derruba o IC
    Dado uma resposta sem erro de schema e com erro de cabeçalho
    Então ela deve contar como sem erro no IC
    E como com erro na conformidade ampliada
