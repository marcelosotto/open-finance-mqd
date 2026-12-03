# Feature Specification: Retorno oficial e conciliação

**Feature Branch**: `009-retorno-oficial-e-conciliacao` (o trabalho segue na branch atual do checkout)

**Created**: 2026-12-02

**Status**: Implementada em 2026-12-02, com o formato provisório de [PA02](../../docs/01-requisitos/perguntas.md#pa02)

**Input**: User description: "Retorno oficial e conciliação: UC09 e UC10, carga de tickets e IQD, IR e itens de calibragem. Usar docs/ e conciliacao.feature. Nome curto: retorno-oficial-e-conciliacao"

**Origem em `docs/`**: [UC09](../../docs/01-requisitos/casos-de-uso/README.md#uc09), [UC10](../../docs/01-requisitos/casos-de-uso/README.md#uc10), [RN53](../../docs/01-requisitos/regras-de-negocio.md#rn53), [RN70](../../docs/01-requisitos/regras-de-negocio.md#rn70) a [RN72](../../docs/01-requisitos/regras-de-negocio.md#rn72), [RN74](../../docs/01-requisitos/regras-de-negocio.md#rn74), [PA02](../../docs/01-requisitos/perguntas.md#pa02), [PA10](../../docs/01-requisitos/perguntas.md#pa10), o [modelo de dados](../../docs/04-dados/modelo-de-dados.md), a [sequência 05](../../docs/03-design/sequencia/05-conciliacao.md), o contrato [openapi/validador-mqd.yaml](../../openapi/validador-mqd.yaml) e os cenários de [conciliacao.feature](../../docs/01-requisitos/gherkin/conciliacao.feature).

## Clarifications

### Session 2026-12-02

- O usuário pediu para seguir com todas as specs restantes ("Faça tudo"). [PA02](../../docs/01-requisitos/perguntas.md#pa02) segue pendente: vale a proposta de carga manual pelo back-office, com um formato provisório em CSV ([research R1](research.md)). Quando chegar o exemplo anonimizado, só o leitor do arquivo muda.
- O IR conta só os tickets já decididos (resolvidos ou com o prazo vencido); um ticket aberto dentro do prazo ainda não entra ([research R4](research.md)).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Registrar o retorno como veio (Priority: P1)

Como conformidade, quero enviar o arquivo dos tickets semanais ou do IQD mensal e que o MQD o guarde sem alteração, sem permitir edição, e recuse um arquivo fora do formato sem gravar nada ([UC09](../../docs/01-requisitos/casos-de-uso/README.md#uc09), [RN70](../../docs/01-requisitos/regras-de-negocio.md#rn70)).

**Acceptance Scenarios**:

1. **When** Sílvia registra o arquivo do IQD de outubro, **Then** o arquivo é guardado sem alteração e não é possível editá-lo.
2. **When** Sílvia envia um arquivo fora do formato esperado, **Then** nada é gravado.
3. **When** o mesmo arquivo é enviado de novo, **Then** ele é recusado como repetido.

### User Story 2 - Ticket ligado ao erro interno e IR (Priority: P1)

Como conformidade, quero cada ticket ligado ao erro interno equivalente (endpoint × campo × tipo), com o prazo, e o IR da prévia calculado dos tickets ([RN71](../../docs/01-requisitos/regras-de-negocio.md#rn71), [RN53](../../docs/01-requisitos/regras-de-negocio.md#rn53)).

**Acceptance Scenarios**:

1. **Given** um ticket de `pattern` em `data.transactionAmount.amount` de contas e um erro interno com o mesmo endpoint, campo e tipo, **When** o ticket é registrado, **Then** ele fica ligado ao erro interno.
2. **Given** dois tickets de cartões no mês, um resolvido no prazo e outro com o prazo vencido sem resolução, **Then** o IR de cartões na prévia é 0,5, sem o aviso "IR não informado".

### User Story 3 - Conciliar a prévia com o oficial (Priority: P1)

Como conformidade, quero comparar IC, IQF e IQD da prévia com o oficial por família, gravar a diferença e abrir item de calibragem acima de 1 ponto percentual no IC e item de investigação para ticket sem erro interno ([UC10](../../docs/01-requisitos/casos-de-uso/README.md#uc10), [RN72](../../docs/01-requisitos/regras-de-negocio.md#rn72)).

**Acceptance Scenarios**:

1. **Given** o IC oficial de contas em outubro igual a 0,962 e o da prévia igual a 0,968, **When** a conciliação roda, **Then** a diferença é 0,6 ponto e nenhum item de calibragem abre.
2. **Given** o IC oficial de cartões igual a 0,940 e o da prévia igual a 0,965, **When** a conciliação roda, **Then** abre um item de calibragem da régua para cartões.
3. **Given** um ticket sem erro interno equivalente, **When** a conciliação roda, **Then** abre um item de investigação.

### Edge Cases

- Uma família no oficial sem tráfego na prévia fica com a diferença nula e abre item de calibragem, porque a régua não viu o que o oficial viu.
- Rodar a conciliação de novo no mesmo mês troca a conciliação e não repete itens já abertos.
- Um ticket que reaparece num arquivo seguinte é atualizado pelo código (por exemplo, com a data da resolução).
- Arquivo acima de 5 MB é recusado.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: `POST /api/v1/retornos-oficiais` MUST aceitar o arquivo de tickets ou de IQD, conferir o formato e guardar o arquivo original, imutável, com o SHA-256; um formato desconhecido MUST ser recusado com 422 sem gravar nada ([RN70](../../docs/01-requisitos/regras-de-negocio.md#rn70)).
- **FR-002**: O retorno guardado MUST NOT ser editado nem apagado pela API (405); `GET /api/v1/retornos-oficiais/{id}/arquivo` MUST devolver os bytes como vieram.
- **FR-003**: Cada ticket MUST ficar ligado aos erros internos do papel `SERVER` com o mesmo endpoint, campo e tipo, com o prazo e a resolução ([RN71](../../docs/01-requisitos/regras-de-negocio.md#rn71)).
- **FR-004**: A prévia do IQD MUST usar o IR dos tickets da família no mês; sem ticket decidido, IR 1 com o aviso ([RN53](../../docs/01-requisitos/regras-de-negocio.md#rn53)).
- **FR-005**: O registro do IQD do mês MUST rodar a conciliação: IC, IQF e IQD da prévia contra o oficial, por família, com a diferença gravada; `POST /api/v1/conciliacoes/{mes}` MUST rodá-la de novo e `GET` lê-la ([RN72](../../docs/01-requisitos/regras-de-negocio.md#rn72)).
- **FR-006**: A conciliação MUST abrir item de calibragem da régua por família com diferença de IC acima de 1 ponto percentual e item de investigação por ticket do mês sem erro interno.
- **FR-007**: A exportação de evidência MUST trazer os tickets ligados aos erros da família ([RN74](../../docs/01-requisitos/regras-de-negocio.md#rn74)).
- **FR-008**: Toda carga e toda conciliação MUST ficar no histórico ([RN82](../../docs/01-requisitos/regras-de-negocio.md#rn82)).
- **FR-009**: Os cenários de conciliacao.feature MUST rodar como testes de aceitação.

### Key Entities

- **Retorno oficial**: tipo, período, arquivo original, SHA-256, quem registrou e quando.
- **Ticket**: código, família, endpoint, campo, tipo, emissão, prazo, resolução, erros internos ligados.
- **Conciliação**: mês, por família IC, IQF e diferença, o IQD dos dois lados.
- **Item**: calibragem (família) ou investigação (ticket), com a situação.

## Success Criteria *(mandatory)*

- **SC-001**: Todos os cenários de conciliacao.feature passam.
- **SC-002**: O arquivo devolvido tem o mesmo SHA-256 do enviado.
- **SC-003**: A diferença do exemplo de [UC10](../../docs/01-requisitos/casos-de-uso/README.md#uc10) sai com 0,6 ponto.

## Assumptions

- O formato provisório (research R1) vale até o exemplo anonimizado de [PA02](../../docs/01-requisitos/perguntas.md#pa02).
- O retorno, os tickets, as conciliações e os itens ficam no MongoDB, sem expiração ([RN44](../../docs/01-requisitos/regras-de-negocio.md#rn44)).
- A tolerância de 1 ponto percentual vem de [PA10](../../docs/01-requisitos/perguntas.md#pa10).
