# Feature Specification: API do back-office

**Feature Branch**: `010-api-do-back-office` (o trabalho segue na branch atual do checkout)

**Created**: 2026-12-02

**Status**: Implementada em 2026-12-02

**Input**: User description: "API do back-office: contrato openapi/validador-mqd.yaml, só o BFF chama, cabeçalhos no histórico, ETag e If-Match, problem+json, busca por pseudônimo em busca_validacoes, corpo mascarado sob demanda, corpo bruto desligado por chave de implantação, sondas de saúde. Usar docs/, ADR-009 e api-do-back-office.feature. Nome curto: api-do-back-office"

**Origem em `docs/`**: [ADR-009](../../docs/05-adr/ADR-009-api-para-o-back-office.md), [RN11](../../docs/01-requisitos/regras-de-negocio.md#rn11), [RN17](../../docs/01-requisitos/regras-de-negocio.md#rn17), [RN18](../../docs/01-requisitos/regras-de-negocio.md#rn18), [RN44](../../docs/01-requisitos/regras-de-negocio.md#rn44) a [RN46](../../docs/01-requisitos/regras-de-negocio.md#rn46), [RN81](../../docs/01-requisitos/regras-de-negocio.md#rn81) a [RN84](../../docs/01-requisitos/regras-de-negocio.md#rn84), [RNF14](../../docs/01-requisitos/requisitos.md#rnf14), o [modelo de dados](../../docs/04-dados/modelo-de-dados.md) (`busca_validacoes`), o contrato [openapi/validador-mqd.yaml](../../openapi/validador-mqd.yaml) e os cenários de [api-do-back-office.feature](../../docs/01-requisitos/gherkin/api-do-back-office.feature).

## Clarifications

### Session 2026-12-02

- O usuário pediu para seguir com todas as specs restantes ("Faça tudo"). As escolhas abertas estão no [research](research.md): o `X-Correlation-Id` ausente é gerado, a busca passa pela tabela `busca_validacoes` e o Swagger UI segue o padrão dos outros módulos.
- Grande parte do contrato já foi entregue pelas specs 003 a 009 (ETag, If-Match, problem+json, configuração, corpo mascarado, sondas). Esta spec fecha o que falta e roda o api-do-back-office.feature inteiro.
- [PA04](../../docs/01-requisitos/perguntas.md#pa04) segue pendente: a gravação de pseudônimos e o corpo bruto continuam atrás das chaves de implantação, desligadas por padrão.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Só o BFF, com quem pediu em todo pedido (Priority: P1)

Como BFF, quero que a API só me aceite com o token de serviço e exija quem pede (`X-Usuario`, `X-Perfil`) em todo pedido, com o `X-Correlation-Id` ([RN82](../../docs/01-requisitos/regras-de-negocio.md#rn82)).

**Acceptance Scenarios**:

1. **Given** um pedido sem token de serviço, **When** ele chega em `GET /api/v1/alertas`, **Then** a resposta é 401 em `application/problem+json`.
2. **Given** um pedido sem `X-Usuario` ou com um `X-Perfil` fora da lista, **Then** a resposta é 400; sem `X-Correlation-Id`, a API gera um e o devolve.
3. **Given** "ana" com o motivo "ajuste do semáforo" e o aprovador "bruno", **When** ela troca a seção `semaforo` com o `If-Match` atual, **Then** o histórico tem "ana", "bruno", o motivo, o antes e o depois.

### User Story 2 - Busca por pseudônimo sem o hash no log (Priority: P1)

Como atendimento, quero buscar as validações pelo `documentHash` ou `accountHash` no corpo do `POST`, sem que o hash vá para o log, com a busca no histórico pelo tipo de critério e o número de linhas ([RN84](../../docs/01-requisitos/regras-de-negocio.md#rn84), [RN17](../../docs/01-requisitos/regras-de-negocio.md#rn17), [RN18](../../docs/01-requisitos/regras-de-negocio.md#rn18)).

**Acceptance Scenarios**:

1. **Given** uma validação com `documentHash` conhecido, gravada há 10 dias, **When** o BFF busca por esse hash, **Then** a validação volta, o log da aplicação não tem o hash e o histórico registra a busca com o tipo de critério, sem o hash.
2. **Given** a gravação de pseudônimos desligada, **When** o BFF busca por `documentHash` ou `accountHash`, **Then** a resposta é 422 com o tipo `criterio-indisponivel`.
3. **Given** validações de `accounts` e de `credit-cards-accounts` do mesmo cliente, **When** o BFF busca pelo `accountHash` da conta, **Then** voltam só as de `accounts`.

### User Story 3 - Corpo bruto com justificativa (Priority: P2)

Como engenharia, quero o corpo sem máscara só com a chave de implantação ligada, o perfil `engenharia` e uma justificativa, com o acesso no histórico antes da leitura do log ([RN46](../../docs/01-requisitos/regras-de-negocio.md#rn46)).

**Acceptance Scenarios**:

1. **Given** o acesso desligado, **When** o BFF pede o corpo bruto com justificativa, **Then** 403 com o tipo `corpo-bruto-desligado`.
2. **Given** o acesso ligado, **When** o pedido vem com `X-Perfil` igual a `atendimento`, **Then** 403.
3. **Given** o acesso ligado, **When** o pedido vem com `engenharia` e uma justificativa, **Then** o histórico tem o acesso com o `acessoId` e a justificativa antes da leitura do log, e o corpo volta sem máscara.

### User Story 4 - O resto do contrato (Priority: P2)

Como BFF, quero as escritas com `If-Match` (428 sem, 412 com versão velha), os limiares recusados com 422 por campo, a retenção só de leitura (405), o corpo mascarado do log com `no-store` e 410 depois da retenção, o campo opcional desconhecido de uma MINOR mais nova aceito e o Swagger UI em `/swagger`.

**Acceptance Scenarios**: os cenários de RN83, RN81, RN44, RN11 e RN45 de [api-do-back-office.feature](../../docs/01-requisitos/gherkin/api-do-back-office.feature).

### Edge Cases

- O hash nunca vai para a URL, para o log nem para o histórico; o histórico guarda só o tipo do critério e quantas linhas voltaram.
- A busca por pseudônimo com a gravação desligada não grava nada no histórico.
- O corpo bruto pedido depois da retenção do log responde 410, já com o acesso registrado.
- Um corpo bruto sem `acessoId` em UUID ou com justificativa fora de 10 a 1000 caracteres é 422, sem registro.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Toda rota de `/api/v1` MUST exigir o token de serviço (401), `X-Usuario` e `X-Perfil` em `atendimento`, `configuracao` ou `engenharia` (400); sem `X-Correlation-Id`, MUST gerar um e devolvê-lo na resposta ([RN82](../../docs/01-requisitos/regras-de-negocio.md#rn82)).
- **FR-002**: A busca por `documentHash`, `accountHash`, `consentId` ou `fapiInteractionId` MUST passar pela tabela `busca_validacoes`, com a janela de até 90 dias ([RNF14](../../docs/01-requisitos/requisitos.md#rnf14)).
- **FR-003**: Toda busca por pseudônimo MUST ficar no histórico com quem buscou, o tipo do critério e quantas linhas voltaram, sem o hash, e o hash MUST NOT ir para o log ([RN84](../../docs/01-requisitos/regras-de-negocio.md#rn84)).
- **FR-004**: Com `Mqd:AcessoAoCorpoBruto` ligado, `POST /api/v1/respostas/{id}/corpo-bruto` MUST exigir `X-Perfil: engenharia`, `X-Motivo`, `acessoId` em UUID e justificativa de 10 a 1000 caracteres, registrar o acesso no histórico antes de ler o log, responder sem máscara com `Cache-Control: no-store` e 410 depois da retenção ([RN46](../../docs/01-requisitos/regras-de-negocio.md#rn46)).
- **FR-005**: O módulo MUST publicar o contrato em `/swagger/validador-mqd.yaml` e o Swagger UI em `/swagger`.
- **FR-006**: Os cenários de api-do-back-office.feature MUST rodar como testes de aceitação.

### Key Entities

- **Acesso ao corpo bruto**: `acessoId` do BFF, quem, perfil, justificativa, chamado, a resposta pedida e quando.
- **Busca por pseudônimo**: quem, o tipo do critério, a janela e quantas linhas voltaram.

## Success Criteria *(mandatory)*

- **SC-001**: Todos os cenários de api-do-back-office.feature passam.
- **SC-002**: Nenhum log, URL ou histórico do teste da busca contém o hash buscado.
- **SC-003**: O BFF do ambiente local continua lendo a API do MQD sem mudança.

## Assumptions

- O BFF já envia `X-Usuario`, `X-Perfil` e `X-Correlation-Id` em todo pedido aos módulos; a exigência não muda o BFF.
- `busca_validacoes` é alimentada por uma visão materializada de `validacoes`, com a carga do que já estava gravado na migração.
