# Tasks: Regras além do MQD

- [x] T001 [US1] Testes e `RegraInteractionId` (RN30: ausente e divergente no `CLIENT`, vazio no `SERVER` não é erro)
- [x] T002 [US2] Testes e `RegraJanelaDeDatas` (RN31: três pares, um lado só, dia de Brasília, agrupado por campo)
- [x] T003 [US1, US2] `ValidadorDeResposta` aplica as regras depois do schema; `receivedFapiInteractionId` e `query` levados do evento
- [x] T004 [US3] Testes e `RegrasEntrePaginas` (RN35 e RN36)
- [x] T005 [US3] Testes e `ProcessadorDePaginacoes`; o worker lê os dois tópicos, grava os erros no trace da primeira página e regrava a linha dela (R3)
- [x] T006 [US3] Migração 3 (`erros_paginacao`) e `errosNegocio` na API
- [x] T007 Passos do Reqnroll de regras-alem-do-mqd.feature e regras-entre-paginas.feature
- [x] T008 Teste de integração: paginação incoerente marca a primeira página
- [x] T009 Portões verdes, `README.md` e o defeito `total-records-incoerente` do Simulador visto na API
