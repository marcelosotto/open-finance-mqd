# Feature Specification: Fatia de ponta a ponta

**Feature Branch**: `003-fatia-de-ponta-a-ponta` (o trabalho segue na branch atual do checkout)

**Created**: 2026-12-02

**Status**: Implementada em 2026-12-02

**Input**: User description: "Fatia de ponta a ponta: ingestor próprio (POST /ingestao/v1/{eventType}, JSON gzip em lote, 202 com recusas por posição), tópico do MQD no Redpanda, worker que valida com a régua e grava validacoes e erros_validacao no ClickHouse com migrações, e as consultas GET /api/v1/validacoes/{fapiInteractionId} e GET /api/v1/erros. No local, reaproveita o Redpanda e o ClickHouse do compose do back-office, com tópico e banco próprios, e entra no lugar do ingestor falso. Sem Redis, MongoDB, amostras nem log de ingestão. Usar docs/, ADR-003, ADR-004, ADR-009 e ingestao.feature. Nome curto: fatia-de-ponta-a-ponta"

**Origem em `docs/`**: [UC01](../../docs/01-requisitos/casos-de-uso/README.md#uc01) (parte), [UC08](../../docs/01-requisitos/casos-de-uso/README.md#uc08) (parte), [RN10](../../docs/01-requisitos/regras-de-negocio.md#rn10) a [RN15](../../docs/01-requisitos/regras-de-negocio.md#rn15), [RN17](../../docs/01-requisitos/regras-de-negocio.md#rn17), [RN18](../../docs/01-requisitos/regras-de-negocio.md#rn18), [RN62](../../docs/01-requisitos/regras-de-negocio.md#rn62), [RN82](../../docs/01-requisitos/regras-de-negocio.md#rn82), [RNF02](../../docs/01-requisitos/requisitos.md#rnf02), [RNF04](../../docs/01-requisitos/requisitos.md#rnf04), [RNF11](../../docs/01-requisitos/requisitos.md#rnf11), [ADR-003](../../docs/05-adr/ADR-003-ingestao.md), [ADR-004](../../docs/05-adr/ADR-004-clickhouse-e-estado.md), [ADR-009](../../docs/05-adr/ADR-009-api-para-o-back-office.md), [contrato de entrada](../../docs/01-requisitos/contrato-de-entrada.md), [contrato da API](../../openapi/validador-mqd.yaml), cenários de [ingestao.feature](../../docs/01-requisitos/gherkin/ingestao.feature) e "Do campo à resposta" de [investigacao.feature](../../docs/01-requisitos/gherkin/investigacao.feature).

## Clarifications

### Session 2026-12-02

- O recorte de 01/12/2026 fixa o escopo, e o usuário aprovou seguir 001 → 002 → 003. Nenhuma pergunta ao usuário foi necessária; as escolhas técnicas estão no [research](research.md).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Ingestor de verdade no lugar do falso (Priority: P1)

Como biblioteca de captura do Coletor, quero entregar os lotes ao ingestor do Validador MQD pelo mesmo contrato de envio de hoje e receber 202 só depois que o lote está gravado no log, com as recusas por posição, sem esperar a validação ([UC01](../../docs/01-requisitos/casos-de-uso/README.md#uc01), [RN10](../../docs/01-requisitos/regras-de-negocio.md#rn10), [RN11](../../docs/01-requisitos/regras-de-negocio.md#rn11)).

**Why this priority**: sem o ingestor, nada do que o Coletor captura chega ao MQD.

**Independent Test**: enviar ao ingestor um lote gzip com um evento válido, um sem `role`, um `POST 201` e um com corpo fora do schema; conferir o 202, as recusas por posição e os eventos aceitos no tópico.

**Acceptance Scenarios**:

1. **Given** um evento `resposta.capturada` com envelope completo e o corpo com `transactionAmount.amount` igual a `"1500.5"`, **When** a biblioteca envia o lote, **Then** o evento é aceito e a resposta é 202 ("Corpo fora do schema é aceito").
2. **Given** um evento sem `role`, **When** o lote é enviado, **Then** esse evento é recusado com o motivo `role ausente`, e os demais são aceitos ("Envelope sem campo obrigatório é recusado").
3. **Given** um lote sem credencial, **When** chega, **Then** a resposta é 401 e nada é gravado no log ("Produtor sem credencial").
4. **Given** um evento `GET 429` ou `POST 201`, **When** chega, **Then** é recusado com `status fora de 2XX` ou `método fora de GET` ([RN12](../../docs/01-requisitos/regras-de-negocio.md#rn12)).
5. **Given** um evento com um campo `cpf` no envelope, **When** chega, **Then** é recusado com `campo fora do contrato` ([RN17](../../docs/01-requisitos/regras-de-negocio.md#rn17)).
6. **Given** o log indisponível, **When** um lote chega, **Then** a resposta é 503 com `Retry-After`, e nenhum evento é dado como aceito ([RNF04](../../docs/01-requisitos/requisitos.md#rnf04)).

---

### User Story 2 - Worker que valida e grava (Priority: P1)

Como analista de qualidade, quero que cada resposta aceita seja validada pela spec 002 e gravada em `validacoes` e `erros_validacao` no ClickHouse, em lote, com a régua, o `schema_hash`, o papel, a contraparte e o endpoint, para consultar o resultado em minutos ([UC03](../../docs/01-requisitos/casos-de-uso/README.md#uc03), [ADR-004](../../docs/05-adr/ADR-004-clickhouse-e-estado.md)).

**Why this priority**: é o que transforma a captura em não conformidade visível.

**Independent Test**: publicar no tópico uma resposta inválida e uma válida e conferir as linhas nas duas tabelas.

**Acceptance Scenarios**:

1. **Given** uma resposta com `amount` `"1500.5"` no tópico, **When** o worker processa o lote, **Then** `validacoes` tem a linha `invalid` com a régua e o hash, e `erros_validacao` tem o erro `pattern` em `data.transactionAmount.amount`.
2. **Given** as tabelas ausentes, **When** o serviço sobe, **Then** as migrações versionadas criam o banco e as tabelas e registram a versão; subir de novo não reaplica.
3. **Given** um evento malformado no tópico, **When** o worker o lê, **Then** ele é contado e pulado, sem travar a partição.
4. **Given** o ClickHouse indisponível, **When** o worker tenta gravar, **Then** não confirma o offset e tenta de novo, sem perder o lote.

---

### User Story 3 - Consultas para o back-office (Priority: P1)

Como analista no back-office, quero abrir uma validação pelo `fapiInteractionId` e listar os erros com o esperado, o valor mascarado, a primeira e a última vez e a primeira evidência, pelas rotas do [contrato da API](../../openapi/validador-mqd.yaml), para ir do campo à resposta ([UC08](../../docs/01-requisitos/casos-de-uso/README.md#uc08), [RN62](../../docs/01-requisitos/regras-de-negocio.md#rn62)).

**Why this priority**: é como o usuário vê o defeito injetado pelo Simulador.

**Independent Test**: com linhas gravadas, chamar as rotas com o token de serviço e os cabeçalhos do BFF.

**Acceptance Scenarios**:

1. **Given** uma validação gravada, **When** o BFF pede `GET /api/v1/validacoes/{fapiInteractionId}`, **Then** recebe o resumo, a régua e os erros; sem a validação, 404 em `problem+json`; com o mesmo id nos dois papéis e sem `role`, 409.
2. **Given** o erro `pattern` em `data.transactionAmount.amount` do "Banco Beta", **When** o BFF lista `GET /api/v1/erros`, **Then** cada item traz o campo, o tipo, a primeira e a última vez e o `fapiInteractionId` da primeira ocorrência ("Do campo à resposta").
3. **Given** um pedido sem o token de serviço, **When** chega, **Then** a resposta é 401 ([RN82](../../docs/01-requisitos/regras-de-negocio.md#rn82)).
4. **Given** os serviços de pé, **When** a sonda chama `/saude/vivo` e `/saude/pronto`, **Then** a primeira responde 200 e a segunda confere ClickHouse e Kafka.

---

### User Story 4 - O defeito do Simulador vira não conformidade no ambiente local (Priority: P1)

Como usuário da plataforma, quero ligar um defeito no Simulador e ver a não conformidade no back-office, com o Validador MQD de verdade no lugar do ingestor falso e do dublê no compose ([RNF11](../../docs/01-requisitos/requisitos.md#rnf11)).

**Why this priority**: é o objetivo do recorte de 01/12/2026.

**Independent Test**: subir o compose com o perfil `coletor`, ligar um defeito de transações no Simulador, esperar a coleta e abrir o erro no back-office.

**Acceptance Scenarios**:

1. **Given** o compose do back-office com o perfil `coletor`, **When** sobe, **Then** o Coletor envia ao ingestor do Validador MQD e o BFF consulta a API do Validador MQD; no Coletor mudam só a URL e a credencial do destino, e no BFF nada muda.
2. **Given** um defeito ligado no Simulador, **When** a coleta passa pelo endpoint, **Then** o erro aparece em `GET /api/v1/erros` e, na busca do Atendimento do back-office, o cliente coletado mostra a não conformidade do MQD em vez de "sem informação".

---

### Edge Cases

- **Lote vazio:** 400. **Lote com mais de 5.000 eventos ou mais de 5 MB:** 413.
- **Corpo do pedido que não é gzip nem JSON:** 400.
- **`eventType` da URL diferente do `eventType` do evento:** o evento é recusado com `eventType diferente da rota`.
- **`schemaVersion` com MAJOR desconhecida:** o evento é recusado com `versão do contrato não suportada`; campo opcional desconhecido numa MINOR nova é aceito e ignorado.
- **`paginacao.concluida`:** aceito e gravado no tópico próprio; a avaliação entre páginas é da spec 004.
- **Evento repetido:** nesta spec, a tabela deduplica por `trace_id` e `role` na leitura; a deduplicação por `eventId` no Redis e o contador são da spec 005.
- **Corpo acima do limite de mensagem do log:** o lote é aceito até o limite configurado no tópico; acima, o evento é recusado com `corpo grande demais para o log` até o claim check da spec 005.
- **Pseudônimos:** `documentHash`, `accountHash` e `hmacKeyVersion` só são gravados com a chave de implantação ligada (ligada no local, [RN17](../../docs/01-requisitos/regras-de-negocio.md#rn17)).

## Requirements *(mandatory)*

### Functional Requirements

**Ingestor**

- **FR-001**: O ingestor MUST aceitar `POST /ingestao/v1/{eventType}` para `resposta.capturada` e `paginacao.concluida`, com um array JSON, comprimido com gzip ou não, de até 5.000 eventos ou 5 MB.
- **FR-002**: O ingestor MUST exigir o token de serviço e responder 401 sem ele, sem gravar nada.
- **FR-003**: O ingestor MUST conferir só o envelope ([RN11](../../docs/01-requisitos/regras-de-negocio.md#rn11)): campos obrigatórios e tipos do contrato, `GET` 2XX ([RN12](../../docs/01-requisitos/regras-de-negocio.md#rn12)), campos de documento em claro no envelope ([RN17](../../docs/01-requisitos/regras-de-negocio.md#rn17)) e a versão MAJOR; o corpo nunca é conferido.
- **FR-004**: O ingestor MUST gravar os eventos aceitos no tópico do evento, com a chave de partição por papel, contraparte e endpoint, e responder 202 só depois da confirmação do log, com as recusas por posição.
- **FR-005**: Com o log indisponível, o ingestor MUST responder 503 com `Retry-After`.
- **FR-006**: O ingestor MUST manter as rotas de saúde que o compose usa hoje no ingestor falso.

**Worker**

- **FR-007**: O worker MUST ler o tópico de `resposta.capturada` em lote, no grupo `mqd-validacao`, validar cada evento com a spec 002 e gravar `validacoes` e `erros_validacao` em um insert por tabela por lote.
- **FR-008**: `validacoes` MUST guardar o `trace_id` (`fapiInteractionId`), a hora da resposta e da validação, `role`, `source`, `environment`, `clientOrgId`, `serverOrgId`, a contraparte ([RN14](../../docs/01-requisitos/regras-de-negocio.md#rn14)), família, endpoint, versão, régua, `schema_hash`, versão da spec, escopo oficial, resultado, motivo, registros, contagens de erro por origem, custo, `consentId`, pseudônimos atrás da chave de implantação, `eventId` e a posição no log (tópico, partição e offset).
- **FR-009**: `erros_validacao` MUST guardar uma linha por erro agrupado, com o `trace_id`, o papel, a contraparte, o endpoint, a hora e os campos do erro da spec 002.
- **FR-010**: O offset MUST ser confirmado só depois da gravação; um evento malformado é contado e pulado.
- **FR-011**: O esquema do ClickHouse MUST vir de migrações versionadas, aplicadas na subida e registradas numa tabela de versões, com partição mensal e TTL de 90 dias ([RN44](../../docs/01-requisitos/regras-de-negocio.md#rn44)).

**API**

- **FR-012**: A API MUST exigir o token de serviço, aceitar os cabeçalhos do BFF (`X-Correlation-Id`, `X-Usuario`, `X-Perfil`) e responder erros em `problem+json`.
- **FR-013**: A API MUST responder `GET /api/v1/validacoes/{fapiInteractionId}` como `ValidacaoDetalhe` do contrato, com 404 e 409.
- **FR-014**: A API MUST responder `GET /api/v1/erros` como `ErroDeQualidade` do contrato, agrupado por papel × contraparte × endpoint × origem × campo × tipo ([RN60](../../docs/01-requisitos/regras-de-negocio.md#rn60)), com a primeira e a última vez e a primeira evidência ([RN62](../../docs/01-requisitos/regras-de-negocio.md#rn62)), filtros `role`, `contraparte` e `endpoint`, e paginação por `limite` e `cursor`.
- **FR-015**: A API MUST responder `POST /api/v1/validacoes/consultas`, a única rota que o BFF chama hoje (busca do Atendimento), como `ValidacaoResumo` do contrato, por `fapiInteractionId`, `consentId`, `documentHashes` ou `accountHashes`, na janela `de`/`ate` de até 90 dias, com 409 quando o mesmo critério acha os dois papéis sem `role` e 422 `criterio-indisponivel` nos pseudônimos com a gravação desligada ([RN17](../../docs/01-requisitos/regras-de-negocio.md#rn17), [RN84](../../docs/01-requisitos/regras-de-negocio.md#rn84)). As demais rotas do contrato respondem `501` em `problem+json` até as specs que as entregam ([research](research.md)).
- **FR-016**: A API MUST ter `/saude/vivo` e `/saude/pronto`.

**Ambiente local**

- **FR-017**: Uma imagem do Validador MQD MUST subir o ingestor, o worker e a API, e o compose do back-office MUST usá-la no lugar do ingestor falso e do dublê, reaproveitando o Redpanda e o ClickHouse dele, com tópico e banco próprios.
- **FR-018**: Os testes de integração MUST usar Redpanda e ClickHouse em contêineres descartáveis ([RNF11](../../docs/01-requisitos/requisitos.md#rnf11)).

### Key Entities

- **Lote**: o array de eventos de um pedido ao ingestor.
- **Recusa**: posição no lote, `eventId` quando houver e motivo.
- **Evento no log**: o evento aceito, como chegou, no tópico do tipo.
- **Validação**: a linha de `validacoes`.
- **Erro da validação**: a linha de `erros_validacao`.
- **Erro de qualidade**: o agrupamento dos erros por papel × contraparte × endpoint × origem × campo × tipo, com a primeira e a última vez.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Um defeito ligado no Simulador aparece como erro na API do Validador MQD em até 5 minutos depois da coleta ([RNF03](../../docs/01-requisitos/requisitos.md#rnf03)).
- **SC-002**: 0 eventos aceitos com 202 se perdem quando o worker ou o ClickHouse reiniciam ([RNF04](../../docs/01-requisitos/requisitos.md#rnf04)).
- **SC-003**: 100% dos cenários de ingestao.feature desta spec passam como testes de aceitação.
- **SC-004**: O Coletor passa a falar com o Validador MQD mudando só a URL e a credencial do destino, e o BFF sem nenhuma mudança.

## Assumptions

- **Fora desta spec:** deduplicação por `eventId` no Redis, cota de amostras, log de ingestão, taxa por produtor e 429, claim check e o compose completo do próprio MQD (spec 005); regras entre páginas (spec 004); ciclo de vida do erro, indicadores e alertas (spec 006); configuração, busca por pseudônimo e corpo mascarado sob demanda (specs 007 e 010).
- O card "Qualidade (MQD)" da tela inicial do back-office não chama o MQD hoje: o BFF tem o MQD fixo como módulo sem saúde. Mudar o card é trabalho do back-office, fora deste repositório; a não conformidade aparece na busca do Atendimento.
- Até a spec 006, o `estado` do erro é calculado só pela primeira vez: `novo` nas primeiras 24 horas e `ativo` depois; `resolvido` e `reaberto` precisam da contagem de respostas validadas da spec 006.
- No ambiente local, o Redpanda e o ClickHouse são os do compose do back-office, com o tópico `mqd.resposta.capturada` e o banco `mqd`; o token de serviço é o fixo do ambiente local.
- O cenário "Evento repetido é descartado e contado" fica etiquetado `@spec-005`.
