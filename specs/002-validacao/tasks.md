# Tasks: Validação

**Input**: [spec.md](spec.md), [plan.md](plan.md), [research.md](research.md), [data-model.md](data-model.md)

**Tests**: obrigatórios (constituição, princípio X). Em cada fase, o teste vem antes do código.

## Phase 1: Setup

- [x] T001 Criar `src/Mqd.Validacao/Mqd.Validacao.csproj` (Dominio, Regua, JsonSchema.Net) e incluir na `Mqd.slnx`; referenciar nos testes de unidade e de aceitação
- [x] T002 Teste de arquitetura em `tests/Mqd.Testes.Arquitetura/FronteirasTests.cs`: `Mqd.Validacao` não depende de `Mqd.Ferramentas`, de `Microsoft.OpenApi` nem de `Mqd.Regua.Leitura`/`Mqd.Regua.Geracao`

## Phase 2: Foundational (domínio do resultado)

- [x] T003 Testes e tipos em `src/Mqd.Dominio/Validacao/`: `RespostaCapturada`, `Role`, `Resultado`, `MotivoNaoValidado`, `OrigemDaRegra` (com os códigos oficiais em texto), `ErroDeQualidade`, `FalhaDeSchema`, `ResultadoDaValidacao`

## Phase 3: US1 e US2 — veredito e agrupamento (P1)

- [x] T004 [US1] Testes e `CaminhoNormalizado` (RN22: sem índices com `data`, campo ausente no fim, `~0`/`~1`)
- [x] T005 [US2] Testes e `AgrupadorDeErros` (RN25: origem × campo × tipo, ocorrências, primeiro caminho de exemplo, valor mascarado)
- [x] T006 [US1] Testes e `ValidadorDeSchema` em `src/Mqd.Validacao/` (R1 a R4: saída hierárquica só nos nós inválidos, descarte de `if`/`then`/`else`, `anyOf`/`oneOf` como um erro, `required` com o campo ausente, `additionalProperties` no campo extra, esperado lido do schema, cache por `schema_hash`, avaliação rápida antes)
- [x] T007 [US1] Testes com a régua embutida: os defeitos da tabela de validacao-de-schema.feature no exemplo de `/accounts/v2/accounts/{accountId}/transactions`, `paidAmount` numérico em `/loans/v2/contracts/{contractId}/payments` e campo extra em `/funds/v1/investments/{investmentId}/transactions`

## Phase 4: US3 — não validadas (P1)

- [x] T008 [US3] Testes e `ValidadorDeResposta` com a ordem de FR-014: `body_too_large` (limite e `bodySkipReason`), `sampled_out`, `no_schema`, `not_json`, `validator_error` (falha simulada por `IValidadorDeSchema`), `valid` e `invalid`, com régua, hash, escopo oficial, registros e custo pelo `TimeProvider`

## Phase 5: US4 — amostragem (P2)

- [x] T009 [US4] Testes e `ConfiguracaoDaAmostragem` e `AmostradorPorHash` (R5: repetível, 0% e 100% sem hash, fração perto do percentual em 10.000 ids, busca por papel × classe, por papel e padrão, recusa fora de 0 a 100)

## Phase 6: US5 — máscara (P1)

- [x] T010 [US5] Testes e `ConfiguracaoDaMascara` (padrão de RN40, recusa sem `companyCnpj`) e `Mascarador` (RN41: texto, número, booleano, nulo, objeto e lista sob atributo mascarado, texto de até 2 caracteres, payload com o formato preservado)
- [x] T011 [US5] Ligar a máscara ao valor de exemplo (atributo em qualquer segmento do caminho, corte de 200 caracteres) e ao payload de amostra da resposta inválida; teste que procura o CPF em todo o resultado

## Phase 7: US6 — endpoints não suportados (P3)

- [x] T012 [US6] Testes e `EndpointsNaoSuportados` (totaliza `no_schema` por endpoint × versão, ignora os demais)

## Phase 8: Aceitação e polimento

- [x] T013 Passos do Reqnroll de validacao-de-schema.feature e mascaramento.feature em `tests/Mqd.Testes.Aceitacao/Passos/`; "Amostras limitadas por erro e hora no ambiente" com `@spec-005`; o cenário "Endpoint fora da tabela oficial" de regua.feature passa a ser coberto na parte do resultado, com a prévia do IQD ainda `@spec-006`
- [x] T014 Teste de custo (SC-003): página de 1.000 transações válida e inválida dentro do orçamento de RNF13, com folga para o contêiner
- [x] T015 Rodar `bash tools/portoes-no-docker.sh` até ficar verde e atualizar o `README.md`

## Dependencies

- Setup → Foundational → US1/US2 → US3 → US4, US5 e US6 → Aceitação.
- T009, T010 e T012 podem andar em paralelo depois da Foundational.
