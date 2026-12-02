# Tasks: Ingestão e gravação

- [x] T001 [US4] Testes e `LimiteDeTaxa` (balde de fichas por produtor, `Retry-After`)
- [x] T002 [US1] Testes e `IdDoEvento` (lê só o `eventId` da mensagem)
- [x] T003 [US2] Testes e `ConfiguracaoDasAmostras` (1 a 10) e `ChaveDaCota`
- [x] T004 [US1, US2] `IDeduplicacao` e `ICotaPorHora`, em memória e no Redis
- [x] T005 [US1, US2] Testes e `GravacaoDoLote`: deduplica, valida, amostras e interações na cota, grava, marca
- [x] T006 [US2, US3] Migrações 4 a 6 (`amostras`, `xfapi_por_erro`, `log_ingestao`)
- [x] T007 [US3, US4] Ingestor: produtores, taxa com 429, registros no tópico do log de ingestão; o worker os grava
- [x] T008 Passos do Reqnroll: evento repetido e amostras por erro e hora, sem adiados
- [x] T009 [US5] Testes de integração com Redis: repetido e cota entre duas instâncias; `docker-compose.yml`
- [x] T010 Portões verdes, `README.md`, ambiente do back-office com Redis e conferência no local
