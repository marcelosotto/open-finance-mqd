# Feature Specification: Período das consultas

**Feature Branch**: `013-periodo-das-consultas` (o trabalho segue na branch atual do checkout)

**Created**: 2026-12-03

**Status**: Implementada em 2026-12-03

**Input**: Pedido do usuário: nas telas de consulta do MQD, cortar o tempo como no CloudWatch e no Dynatrace (últimos 5 min, 15 min, 1 h, um intervalo de data e hora), para uma massa de teste nova não se misturar com o passado. Hoje as instituições só aceitam o mês e o detalhe do erro conta desde o início.

**Origem em `docs/`**: [RN29](../../docs/01-requisitos/regras-de-negocio.md#rn29), [RN57](../../docs/01-requisitos/regras-de-negocio.md#rn57), [RN60](../../docs/01-requisitos/regras-de-negocio.md#rn60) a [RN62](../../docs/01-requisitos/regras-de-negocio.md#rn62) e o contrato [openapi/validador-mqd.yaml](../../openapi/validador-mqd.yaml).

## Clarifications

### Session 2026-12-03

- O seletor fica no back-office (atalhos relativos de 5 min a 30 dias, calendário, intervalo livre, setas e atualização automática). O MQD só precisa aceitar qualquer janela de até 90 dias e resolver a série por minuto.
- As validações já guardam o instante da resposta em milissegundos: o corte fino não pede tabela nova.
- A prévia do IQD segue mensal, porque o indicador oficial é medido por mês.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Instituições no período (Priority: P1)

Como analista, quero a nota de cada banco só nos últimos minutos, para ver o efeito da massa de teste que acabei de soltar.

**Acceptance Scenarios**:

1. **Given** respostas de um banco há 10 minutos, **When** peço as instituições com `de` e `ate` dos últimos 15 minutos, **Then** o banco aparece; com os últimos 5 minutos, não.
2. **When** informo só `de`, ou `de` depois de `ate`, ou mais de 90 dias, **Then** recebo 400.

### User Story 2 - Erro no período (Priority: P1)

Como analista, quero o detalhe do erro contado só no período: respostas, primeira e última vez, instituições afetadas e os exemplos.

**Acceptance Scenarios**:

1. **Given** um erro há 3 horas e de novo há 1 hora, **When** abro o erro com o período de 4 a 2 horas atrás, **Then** vejo 1 resposta e a primeira evidência daquela hora.
2. **When** o erro não ocorreu no período, **Then** recebo 404 "Erro sem ocorrência no período".

### User Story 3 - Série por minuto (Priority: P2)

**Acceptance Scenarios**:

1. **When** peço a conformidade com `granularidade=minuto`, **Then** recebo um ponto por minuto com resposta.

## Requirements *(mandatory)*

- **FR-001**: `GET /api/v1/instituicoes` MUST aceitar `de` e `ate`, juntos, de até 90 dias, no lugar de `mes`.
- **FR-002**: `GET /api/v1/erros/{chave}` MUST aceitar `de` e `ate` e contar respostas, ocorrências, primeira e última vez, instituições afetadas e exemplos só no período.
- **FR-003**: `GET /api/v1/indicadores/conformidade` MUST aceitar `granularidade=minuto`.

## Success Criteria *(mandatory)*

- **SC-001**: Uma massa de teste solta agora aparece sozinha nas telas do MQD com o período dos últimos 15 minutos.
