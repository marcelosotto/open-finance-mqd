# Feature Specification: Zoom da instituição

**Feature Branch**: `012-zoom-da-instituicao` (o trabalho segue na branch atual do checkout)

**Created**: 2026-12-03

**Status**: Implementada em 2026-12-03

**Input**: Pedido do usuário, pela sessão de documentação: a tela de detalhe de uma instituição, o "zoom" a partir de Outras instituições (T12 do back-office), para quem investiga por que a nota de um banco está ruim. A API precisa responder onde a nota cai, desde quando, por qual erro e com qual evidência.

**Origem em `docs/`**: [RN29](../../docs/01-requisitos/regras-de-negocio.md#rn29), [RN55](../../docs/01-requisitos/regras-de-negocio.md#rn55), [RN56](../../docs/01-requisitos/regras-de-negocio.md#rn56), [RN57](../../docs/01-requisitos/regras-de-negocio.md#rn57), [RN60](../../docs/01-requisitos/regras-de-negocio.md#rn60) a [RN62](../../docs/01-requisitos/regras-de-negocio.md#rn62), [RN65](../../docs/01-requisitos/regras-de-negocio.md#rn65) e o contrato [openapi/validador-mqd.yaml](../../openapi/validador-mqd.yaml).

## Clarifications

### Session 2026-12-03

- A conformidade e os erros já filtravam por contraparte; faltavam o agrupamento por família e por endpoint, o período e a ordem dos erros, a contraparte nos alertas e os limiares para a tela explicar a cor.
- "Quanto o erro tirou da nota" é o número de respostas com o erro (`respostas`), não as ocorrências: uma resposta com 37 registros errados tira uma resposta só do IC.
- A evidência para levar ao banco é montada na tela, com o erro, os `fapiInteractionId` e o corpo mascarado (M-05). A exportação de `/evidencias` segue sendo a da transmissora (`SERVER`, tickets).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Onde a nota cai (Priority: P1)

Como analista, quero a conformidade de um banco agrupada por família ou por endpoint no mês, com os limiares, para ver se o problema é geral ou de um endpoint só.

**Acceptance Scenarios**:

1. **Given** respostas de duas famílias da mesma transmissora, **When** peço `agrupar=family`, **Then** recebo uma linha por família com IC, conformidade ampliada e o semáforo, e os limiares (verde, amarelo, oficial, cobertura mínima, validadas mínimas).

### User Story 2 - Qual erro tirou mais da nota (Priority: P1)

Como analista, quero os erros do banco no mês, do que mais respostas tirou da nota para o que menos tirou.

**Acceptance Scenarios**:

1. **Given** um erro em 3 respostas e outro em 1 resposta no período, **When** peço `ordem=impacto` com `de` e `ate`, **Then** o primeiro vem antes, e ocorrências fora do período não contam.

### User Story 3 - Alertas do banco (Priority: P2)

**Acceptance Scenarios**:

1. **When** peço os alertas com `contraparte`, **Then** só vêm os alertas daquele banco.

## Requirements *(mandatory)*

- **FR-001**: `GET /api/v1/indicadores/conformidade` MUST aceitar `agrupar` (`family` ou `endpoint`) e devolver uma linha por grupo no período; sem ele, a série de antes.
- **FR-002**: A conformidade e as instituições MUST devolver `limiares` (RN55, RN56).
- **FR-003**: `GET /api/v1/erros` MUST aceitar `de`, `ate` e `ordem` (`recentes`, `impacto`).
- **FR-004**: `GET /api/v1/alertas` MUST aceitar `contraparte`.

## Success Criteria *(mandatory)*

- **SC-001**: Do banco vermelho na T12 até o erro e a resposta mascarada que derrubam a nota, sem sair do back-office.
