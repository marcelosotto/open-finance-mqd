# Feature Specification: Instituição própria

**Feature Branch**: `014-instituicao-propria` (o trabalho segue na branch atual do checkout)

**Created**: 2026-12-03

**Status**: Implementada em 2026-12-03

**Input**: Pedido do usuário: ligar a prévia do IQD usando um dos bancos da coleta como a própria instituição. Em homologação, esse banco aponta para os endpoints de verdade, e a biblioteca de captura das APIs gera o tráfego `SERVER`; no ambiente local, o Simulador faz esse papel. A coleta continua mandando as mesmas respostas como `CLIENT`, e a instituição não pode se avaliar como se fosse outra.

**Origem em `docs/`**: [RN15](../../docs/01-requisitos/regras-de-negocio.md#rn15), [RN57](../../docs/01-requisitos/regras-de-negocio.md#rn57), [RN58](../../docs/01-requisitos/regras-de-negocio.md#rn58) (nova) e [RN65](../../docs/01-requisitos/regras-de-negocio.md#rn65) (A4).

## Clarifications

### Session 2026-12-03

- Q: Onde a própria instituição sai da visão de cliente: no MQD ou no Coletor? → A: No MQD (decisão do usuário), por configuração; as respostas continuam gravadas e o Coletor não muda.
- Q: Quem gera o `SERVER` no ambiente local? → A: O Simulador (decisão do usuário), como a biblioteca de captura faria; em homologação, a biblioteca de verdade.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Outras instituições sem a própria (Priority: P1)

Como analista, quero o painel das outras instituições sem a minha, mesmo quando a coleta busca os meus dados.

**Acceptance Scenarios**:

1. **Given** respostas `CLIENT` da própria instituição e de outra, **When** a própria está configurada, **Then** o painel, a conformidade `CLIENT` e a lista de erros mostram só a outra.
2. **When** a configuração está vazia, **Then** nada sai.

## Requirements *(mandatory)*

- **FR-001**: `Mqd__Indicadores__InstituicaoPropria` MUST tirar as linhas `CLIENT` com essa contraparte das leituras dos indicadores (painel, conformidade, A4) e da lista de erros.
- **FR-002**: As respostas MUST continuar gravadas; o `SERVER` não muda.

## Success Criteria *(mandatory)*

- **SC-001**: Com o banco do Simulador que faz o papel da instituição, a T12 não mostra a própria instituição, e a prévia do IQD mostra a qualidade dela.
