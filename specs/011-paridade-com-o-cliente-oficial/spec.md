# Feature Specification: Paridade com o cliente oficial

**Feature Branch**: `011-paridade-com-o-cliente-oficial` (o trabalho segue na branch atual do checkout)

**Created**: 2026-12-03

**Status**: Implementada em 2026-12-03

**Input**: User description: "Paridade com o cliente oficial: corpus versionado (exemplos das specs e mutações) validado no Validador MQD e no cliente oficial fixado (v.2.3.3) em contêiner, com o mesmo veredito, campos e tipos de erro no CI. Usar docs/, ADR-001, ADR-005 e RNF05. Nome curto: paridade-com-o-cliente-oficial"

**Origem em `docs/`**: [RNF05](../../docs/01-requisitos/requisitos.md#rnf05), [PR02](../../docs/00-visao-geral/premissas.md#pr02), [RN09](../../docs/01-requisitos/regras-de-negocio.md#rn09), [RN20](../../docs/01-requisitos/regras-de-negocio.md#rn20) a [RN24](../../docs/01-requisitos/regras-de-negocio.md#rn24), [ADR-001](../../docs/05-adr/ADR-001-backend-dotnet-10.md), [ADR-005](../../docs/05-adr/ADR-005-paridade-e-regras-extras.md), os riscos [R01](../../docs/07-gerenciamento/riscos.md) e R11, a [estratégia de testes](../../docs/06-testes/estrategia-de-testes.md) e os cenários de [validacao-de-schema.feature](../../docs/01-requisitos/gherkin/validacao-de-schema.feature).

## Clarifications

### Session 2026-12-03

- O usuário perguntou por que a validação só fecha depois de um mês. A validação é imediata desde a spec 003; o mês é só a conciliação com o IQD oficial (spec 009). Esta spec existe para não depender desse mês para saber se a regra do MQD é igual à oficial.
- Go não entra no ambiente da empresa. O cliente oficial roda só para gerar o resultado esperado, numa máquina de desenvolvimento e em contêiner; o resultado fica gravado, e o CI só roda .NET ([research R5](research.md)).
- A suspeita era de que o cliente oficial não rodaria sem o servidor central. Ele roda contra um central falso: só fala HTTP com o proxy e não confere a assinatura do token ([research R1](research.md)).
- O usuário pediu para fazer tudo o que fosse preciso ("Faça tudo que precisa").

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Saber, antes do IQD, que a regra é a oficial (Priority: P1)

Como analista de qualidade, quero que cada resposta do corpus dê no MQD o mesmo veredito, os mesmos campos e os mesmos tipos de erro do cliente oficial fixado, para confiar na prévia sem esperar a conciliação do mês ([RNF05](../../docs/01-requisitos/requisitos.md#rnf05), [PR02](../../docs/00-visao-geral/premissas.md#pr02)).

**Acceptance Scenarios**:

1. **Given** o corpus versionado e o resultado gravado do cliente `v.2.3.3`, **When** os portões rodam, **Then** nenhum caso diverge do oficial no veredito, no campo ou no tipo.
2. **Given** um campo obrigatório removido de um registro de `data`, **Then** o MQD relata `required` no campo `data`, como o oficial.
3. **Given** o número 10 num campo de texto com `enum`, **Then** o MQD relata só `invalid_type`, como o oficial.

### User Story 2 - Regenerar o esperado sem Go no ambiente (Priority: P1)

Como engenharia, quero um comando que baixe a versão fixada do cliente oficial, rode o corpus nele em contêiner, sem o servidor central, e grave o resultado no repositório ([RN09](../../docs/01-requisitos/regras-de-negocio.md#rn09), [ADR-001](../../docs/05-adr/ADR-001-backend-dotnet-10.md)).

**Acceptance Scenarios**:

1. **When** a engenharia roda `bash tools/paridade/rodar-cliente-oficial.sh`, **Then** o corpus e o resultado do oficial são regravados em `tests/Paridade`, sem Go nem .NET instalados na máquina.
2. **Given** a régua embutida mudou, **When** os portões rodam sem regenerar, **Then** o teste de paridade falha e diz como regenerar.

### Edge Cases

- Um relatório do oficial que não fecha com as respostas do corpus, ou que traz um `x-fapi-interaction-id` fora dele, é recusado sem gravar nada.
- Uma descrição de erro do oficial fora dos modelos conhecidos vira o tipo `desconhecido: <descrição>` e aparece como divergência, em vez de passar calada.
- Endpoint sem exemplo montável fica fora do corpus com aviso; hoje são todos os 72 da régua.
- O corpus não grava textos de 5 mil caracteres por extenso: a mutação `alongar` os monta na hora.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: O corpus MUST nascer dos exemplos das specs travadas, uma base por endpoint da régua embutida, com mutações cegas de cada nó: remover cada campo, acrescentar um campo, trocar o tipo e o valor de textos, números, booleanos e listas ([research R2](research.md)).
- **FR-002**: O corpus MUST ficar versionado em `tests/Paridade/corpus.json`, com o `reguaId` e o commit das specs, e MUST NOT conter dado real.
- **FR-003**: O resultado do cliente oficial MUST ficar versionado em `tests/Paridade/resultado-do-oficial.json`, com a versão e o commit do cliente, o `reguaId` e, por caso, o veredito e os erros como o oficial relata (campo e descrição), sem tradução ([research R3](research.md)).
- **FR-004**: O teste de paridade MUST comparar, caso a caso, o conjunto campo × tipo da origem `schema` do MQD com o do oficial, traduzindo a descrição do oficial para o tipo pela tabela do gojsonschema ([research R4](research.md)).
- **FR-005**: O teste MUST falhar quando o corpus ou o resultado são de outra régua, quando o corpus gravado difere do que o gerador monta das specs, ou quando um caso diverge.
- **FR-006**: O campo de `required` e de `additionalProperties` MUST ser o do objeto pai, e o da raiz, `(root)`; um tipo errado MUST encerrar a avaliação do nó ([RN22](../../docs/01-requisitos/regras-de-negocio.md#rn22), [RN24](../../docs/01-requisitos/regras-de-negocio.md#rn24), [research R6](research.md)).
- **FR-007**: `tools/paridade/rodar-cliente-oficial.sh` MUST regenerar o corpus e o resultado com o cliente oficial em contêiner e um servidor central falso, sem Go nem .NET na máquina.
- **FR-008**: O CI MUST rodar a paridade dentro dos portões, sem baixar nem executar o cliente oficial.

### Key Entities

- **Base do corpus**: endpoint, versão da API e o corpo válido montado dos `example`.
- **Caso do corpus**: id, base, mutação (remover, definir ou alongar num ponteiro) e o `x-fapi-interaction-id` derivado do id.
- **Resultado do oficial**: versão e commit do cliente, `reguaId` e, por caso, o veredito e os erros (campo e descrição).

## Success Criteria *(mandatory)*

- **SC-001**: Os 8.397 casos do corpus (72 endpoints) dão o mesmo veredito, campo e tipo no MQD e no cliente `v.2.3.3`.
- **SC-002**: Regenerar o esperado leva um comando e menos de 10 minutos, sem ferramenta além do Docker e do Git.
- **SC-003**: O CI roda a paridade sem acesso à internet além do que os portões já usam.

## Assumptions

- Os schemas que o central falso entrega são os da régua embutida. A paridade cobre o motor e as regras do cliente oficial; a régua central, que não é pública, segue coberta pela conciliação mensal ([R01](../../docs/07-gerenciamento/riscos.md)).
- O cliente roda no modo `TRANSMITTER` com as taxas de validação em 101%; o modo e as taxas não mudam a validação do corpo.
- Uma nova versão do cliente oficial abre a revisão das regras de paridade ([RN09](../../docs/01-requisitos/regras-de-negocio.md#rn09)) e começa por rodar o script com a tag nova.
