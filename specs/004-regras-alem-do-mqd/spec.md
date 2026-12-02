# Feature Specification: Regras além do MQD

**Feature Branch**: `004-regras-alem-do-mqd` (o trabalho segue na branch atual do checkout)

**Created**: 2026-12-02

**Status**: Implementada em 2026-12-02

**Input**: User description: "Regras além do MQD: cabeçalho, janela de datas e regras entre páginas, com origem própria. Usar docs/ e os .feature regras-alem-do-mqd e regras-entre-paginas. Nome curto: regras-alem-do-mqd"

**Origem em `docs/`**: [UC03](../../docs/01-requisitos/casos-de-uso/README.md#uc03) (passo 4), [UC04](../../docs/01-requisitos/casos-de-uso/README.md#uc04), [RN30](../../docs/01-requisitos/regras-de-negocio.md#rn30) a [RN32](../../docs/01-requisitos/regras-de-negocio.md#rn32), [RN35](../../docs/01-requisitos/regras-de-negocio.md#rn35) a [RN37](../../docs/01-requisitos/regras-de-negocio.md#rn37), [ADR-005](../../docs/05-adr/ADR-005-paridade-e-regras-extras.md), [sequência 02](../../docs/03-design/sequencia/02-regras-entre-paginas.md), cenários de [regras-alem-do-mqd.feature](../../docs/01-requisitos/gherkin/regras-alem-do-mqd.feature) e [regras-entre-paginas.feature](../../docs/01-requisitos/gherkin/regras-entre-paginas.feature).

## Clarifications

### Session 2026-12-02

- O usuário aprovou seguir para a 004. Nenhuma pergunta necessária: as RNs fixam as regras; as escolhas técnicas estão no [research](research.md).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Cabeçalho `x-fapi-interaction-id` (Priority: P1)

Como analista de qualidade, quero um erro de origem `header` quando a resposta não devolve o `x-fapi-interaction-id` ou devolve outro, sem afetar o IC ([RN30](../../docs/01-requisitos/regras-de-negocio.md#rn30), [RN32](../../docs/01-requisitos/regras-de-negocio.md#rn32)).

**Acceptance Scenarios**:

1. **Given** a Instituição A enviou `abc`, **When** o Banco Alfa responde com `xyz`, **Then** há um erro de origem `header` ("Interaction id devolvido diferente").
2. **Given** uma resposta sem erro de schema e com erro de cabeçalho, **Then** ela conta como sem erro no IC e como com erro na conformidade ampliada ("Erro só de cabeçalho não derruba o IC").
3. **Given** o papel `SERVER` com o recebido vazio, **Then** não há erro: a instituição gerou o valor.

### User Story 2 - Janela de datas (Priority: P1)

Como analista de qualidade, quero um erro de origem `business` quando um registro de `data[]` traz data fora da janela pedida na query, comparando data-hora no dia de Brasília ([RN31](../../docs/01-requisitos/regras-de-negocio.md#rn31)).

**Acceptance Scenarios**:

1. **Given** `fromBookingDate=2026-11-01` e `toBookingDate=2026-11-10`, **When** um registro tem `transactionDateTime` `2026-11-12T15:00:00.000Z`, **Then** há um erro `business` em `data.transactionDateTime`.
2. **Given** `toBookingDate=2026-11-10`, **When** um registro tem `2026-11-11T02:30:00.000Z`, **Then** ele está dentro da janela, porque em Brasília ainda é dia 10.

### User Story 3 - Regras entre páginas (Priority: P1)

Como analista de qualidade, quero, ao fim de cada consulta paginada, os erros de `meta.totalRecords` diferente do entregue e de `transactionId` repetido entre páginas, no `trace_id` da primeira página ([UC04](../../docs/01-requisitos/casos-de-uso/README.md#uc04), [RN35](../../docs/01-requisitos/regras-de-negocio.md#rn35) a [RN37](../../docs/01-requisitos/regras-de-negocio.md#rn37)).

**Acceptance Scenarios**:

1. **Given** 3 páginas com 25, 25 e 10 registros e `meta.totalRecords` 61, **When** chega `paginacao.concluida`, **Then** há um erro `business` em `meta.totalRecords` com esperado 60.
2. **Given** `T1` nas páginas 1 e 2, **Then** há um erro `business` em `data.transactionId` com 1 ocorrência.
3. **Given** a primeira página com o trace `p1`, **When** há erro entre páginas, **Then** o erro é gravado no trace `p1`, e a validação dessa página passa a `invalid`, com a contagem de erros de negócio.
4. **Given** páginas coerentes, **Then** nenhum erro é gravado.

### Edge Cases

- Query sem nenhum dos pares: a regra de datas não avalia. Só um lado da janela: vale só esse lado.
- Data que não dá para ler, registro que não é objeto ou campo ausente: não é erro desta regra (o schema já mede o formato).
- `totalRecordsDeclared` nulo em todas as páginas (as transações de conta v2 não têm `meta.totalRecords`): a regra RN35 não avalia.
- O mesmo id repetido dentro de uma única página não é RN36, que é entre páginas.
- `paginacao.concluida` que chega antes da primeira página ser gravada: os erros saem com a hora do evento, e a linha da página não é regravada.
- Reprocessar o mesmo `paginacao.concluida` não conta em dobro: a contagem é gravada como valor, não somada.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: A validação MUST aplicar, depois do schema e só nas respostas validadas, as regras de cabeçalho ([RN30](../../docs/01-requisitos/regras-de-negocio.md#rn30)) e de janela de datas ([RN31](../../docs/01-requisitos/regras-de-negocio.md#rn31)), com as origens `header` e `business`.
- **FR-002**: Um erro de qualquer origem MUST deixar a resposta `invalid`; o IC MUST contar só a origem `schema` ([RN26](../../docs/01-requisitos/regras-de-negocio.md#rn26), [RN32](../../docs/01-requisitos/regras-de-negocio.md#rn32)).
- **FR-003**: Os pares de filtro MUST ser `fromBookingDate`/`toBookingDate` (`transactionDateTime`, `bookingDate`), `fromTransactionDate`/`toTransactionDate` (`transactionDateTime`, `transactionDate`) e `fromDueDate`/`toDueDate` (`dueDate`); data-hora em UTC MUST ser comparada no dia de Brasília.
- **FR-004**: O worker MUST ler também o tópico de `paginacao.concluida` e avaliar [RN35](../../docs/01-requisitos/regras-de-negocio.md#rn35) e [RN36](../../docs/01-requisitos/regras-de-negocio.md#rn36) a partir do resumo, sem os corpos.
- **FR-005**: Os erros entre páginas MUST ser gravados em `erros_validacao` no `trace_id` da primeira página, papel `CLIENT`, e a linha dessa página em `validacoes` MUST ser regravada com `erros_paginacao` e como `invalid` ([RN37](../../docs/01-requisitos/regras-de-negocio.md#rn37)).
- **FR-006**: A API MUST somar `erros_paginacao` em `errosNegocio`.
- **FR-007**: Os cenários dos dois `.feature` MUST rodar como testes de aceitação.

### Key Entities

- **Regra da resposta**: origem e avaliação sobre a resposta capturada e o corpo.
- **Paginação concluída**: o resumo de cada página (registros, total declarado, ids).
- **Erro de qualidade**: o mesmo da spec 002, com origem `header` ou `business`.

## Success Criteria *(mandatory)*

- **SC-001**: 100% dos cenários dos dois `.feature` passam.
- **SC-002**: Nenhuma resposta com erro só de `header` ou `business` conta como erro no IC.
- **SC-003**: Um `totalRecords` incoerente ligado no Simulador aparece na API em minutos.

## Assumptions

- O tipo de erro das regras extras não existe no oficial; os nomes são `interaction_id_ausente`, `interaction_id_divergente`, `fora_da_janela`, `total_records_divergente` e `transaction_id_repetido`.
- A taxa da conformidade ampliada e o semáforo são da spec 006; aqui o resultado e as contagens por origem já permitem calculá-la.
- O id repetido dentro da mesma página (defeito `transaction-id-repetido` do Simulador) não é regra documentada; entra só com uma RN nova e a ADR-005, se o staff de engenharia quiser.
