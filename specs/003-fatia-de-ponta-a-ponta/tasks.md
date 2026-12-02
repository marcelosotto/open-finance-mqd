# Tasks: Fatia de ponta a ponta

**Input**: [spec.md](spec.md), [plan.md](plan.md), [research.md](research.md), [data-model.md](data-model.md)

**Tests**: obrigatórios (constituição, princípio X).

## Phase 1: Setup

- [x] T001 Projetos `src/Mqd.Servico` e `src/Mqd.Host`, `tests/Mqd.Testes.Integracao`, pacotes do Coletor em `Directory.Packages.props`, `Dockerfile` e `.dockerignore`
- [x] T002 Teste de arquitetura: o domínio não conhece o broker, o ASP.NET Core nem o serviço

## Phase 2: US1 — ingestor (P1)

- [x] T003 [US1] Testes e `ConferenciaDoEnvelope` (R2) e `ChaveDaParticao` em `src/Mqd.Dominio/Ingestao/`
- [x] T004 [US1] Testes e `RotasDoIngestor` (gzip, 401, 404, 400, 413, recusas por posição, 202, 503 com `Retry-After`, mensagem grande demais) com o log em memória
- [x] T005 [US1] `LogKafka` (acks=all, idempotente) e `CriacaoDosTopicos`
- [x] T006 [US1] Passos do Reqnroll de ingestao.feature; "Evento repetido é descartado e contado" adiado para a spec 005

## Phase 3: US2 — worker (P1)

- [x] T007 [US2] Testes e `ProcessadorDeLote` (linhas de `validacoes` e `erros_validacao`, contraparte por papel, pseudônimos pela chave de implantação, corpo em texto, endpoint desconhecido, evento malformado)
- [x] T008 [US2] `ClienteClickHouse`, `Migracoes` e `AplicacaoDasMigracoes` (versionadas, uma vez)
- [x] T009 [US2] `WorkerDeValidacao` (lote, insert por tabela, commit depois, volta ao início do lote na falha)

## Phase 4: US3 — API (P1)

- [x] T010 [US3] Testes e `ConferenciaDaConsulta` (um critério, janela de 90 dias, 422 com pseudônimos desligados, cursor)
- [x] T011 [US3] `RotasDaApi` e `LeituraDeResultados`: detalhe com 404 e 409, consultas, erros de qualidade, 401, 501 e sondas

## Phase 5: Integração e US4 — ambiente local (P1)

- [x] T012 Testes de integração com Redpanda e ClickHouse: do lote ao erro na API, o mesmo id nos dois papéis e as migrações
- [x] T013 [US4] Compose do back-office: `mqd-ingestor`, `mqd-worker` e `mqd-api` (alias `mqd`) no lugar do ingestor falso e do dublê; o destino do Coletor com URL e credencial
- [x] T014 [US4] Defeito ligado no Simulador visto na API e na busca do Atendimento
- [x] T015 Portões verdes e `README.md`
