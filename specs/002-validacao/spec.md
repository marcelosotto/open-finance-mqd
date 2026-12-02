# Feature Specification: Validação

**Feature Branch**: `002-validacao` (o trabalho segue na branch atual do checkout)

**Created**: 2026-12-02

**Status**: Implementada em 2026-12-02

**Input**: User description: "Validação: UC03 com amostragem determinística e máscara, sem o corpus de paridade (spec 011). Usar docs/ e os .feature validacao-de-schema e mascaramento. Nome curto: validacao"

**Origem em `docs/`**: [UC03](../../docs/01-requisitos/casos-de-uso/README.md#uc03), [RN16](../../docs/01-requisitos/regras-de-negocio.md#rn16), [RN20](../../docs/01-requisitos/regras-de-negocio.md#rn20) a [RN28](../../docs/01-requisitos/regras-de-negocio.md#rn28), [RN40](../../docs/01-requisitos/regras-de-negocio.md#rn40) a [RN42](../../docs/01-requisitos/regras-de-negocio.md#rn42), [RN81](../../docs/01-requisitos/regras-de-negocio.md#rn81) (máscara), [RNF06](../../docs/01-requisitos/requisitos.md#rnf06), [RNF08](../../docs/01-requisitos/requisitos.md#rnf08), [RNF13](../../docs/01-requisitos/requisitos.md#rnf13), [ADR-005](../../docs/05-adr/ADR-005-paridade-e-regras-extras.md), [ADR-006](../../docs/05-adr/ADR-006-mascaramento-antes-de-gravar.md), [ADR-008](../../docs/05-adr/ADR-008-amostragem-deterministica.md), cenários de [validacao-de-schema.feature](../../docs/01-requisitos/gherkin/validacao-de-schema.feature) e [mascaramento.feature](../../docs/01-requisitos/gherkin/mascaramento.feature).

## Clarifications

### Session 2026-12-02

- Nenhuma pergunta ao usuário: a documentação aprovada responde o escopo. As escolhas técnicas que a documentação deixa abertas (como tratar `anyOf`/`oneOf` e o texto de "o que a régua pede") estão no [research](research.md) e são conferidas contra o cliente oficial na spec 011.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Veredito do corpo com a régua do MQD oficial (Priority: P1)

Como analista de qualidade, quero que cada resposta receba `valid` ou `invalid` pela régua da spec 001, com cada erro trazendo o tipo de erro oficial, a palavra-chave do JSON Schema e o campo normalizado como no oficial, para antecipar o que o IQD vai mostrar ([RN20](../../docs/01-requisitos/regras-de-negocio.md#rn20) a [RN24](../../docs/01-requisitos/regras-de-negocio.md#rn24)).

**Why this priority**: é o coração do Validador MQD. A fatia de ponta a ponta (spec 003) só grava o que esta história decide.

**Independent Test**: partir do exemplo válido de cada endpoint da régua, aplicar um defeito conhecido e conferir o veredito, o tipo, a palavra-chave e o campo.

**Acceptance Scenarios**:

1. **Given** uma resposta válida de `/open-banking/accounts/v2/accounts/{accountId}/transactions`, **When** um campo obrigatório é removido, um `amount` vira `"1500.5"`, `creditDebitType` vira `"C"`, `transactionDateTime` perde os milissegundos ou entra um campo onde a spec proíbe, **Then** o resultado é `invalid`, com o tipo, a palavra-chave e o campo da tabela de validacao-de-schema.feature ("Cada defeito vira o erro esperado").
2. **Given** uma resposta válida de `/open-banking/loans/v2/contracts/{contractId}/payments`, **When** `paidAmount` vira o número 10, **Then** há o erro `invalid_type` com a palavra-chave `type` ("Número onde a spec pede texto").
3. **Given** uma resposta que só viola o ramo `then` de um `if`, **When** é validada, **Then** o resultado é `valid` ([RN21](../../docs/01-requisitos/regras-de-negocio.md#rn21)).
4. **Given** um erro num item de lista fora de `data`, **When** o campo é normalizado, **Then** ele mantém o segmento numérico ([RN22](../../docs/01-requisitos/regras-de-negocio.md#rn22)).
5. **Given** um campo obrigatório ausente, **When** o campo é normalizado, **Then** o nome do campo ausente é acrescentado ao caminho do pai ([RN22](../../docs/01-requisitos/regras-de-negocio.md#rn22)).

---

### User Story 2 - Erros agrupados com evidência (Priority: P1)

Como analista de qualidade, quero que a mesma regra no mesmo campo vire uma linha só, com o número de ocorrências, um caminho real de exemplo, o valor encontrado já mascarado e o que a régua pede, para ler o erro sem abrir o corpo ([RN25](../../docs/01-requisitos/regras-de-negocio.md#rn25)).

**Why this priority**: sem o agrupamento, uma página de 1.000 transações com o mesmo defeito vira 1.000 linhas e esconde os outros erros.

**Independent Test**: validar uma página com 37 transações com o mesmo `amount` inválido e conferir 1 linha com 37 ocorrências.

**Acceptance Scenarios**:

1. **Given** 37 transações com `transactionAmount.amount` igual a `"1500.5"`, **When** a resposta é validada, **Then** há 1 linha de erro com 37 ocorrências, e o caminho de exemplo é de um dos 37 registros ("37 registros com o mesmo erro viram uma linha").
2. **Given** um erro em `pattern`, **When** a linha é montada, **Then** ela traz o valor encontrado e a expressão que a régua pede.

---

### User Story 3 - Respostas que não são validadas (Priority: P1)

Como analista de qualidade, quero que a resposta que não dá para validar receba `not_validated` com o motivo, e conte só na cobertura, nunca no IC, e que a validação nunca derrube o worker ([RN26](../../docs/01-requisitos/regras-de-negocio.md#rn26), [RN27](../../docs/01-requisitos/regras-de-negocio.md#rn27)).

**Why this priority**: um corpo estranho é o dado que o MQD mede; ele não pode virar exceção nem sumir.

**Independent Test**: passar um corpo que não é JSON, um endpoint sem schema, um corpo acima do limite, um evento sem corpo por tamanho e um schema que faz o validador falhar.

**Acceptance Scenarios**:

1. **Given** o corpo não é JSON, **When** é validado, **Then** o resultado é `not_validated` com `not_json`.
2. **Given** o endpoint não tem schema na régua, **When** é validado, **Then** o resultado é `not_validated` com `no_schema`.
3. **Given** um corpo de 3 MB e o limite de 2 MB, ou um evento que chegou sem corpo por tamanho, **When** é validado, **Then** o resultado é `not_validated` com `body_too_large`.
4. **Given** a resposta fica fora da amostra, **When** é avaliada, **Then** o resultado é `not_validated` com `sampled_out`.
5. **Given** o validador falha por um motivo interno, **When** a resposta é validada, **Then** o resultado é `not_validated` com `validator_error`, sem exceção para fora.

---

### User Story 4 - Amostragem determinística (Priority: P2)

Como engenheiro, quero escolher o percentual validado por papel e por classe de frequência, com 100% como padrão, e que a mesma resposta tenha sempre a mesma decisão, para que o reprocessamento dê o mesmo resultado ([RN28](../../docs/01-requisitos/regras-de-negocio.md#rn28), [ADR-008](../../docs/05-adr/ADR-008-amostragem-deterministica.md)).

**Why this priority**: o padrão é validar tudo; a amostragem só entra quando o custo pedir.

**Independent Test**: avaliar a mesma resposta duas vezes com 50% e conferir a mesma decisão; avaliar 10.000 respostas distintas e conferir uma fração perto de 50%.

**Acceptance Scenarios**:

1. **Given** a amostragem de 50% no papel `CLIENT`, **When** a mesma resposta é avaliada duas vezes, **Then** a decisão de validar é a mesma ("A amostragem é repetível").
2. **Given** nenhuma configuração, **When** qualquer resposta é avaliada, **Then** ela é validada.

---

### User Story 5 - Máscara antes de gravar (Priority: P1)

Como responsável por conformidade, quero que nenhum dado pessoal saia da validação sem máscara: o valor de exemplo de cada erro e o payload de amostra da resposta inválida já saem mascarados ([RN40](../../docs/01-requisitos/regras-de-negocio.md#rn40) a [RN42](../../docs/01-requisitos/regras-de-negocio.md#rn42), [ADR-006](../../docs/05-adr/ADR-006-mascaramento-antes-de-gravar.md)).

**Why this priority**: é o que a LGPD exige antes de qualquer gravação, e a spec 003 começa a gravar.

**Independent Test**: validar uma resposta inválida com `cpfNumber` igual a `"12345678901"` e procurar o valor em todo o resultado.

**Acceptance Scenarios**:

1. **Given** os valores da tabela de mascaramento.feature, **When** cada um é mascarado, **Then** o valor gravado é o da tabela ("Regra da máscara").
2. **Given** uma resposta inválida com `cpfNumber` igual a `"12345678901"`, **When** ela é validada, **Then** `"12345678901"` não aparece no resultado, nos erros nem no payload de amostra ("O documento nunca aparece em nenhuma saída", na parte desta spec).
3. **Given** uma configuração de máscara sem `companyCnpj`, **When** ela é montada, **Then** a mudança é recusada ("companyCnpj não sai da máscara").

---

### User Story 6 - Lista de endpoints não suportados (Priority: P3)

Como analista de qualidade, quero a lista dos endpoints que chegaram sem schema, com versão e contagem, como a `UnsupportedEndpoints` do relatório oficial ([RN16](../../docs/01-requisitos/regras-de-negocio.md#rn16)).

**Why this priority**: mostra onde a régua não cobre, mas não muda nenhum veredito.

**Independent Test**: validar 12 respostas de um endpoint sem schema na versão `v3` e conferir a lista.

**Acceptance Scenarios**:

1. **Given** 12 respostas de um endpoint sem schema, na versão `v3`, **When** a lista é montada, **Then** ela tem esse endpoint, `v3` e 12 ("Endpoint não suportado entra na lista").

---

### Edge Cases

- **Corpo vazio, `null` ou um texto JSON solto:** é JSON, então é validado; o schema reprova pelo tipo.
- **Corpo com BOM ou espaços em volta:** é JSON válido.
- **`additionalProperties` sem `false` na spec:** campo extra é aceito, como na régua da spec 001.
- **`anyOf`/`oneOf` sem nenhum ramo válido:** vira um erro na palavra-chave composta, e os erros dos ramos não entram ([research](research.md) R3).
- **Erro dentro de `if`, `then` ou `else`:** descartado em qualquer profundidade ([RN21](../../docs/01-requisitos/regras-de-negocio.md#rn21)).
- **Valor encontrado que é objeto ou lista:** sai em JSON compacto, mascarado por dentro e cortado num limite fixo.
- **Atributo mascarado com valor objeto ou lista:** todas as folhas são mascaradas.
- **Texto de 1 ou 2 caracteres num atributo mascarado:** vira só `*`, para não sobrar o valor inteiro.
- **Percentual de amostragem 0% ou 100%:** decide sem calcular o hash; valores fora de 0 a 100 são recusados na configuração.
- **Endpoint com schema, mas fora do escopo oficial:** é validado e o resultado diz `fora_do_escopo_oficial`, para os indicadores (spec 006) tirarem da prévia.

## Requirements *(mandatory)*

### Functional Requirements

**Veredito**

- **FR-001**: A validação MUST receber a resposta capturada (papel, endpoint, versão, classe de frequência, `fapiInteractionId`, corpo, tamanho do corpo e motivo de corpo ausente) e devolver um resultado, sem lançar exceção ([RN26](../../docs/01-requisitos/regras-de-negocio.md#rn26)).
- **FR-002**: O schema MUST ser escolhido na régua ativa pelo template e pela versão ([RN23](../../docs/01-requisitos/regras-de-negocio.md#rn23)); sem schema, o resultado é `not_validated` com `no_schema`.
- **FR-003**: Só o corpo MUST ser validado contra o JSON Schema, como erros da origem `schema` ([RN20](../../docs/01-requisitos/regras-de-negocio.md#rn20)).
- **FR-004**: Erros vindos de `if`, `then` e `else` MUST ser descartados ([RN21](../../docs/01-requisitos/regras-de-negocio.md#rn21)).
- **FR-005**: O campo MUST ser normalizado como em [RN22](../../docs/01-requisitos/regras-de-negocio.md#rn22): com `data` no caminho, sem os índices; em `required`, com o nome do campo ausente no fim.
- **FR-006**: Todo erro MUST ter o tipo de erro oficial da tabela de equivalência da régua e a palavra-chave ([RN24](../../docs/01-requisitos/regras-de-negocio.md#rn24)).
- **FR-007**: O resultado MUST ser `invalid` quando houver ao menos um erro, e `valid` sem nenhum.
- **FR-008**: O resultado MUST levar o identificador da régua, o `schema_hash`, a versão da spec, se o endpoint está no escopo oficial, a quantidade de registros de `data` e o custo da validação.

**Agrupamento**

- **FR-009**: Dentro da resposta, erros com a mesma origem, o mesmo campo e o mesmo tipo MUST virar uma linha com `ocorrencias` ([RN25](../../docs/01-requisitos/regras-de-negocio.md#rn25)).
- **FR-010**: Cada linha MUST guardar um caminho real de exemplo, o valor encontrado mascarado e o que a régua pede.

**Não validadas**

- **FR-011**: Um corpo que não é JSON MUST dar `not_json`.
- **FR-012**: Um corpo acima do limite (2 MB por padrão, configurável), ou um evento sem corpo por tamanho, MUST dar `body_too_large`, sem ler o corpo ([RN27](../../docs/01-requisitos/regras-de-negocio.md#rn27)).
- **FR-013**: Uma falha interna do validador MUST dar `validator_error`.
- **FR-014**: A ordem das decisões MUST ser: tamanho, amostragem, schema, JSON e validação, para que uma resposta fora da amostra nunca seja lida.

**Amostragem**

- **FR-015**: O percentual validado MUST ser configurável por papel e por classe de frequência, com 100% como padrão ([RN28](../../docs/01-requisitos/regras-de-negocio.md#rn28)).
- **FR-016**: A decisão MUST ser determinística, pelo hash do `fapiInteractionId`; fora da amostra, o resultado é `not_validated` com `sampled_out`.

**Máscara**

- **FR-017**: A lista de atributos mascarados MUST ter `companyCnpj` sempre, mais a lista configurável de [RN40](../../docs/01-requisitos/regras-de-negocio.md#rn40); uma configuração sem `companyCnpj` MUST ser recusada ([RN81](../../docs/01-requisitos/regras-de-negocio.md#rn81)).
- **FR-018**: A máscara MUST seguir [RN41](../../docs/01-requisitos/regras-de-negocio.md#rn41): texto com o primeiro e o último caractere e o resto em `*`; número `0`; booleano `false`.
- **FR-019**: O valor de exemplo de cada erro e o payload de amostra da resposta inválida MUST sair mascarados da validação, preservando o formato do corpo ([RN42](../../docs/01-requisitos/regras-de-negocio.md#rn42)).

**Endpoints não suportados**

- **FR-020**: O sistema MUST totalizar os resultados `no_schema` por endpoint e versão ([RN16](../../docs/01-requisitos/regras-de-negocio.md#rn16)).

**Testes**

- **FR-021**: Os cenários de validacao-de-schema.feature e mascaramento.feature desta spec MUST rodar como testes de aceitação; os que dependem de gravação, cota de amostras ou configuração pela API ficam etiquetados com a spec que os entrega.

### Key Entities

- **Resposta capturada**: o evento `resposta.capturada` do [contrato de entrada](../../docs/01-requisitos/contrato-de-entrada.md), com os campos que a validação usa.
- **Resultado da validação**: resultado (`valid`, `invalid`, `not_validated`), motivo, erros, régua, `schema_hash`, escopo oficial, registros, custo e payload de amostra mascarado.
- **Erro de qualidade**: origem, campo normalizado, tipo oficial, palavra-chave, ocorrências, caminho de exemplo, valor mascarado e o que a régua pede.
- **Configuração da validação**: limite do corpo, percentuais de amostragem e lista de máscara.
- **Endpoint não suportado**: endpoint, versão e contagem.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% dos defeitos da tabela de validacao-de-schema.feature dão o tipo, a palavra-chave e o campo esperados.
- **SC-002**: O exemplo oficial de 100% dos endpoints com exemplo, fora a lista de exceções da spec 001, dá `valid`.
- **SC-003**: Uma página de 1.000 transações é validada em até 150 ms quando válida e em até 400 ms quando inválida ([RNF13](../../docs/01-requisitos/requisitos.md#rnf13)).
- **SC-004**: A mesma resposta com a mesma régua e a mesma configuração dá o mesmo resultado em 100% das repetições ([RNF06](../../docs/01-requisitos/requisitos.md#rnf06)).
- **SC-005**: 0 ocorrências de um CPF de teste em qualquer campo do resultado de uma resposta inválida.
- **SC-006**: 0 exceções lançadas para fora da validação, com qualquer corpo.

## Assumptions

- **Fora desta spec:** gravar o resultado (spec 003), as regras de cabeçalho e de janela de datas e as regras entre páginas (spec 004), a cota de amostras por erro e hora no ambiente ([RN43](../../docs/01-requisitos/regras-de-negocio.md#rn43), spec 005), a lista de `x-fapi-interaction-id` por erro ([RN29](../../docs/01-requisitos/regras-de-negocio.md#rn29), spec 006), a configuração com histórico pela API ([RN80](../../docs/01-requisitos/regras-de-negocio.md#rn80), spec 007) e o corpus de paridade com o cliente oficial (spec 011).
- O cenário "O documento nunca aparece em nenhuma saída" é coberto aqui no resultado da validação; logs, amostras gravadas e alertas entram nas specs que os criam.
- O cenário "Amostras limitadas por erro e hora no ambiente" fica etiquetado `@spec-005`.
- O cenário "companyCnpj não sai da máscara" é coberto pela recusa na montagem da configuração; a recusa pela API do back-office entra na spec 007.
- A configuração vem de arquivo ou de variáveis de ambiente até a spec 007.
- A validação recebe o corpo em bytes, como chega do log; a leitura do evento a partir do log é da spec 003.
