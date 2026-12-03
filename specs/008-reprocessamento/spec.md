# Feature Specification: Reprocessamento

**Feature Branch**: `008-reprocessamento` (o trabalho segue na branch atual do checkout)

**Created**: 2026-12-02

**Status**: Implementada em 2026-12-02

**Input**: User description: "Reprocessamento: UC11, releitura do log com outra régua e substituição dos resultados. Usar docs/ e reprocessamento.feature. Nome curto: reprocessamento"

**Origem em `docs/`**: [UC11](../../docs/01-requisitos/casos-de-uso/README.md#uc11), [RN44](../../docs/01-requisitos/regras-de-negocio.md#rn44), [RN76](../../docs/01-requisitos/regras-de-negocio.md#rn76), [RN77](../../docs/01-requisitos/regras-de-negocio.md#rn77), [RN08](../../docs/01-requisitos/regras-de-negocio.md#rn08), [RNF06](../../docs/01-requisitos/requisitos.md#rnf06), [ADR-003](../../docs/05-adr/ADR-003-ingestao.md), [ADR-004](../../docs/05-adr/ADR-004-clickhouse-e-estado.md), [sequência 03](../../docs/03-design/sequencia/03-troca-de-regua.md), o contrato [openapi/validador-mqd.yaml](../../openapi/validador-mqd.yaml), os cenários de reprocessamento de [reprocessamento.feature](../../docs/01-requisitos/gherkin/reprocessamento.feature) e o "Reprocessar não gera alerta" de [alertas.feature](../../docs/01-requisitos/gherkin/alertas.feature).

## Clarifications

### Session 2026-12-02

- O usuário pediu para seguir com todas as specs restantes ("Faça tudo"). As escolhas que as RNs deixam abertas estão no [research](research.md), como proposta do produto: onde ficam os resultados substituídos, como o período é achado no log e quem executa o pedido.
- [PA04](../../docs/01-requisitos/perguntas.md#pa04) segue pendente do jurídico; vale a proposta de 7 dias de corpo no log, que é a janela do reprocessamento.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Reprocessar um período com outra régua (Priority: P1)

Como operador, quero reler o log de um período, dentro da retenção, com uma régua escolhida, acompanhar o progresso e comparar os indicadores antes e depois ([UC11](../../docs/01-requisitos/casos-de-uso/README.md#uc11), [RN76](../../docs/01-requisitos/regras-de-negocio.md#rn76)).

**Acceptance Scenarios**:

1. **Given** resultados de 10/11 com a régua "a1b2c3d4", **When** Tiago reprocessa 10/11 com a régua "e5f6a7b8", **Then** os resultados novos gravam "e5f6a7b8", os antigos ficam marcados como substituídos e o IC de 10/11 usa "e5f6a7b8".
2. **Given** um pedido aceito, **When** o operador o acompanha, **Then** vê a situação, as respostas lidas e gravadas e o IC por endpoint antes e depois.

### User Story 2 - Fora da retenção (Priority: P1)

Como operador, quero que um período fora da retenção do log seja recusado ([RN76](../../docs/01-requisitos/regras-de-negocio.md#rn76)).

**Acceptance Scenarios**:

1. **Given** a retenção do log de 7 dias, **When** Tiago pede para reprocessar um dia de 20 dias atrás, **Then** o pedido é recusado.
2. **Given** uma régua fora do catálogo ou um período vazio ou no futuro, **Then** o pedido é recusado com o campo.

### User Story 3 - Sem alerta (Priority: P1)

Como engenheiro, quero que o reprocessamento não gere alerta nem conte como erro novo; ele muda só os indicadores e o ciclo de vida do período ([RN77](../../docs/01-requisitos/regras-de-negocio.md#rn77)).

**Acceptance Scenarios**:

1. **When** um período é reprocessado e mostra erros novos, **Then** nenhum alerta abre, e os erros que só o reprocessamento viu ficam ativos, não novos.

### Edge Cases

- O mesmo pedido em duas instâncias do worker: só uma o executa.
- Uma falha no meio deixa o pedido em "falhou", com o motivo; os lotes já gravados ficam com a régua nova, e um pedido novo do mesmo período termina o trabalho.
- O reprocessamento não grava amostras nem `x-fapi-interaction-id`: a evidência é a da validação original.
- Respostas fora do período, lidas no trecho do log, são puladas.
- Uma paginação só é reprocessada quando a primeira página foi reprocessada no mesmo pedido.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: `POST /api/v1/reprocessamentos` MUST aceitar um período dentro da retenção do corpo no log e uma régua do catálogo, com 202 e o id, e registrar o pedido no histórico ([RN76](../../docs/01-requisitos/regras-de-negocio.md#rn76), [RN82](../../docs/01-requisitos/regras-de-negocio.md#rn82)).
- **FR-002**: Um período fora da retenção, vazio, no futuro ou com régua desconhecida MUST ser recusado com 422 por campo.
- **FR-003**: O worker MUST reler do log as respostas do período, validar com a régua pedida e a configuração vigente e gravar os resultados com o novo `schema_hash` e o id do reprocessamento.
- **FR-004**: Os resultados antigos MUST ficar guardados, marcados como substituídos, com a régua antiga, a nova e o reprocessamento; os indicadores MUST usar os novos ([RN76](../../docs/01-requisitos/regras-de-negocio.md#rn76)).
- **FR-005**: O reprocessamento MUST NOT abrir alerta nem dar erro como novo ([RN77](../../docs/01-requisitos/regras-de-negocio.md#rn77)).
- **FR-006**: `GET /api/v1/reprocessamentos/{id}` MUST trazer a situação, o período, a régua, as respostas lidas e gravadas e o IC por endpoint antes e depois.
- **FR-007**: Os cenários de reprocessamento de reprocessamento.feature e o "Reprocessar não gera alerta" de alertas.feature MUST rodar como testes de aceitação.

### Key Entities

- **Pedido de reprocessamento**: período, régua, quem pediu, situação, progresso, IC antes e depois, motivo da falha.
- **Resultado substituído**: a linha antiga, a régua antiga e a nova, o reprocessamento e quando.

## Success Criteria *(mandatory)*

- **SC-001**: Todos os cenários de reprocessamento de reprocessamento.feature e o de alertas.feature passam.
- **SC-002**: Depois do reprocessamento, nenhuma resposta do período fica contada em dobro nos indicadores.
- **SC-003**: No ambiente local, o reprocessamento de um dia do Simulador termina com a régua nova em todos os resultados do dia.

## Assumptions

- O log é o dos tópicos do MQD no Kafka ([ADR-003](../../docs/05-adr/ADR-003-ingestao.md)); a retenção do corpo é a da seção `retencao`.
- O pedido fica no MongoDB e é executado por um worker; o estado do pedido não depende da API.
