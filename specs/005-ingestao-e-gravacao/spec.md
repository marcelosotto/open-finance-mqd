# Feature Specification: Ingestão e gravação

**Feature Branch**: `005-ingestao-e-gravacao` (o trabalho segue na branch atual do checkout)

**Created**: 2026-12-02

**Status**: Implementada em 2026-12-02

**Input**: User description: "Ingestão e gravação: completa a UC01 sobre a fatia da spec 003, com deduplicação por eventId no Redis, cota de amostras por ambiente, log de ingestão, taxa por produtor, 429 e 503, posição do corpo no log e docker compose completo com Testcontainers. Usar docs/, ADR-003, ADR-004 e ingestao.feature. Nome curto: ingestao-e-gravacao"

**Origem em `docs/`**: [UC01](../../docs/01-requisitos/casos-de-uso/README.md#uc01), [RN11](../../docs/01-requisitos/regras-de-negocio.md#rn11), [RN13](../../docs/01-requisitos/regras-de-negocio.md#rn13), [RN29](../../docs/01-requisitos/regras-de-negocio.md#rn29), [RN43](../../docs/01-requisitos/regras-de-negocio.md#rn43), [RN44](../../docs/01-requisitos/regras-de-negocio.md#rn44), [RNF04](../../docs/01-requisitos/requisitos.md#rnf04), [RNF11](../../docs/01-requisitos/requisitos.md#rnf11), [ADR-003](../../docs/05-adr/ADR-003-ingestao.md), [ADR-004](../../docs/05-adr/ADR-004-clickhouse-e-estado.md), [modelo de dados](../../docs/04-dados/modelo-de-dados.md), cenários de [ingestao.feature](../../docs/01-requisitos/gherkin/ingestao.feature) e o de amostras de [mascaramento.feature](../../docs/01-requisitos/gherkin/mascaramento.feature).

## Clarifications

### Session 2026-12-02

- O usuário aprovou fazer a 005 e a 006 em seguida. As perguntas [PA04](../../docs/01-requisitos/perguntas.md#pa04) (retenção) e [PA12](../../docs/01-requisitos/perguntas.md#pa12) (Redis) seguem pendentes: vale a proposta documentada, com a retenção configurável.
- A posição do corpo no log (`log_topico`, `log_particao`, `log_offset`) e o 503 com `Retry-After` já entraram na spec 003; aqui só ganham teste de ponta a ponta.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Evento repetido é descartado e contado (Priority: P1)

Como operador, quero que um evento que chega de novo (a entrega é "pelo menos uma vez") não gere outro resultado, e que o descarte seja contado ([RN13](../../docs/01-requisitos/regras-de-negocio.md#rn13), [RNF04](../../docs/01-requisitos/requisitos.md#rnf04)).

**Acceptance Scenarios**:

1. **Given** o evento `6f1c…` já validado, **When** ele chega de novo, **Then** não há resultado novo, e o contador de repetidos aumenta em 1.
2. **Given** o mesmo `eventId` duas vezes no mesmo lote, **Then** só um é validado.
3. **Given** o banco de idempotência fora do ar, **Then** o lote é validado assim mesmo, e a tabela de resultados deduplica pelo `trace_id` ([ADR-004](../../docs/05-adr/ADR-004-clickhouse-e-estado.md), Consequências).

### User Story 2 - Amostras limitadas por erro e hora no ambiente (Priority: P1)

Como analista, quero o payload mascarado de algumas respostas inválidas para investigar, sem guardar todas: até `amostrasPorErro` (padrão 5, de 1 a 10) por papel × contraparte × endpoint × campo × tipo, por hora, no ambiente inteiro ([RN43](../../docs/01-requisitos/regras-de-negocio.md#rn43)). Também quero até 50 `x-fapi-interaction-id` por erro e hora ([RN29](../../docs/01-requisitos/regras-de-negocio.md#rn29)).

**Acceptance Scenarios**:

1. **Given** o limite de 5 e duas instâncias do validador, **When** 20 respostas têm o mesmo erro na mesma hora, **Then** existem 5 amostras desse erro nessa hora.
2. **Given** 60 respostas com o mesmo erro na mesma hora, **Then** 50 `x-fapi-interaction-id` ficam guardados para esse erro e essa hora.
3. **Given** uma resposta inválida com `cpfNumber` no corpo, **Then** o documento não aparece na amostra gravada.

### User Story 3 - Log de ingestão (Priority: P2)

Como operador, quero um registro de cada evento recebido, aceito ou recusado, com lote, produtor, `eventId` e motivo, só com metadados, por 30 dias ([RN44](../../docs/01-requisitos/regras-de-negocio.md#rn44), [modelo de dados](../../docs/04-dados/modelo-de-dados.md)).

**Acceptance Scenarios**:

1. **Given** um lote com um evento aceito e um recusado, **Then** o log de ingestão tem dois registros, um aceito e um recusado com o motivo.
2. **Given** um lote sem credencial, **Then** nada é gravado no log.

### User Story 4 - Taxa por produtor (Priority: P2)

Como operador, quero que um produtor acima da taxa receba 429 com `Retry-After`, sem derrubar o ingestor para os outros ([RN11](../../docs/01-requisitos/regras-de-negocio.md#rn11), [UC01](../../docs/01-requisitos/casos-de-uso/README.md#uc01), fluxo de sobrecarga).

**Acceptance Scenarios**:

1. **Given** a taxa de 10 eventos por segundo, com rajada de 20, **When** o produtor manda 20 eventos e, no mesmo segundo, mais 10, **Then** o segundo lote recebe 429 com `Retry-After`, e nenhum evento dele é aceito.
2. **Given** outro produtor dentro da taxa, **Then** ele segue com 202.

### User Story 5 - Ambiente local completo (Priority: P3)

Como engenheiro, quero subir o Validador MQD sozinho, com docker compose (ingestor, worker, API, Redpanda, ClickHouse e Redis), e ter testes de integração com Testcontainers ([RNF11](../../docs/01-requisitos/requisitos.md#rnf11)).

**Acceptance Scenarios**:

1. **Given** `docker compose up` no repositório, **When** um lote é enviado ao ingestor, **Then** a validação aparece na API.

### Edge Cases

- Lote em que todos os eventos são recusados: 202, e o log de ingestão tem só recusas.
- O log fora do ar: 503 com `Retry-After`, nenhum evento aceito e nenhum registro no log de ingestão (ele também vai pelo log).
- A cota do Redis fora do ar: nenhuma amostra é gravada no lote (falha fechada, por ser dado pessoal mascarado); a validação segue.
- Um `paginacao.concluida` repetido também é descartado pelo `eventId`.
- O evento só é marcado como visto depois da gravação: uma falha antes reprocessa o lote inteiro sem perder nada.
- Resposta válida não gera amostra ([modelo de dados](../../docs/04-dados/modelo-de-dados.md), "O que não é gravado").

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: O worker MUST descartar e contar o evento cujo `eventId` já foi gravado, e MUST marcar o `eventId` como visto só depois da gravação, com validade igual à retenção do log mais 1 dia.
- **FR-002**: Sem o banco de idempotência, o worker MUST seguir validando, com aviso no log.
- **FR-003**: O worker MUST gravar o payload mascarado ([RN40](../../docs/01-requisitos/regras-de-negocio.md#rn40), [RN41](../../docs/01-requisitos/regras-de-negocio.md#rn41)) das respostas inválidas, dentro da cota de [RN43](../../docs/01-requisitos/regras-de-negocio.md#rn43), compartilhada entre instâncias, com retenção de 7 dias.
- **FR-004**: `amostrasPorErro` MUST aceitar só de 1 a 10.
- **FR-005**: O worker MUST guardar até 50 `x-fapi-interaction-id` por erro e hora ([RN29](../../docs/01-requisitos/regras-de-negocio.md#rn29)), com retenção de 90 dias.
- **FR-006**: O ingestor MUST registrar cada evento recebido no log de ingestão (lote, produtor, tipo, posição, `eventId`, aceito ou recusado, motivo, tamanho), sem o corpo, com retenção de 30 dias; o registro só é dado como feito junto com o 202.
- **FR-007**: O ingestor MUST limitar a taxa de eventos por produtor e responder 429 com `Retry-After` acima dela, sem aceitar nenhum evento do lote.
- **FR-008**: O produtor MUST ser identificado pela credencial; sem lista de produtores, o token de serviço vale como um produtor só.
- **FR-009**: O repositório MUST ter um docker compose que sobe o Validador MQD inteiro, e os testes de integração MUST usar Testcontainers para Redpanda, ClickHouse e Redis.
- **FR-010**: Os cenários "Evento repetido é descartado e contado" e "Amostras limitadas por erro e hora no ambiente" MUST rodar como testes de aceitação.

### Key Entities

- **Evento visto**: `eventId` com validade.
- **Amostra**: payload mascarado de uma resposta inválida, por erro e hora.
- **Interação por erro**: `x-fapi-interaction-id` de um erro numa hora.
- **Registro de ingestão**: metadados de um evento recebido.
- **Produtor**: quem envia, pela credencial, com a sua taxa.

## Success Criteria *(mandatory)*

- **SC-001**: Todos os cenários de ingestao.feature e mascaramento.feature passam, sem nenhum adiado.
- **SC-002**: O mesmo evento enviado duas vezes gera um resultado só.
- **SC-003**: Com duas instâncias, 20 respostas com o mesmo erro na mesma hora geram exatamente 5 amostras.
- **SC-004**: O Validador MQD sobe sozinho com um comando, e um lote enviado aparece na API em minutos.

## Assumptions

- A cota de amostras e a idempotência ficam no Redis, como no [ADR-004](../../docs/05-adr/ADR-004-clickhouse-e-estado.md), pendente da confirmação em [PA12](../../docs/01-requisitos/perguntas.md#pa12). No local, o ambiente do back-office reaproveita o Redis do Coletor, com prefixo próprio.
- O limite de taxa vale por instância do ingestor: o total do ambiente é a taxa × instâncias. A taxa padrão é de 10.000 eventos por segundo, com rajada de 2 segundos.
- O claim check (`bodyRef` em object storage) fica para quando o teste de carga pedir: hoje o corpo acima do limite da mensagem é recusado com motivo, como na spec 003.
- O MongoDB entra no compose na spec 006, com o primeiro estado (alertas e ciclo de vida).
- A amostra e a interação por erro usam a hora do `timestamp` da resposta, para o reprocessamento dar o mesmo resultado ([RNF06](../../docs/01-requisitos/requisitos.md#rnf06)).
