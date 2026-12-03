# Tasks: Reprocessamento

- [x] T001 [US2] Testes e `PedidoDeReprocessamento` no domínio: retenção, período e régua (RN76)
- [x] T002 [US3] Testes e o ciclo do erro que nasce ativo quando só o reprocessamento o viu (RN77)
- [x] T003 [US1] Migrações 7 a 9 e a substituição no ClickHouse e em memória (R1)
- [x] T004 [US1] Repositório dos pedidos no MongoDB e em memória, com a tomada atômica (R3)
- [x] T005 [US1] Leitura do período no Kafka e em memória (R2)
- [x] T006 [US1, US3] Executor no worker: lote, progresso, IC antes e depois, sem amostras (R4, R5)
- [x] T007 [US1, US2] Rotas `POST /api/v1/reprocessamentos` e `GET /api/v1/reprocessamentos/{id}`, com histórico
- [x] T008 Passos do Reqnroll de reprocessamento.feature e do cenário de alertas.feature
- [x] T009 Teste de integração: período relido do Kafka com a régua nova no ClickHouse e o pedido no MongoDB
- [x] T010 Portões verdes, `README.md` e conferência no ambiente local
