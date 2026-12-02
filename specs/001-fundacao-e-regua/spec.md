# Feature Specification: Fundação e régua

**Feature Branch**: `001-fundacao-e-regua` (o trabalho segue na branch atual do checkout)

**Created**: 2026-12-01

**Status**: Aprovada em 2026-12-01 pelo staff de engenharia

**Input**: User description: "Fundação e régua: solução .NET 10, CI com cobertura, specs oficiais fixadas por commit, conversão OpenAPI para JSON Schema, hash, avisos e tabela de tipos de erro oficiais. Usar docs/ e regua.feature. Nome curto: fundacao-e-regua"

**Origem em `docs/`**: [UC02](../../docs/01-requisitos/casos-de-uso/README.md#uc02), [RN01](../../docs/01-requisitos/regras-de-negocio.md#rn01) a [RN07](../../docs/01-requisitos/regras-de-negocio.md#rn07), [RN09](../../docs/01-requisitos/regras-de-negocio.md#rn09), [RN16](../../docs/01-requisitos/regras-de-negocio.md#rn16), [RN24](../../docs/01-requisitos/regras-de-negocio.md#rn24), [RNF09](../../docs/01-requisitos/requisitos.md#rnf09), [RNF11](../../docs/01-requisitos/requisitos.md#rnf11), [ADR-001](../../docs/05-adr/ADR-001-backend-dotnet-10.md), [ADR-002](../../docs/05-adr/ADR-002-regua-das-specs-por-commit.md), [ADR-007](../../docs/05-adr/ADR-007-gherkin-reqnroll.md), [PR07](../../docs/00-visao-geral/premissas.md#pr07), cenários de [regua.feature](../../docs/01-requisitos/gherkin/regua.feature).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Régua gerada das specs fixadas (Priority: P1)

Como engenheiro, quero que o Validador MQD gere a régua (um JSON Schema por endpoint × versão) das specs oficiais de `open-finance-specs`, no mesmo commit fixado pelo Simulador e pelo Coletor, sem nenhum schema escrito à mão ([RN01](../../docs/01-requisitos/regras-de-negocio.md#rn01), [ADR-002](../../docs/05-adr/ADR-002-regua-das-specs-por-commit.md)).

**Why this priority**: a validação (spec 002) e a fatia de ponta a ponta (spec 003) dependem da régua. O defeito injetado pelo Simulador só é medido com a régua que ele violou se os dois usarem o mesmo commit.

**Independent Test**: gerar a régua no commit fixado e conferir que toda operação `GET` com resposta 2xx `application/json` das specs tem schema, hash e versão da spec.

**Acceptance Scenarios**:

1. **Given** o arquivo de travamento aponta para o commit fixado e os hashes conferem, **When** a régua é gerada, **Then** todo endpoint `GET` com resposta 2xx `application/json` tem um schema, com `schema_hash` e versão da spec (regua.feature: "Toda operação GET de sucesso gera schema").
2. **Given** a régua gerada, **When** o exemplo de resposta de cada endpoint é validado, **Then** todos são `valid`, menos os da lista de exceções conhecidas, cada uma com motivo (regua.feature: "O exemplo oficial de cada endpoint é válido").
3. **Given** o mesmo commit, **When** a régua é gerada duas vezes, **Then** os hashes são iguais (regua.feature: "O hash é estável").
4. **Given** a régua empacotada, **When** o Validador MQD sobe sem acesso à rede, **Then** carrega a mesma régua, porque as specs vão dentro do pacote.

---

### User Story 2 - Conversão de OpenAPI 3.0 para JSON Schema como a do MQD oficial (Priority: P1)

Como analista de qualidade, quero que a conversão siga as regras documentadas (`$ref`, `nullable`, palavras-chave mantidas e descartadas, `format` só para `date` e `date-time`), para que um corpo seja reprovado pelos mesmos motivos do MQD oficial ([RN02](../../docs/01-requisitos/regras-de-negocio.md#rn02), [RN03](../../docs/01-requisitos/regras-de-negocio.md#rn03)).

**Why this priority**: uma conversão errada muda o veredito de todas as respostas. É o ponto mais sensível da paridade.

**Independent Test**: converter trechos de spec com cada construção (referência cíclica, `nullable`, `allOf`, `additionalProperties` declarado e ausente, `format: double`) e comparar com o JSON Schema esperado.

**Acceptance Scenarios**:

1. **Given** um schema com `$ref`, inclusive cíclico, **When** é convertido, **Then** as referências viram `$defs` e a conversão termina.
2. **Given** uma propriedade com `nullable: true`, **When** é convertida, **Then** o tipo aceita `null`.
3. **Given** um objeto sem `additionalProperties` na spec, **When** é convertido, **Then** campo extra é aceito; com `additionalProperties: false`, é recusado.
4. **Given** campos com `format: double`, `format: integer`, `format: date` e `format: date-time`, **When** são convertidos, **Then** só `date` e `date-time` viram regra.
5. **Given** `example`, `description`, `discriminator`, `readOnly` e extensões `x-*`, **When** o schema é convertido, **Then** nenhum deles aparece no resultado.

---

### User Story 3 - Avisos de conversão em lista fechada (Priority: P1)

Como engenheiro, quero que um `pattern` que não compila vire aviso com endpoint e campo, que a régua suba sem essa regra e que um aviso fora da lista aceita quebre o build ([RN04](../../docs/01-requisitos/regras-de-negocio.md#rn04)).

**Why this priority**: as specs oficiais têm expressões que não compilam em todo motor. Sem lista fechada, uma regra some em silêncio a cada versão.

**Independent Test**: gerar a régua no commit fixado e conferir que os avisos batem com a lista aceita; acrescentar um `pattern` inválido num trecho de teste e conferir que o build falha nomeando endpoint e campo.

**Acceptance Scenarios**:

1. **Given** um `pattern` que não compila, **When** a régua é gerada, **Then** sai um aviso com endpoint e campo, e a regra é ignorada.
2. **Given** um aviso que não está na lista aceita, **When** o teste da régua roda, **Then** falha com o endpoint e o campo do aviso (regua.feature: "Aviso novo bloqueia a ativação", na forma do teste da régua; a ativação pela API fica para depois).

---

### User Story 4 - Escolha do schema por template e versão, com escopo oficial (Priority: P1)

Como worker de validação, quero buscar o schema pelo template e pela versão maior da URL, usando a versão de spec mais recente do commit, saber se o endpoint está no escopo oficial e saber quando não há schema ([RN06](../../docs/01-requisitos/regras-de-negocio.md#rn06), [RN07](../../docs/01-requisitos/regras-de-negocio.md#rn07), [RN16](../../docs/01-requisitos/regras-de-negocio.md#rn16)).

**Why this priority**: é o uso da régua em toda resposta validada.

**Independent Test**: consultar a régua com templates e versões conhecidos, com um template de outra versão maior e com um template fora da tabela oficial.

**Acceptance Scenarios**:

1. **Given** o commit traz duas versões de spec dentro da mesma versão maior, **When** chega `/open-banking/accounts/v2/accounts`, **Then** vale a mais recente (regua.feature: "Versões que convivem usam a mais recente").
2. **Given** um endpoint fora da tabela de endpoints validados pelo MQD oficial, **When** a régua é consultada, **Then** o schema vem marcado `fora_do_escopo_oficial` (regua.feature: "Endpoint fora da tabela oficial", na parte da régua).
3. **Given** um template ou uma versão sem schema, **When** a régua é consultada, **Then** a resposta é "sem schema", sem erro, para que a validação marque `no_schema`.

---

### User Story 5 - Tabela de tipos de erro oficiais (Priority: P2)

Como analista de qualidade, quero que cada palavra-chave do JSON Schema tenha o nome de erro usado pelo cliente oficial (`required`, `invalid_type`, `enum`, `pattern`, `format`, `string_gte`, `string_lte`, `number_gte`, `number_lte`, `array_min_items`, `array_max_items`, `additional_property_not_allowed` e demais), numa tabela que faz parte da régua e tem teste ([RN24](../../docs/01-requisitos/regras-de-negocio.md#rn24), [F16](../../docs/00-visao-geral/referencias.md#f16)).

**Why this priority**: os erros só chegam na spec 002, mas a tabela é parte da régua e precisa estar fechada antes.

**Independent Test**: conferir que toda palavra-chave que a régua mantém tem tipo oficial e que uma palavra-chave sem linha quebra o teste.

**Acceptance Scenarios**:

1. **Given** a tabela de equivalência, **When** o teste roda, **Then** toda palavra-chave mantida pela conversão tem um tipo oficial.
2. **Given** `minLength`, `maxLength`, `minimum`, `maximum`, `minItems`, `maxItems` e `additionalProperties`, **When** a tabela é consultada, **Then** devolve `string_gte`, `string_lte`, `number_gte`, `number_lte`, `array_min_items`, `array_max_items` e `additional_property_not_allowed`.

---

### User Story 6 - Fundação: solução, execução local e portões (Priority: P2)

Como engenheiro, quero a solução com os projetos do Validador MQD, os testes rodando num contêiner do SDK com Testcontainers e portões que bloqueiam o merge quando algo falha ([RNF09](../../docs/01-requisitos/requisitos.md#rnf09), [RNF11](../../docs/01-requisitos/requisitos.md#rnf11)).

**Why this priority**: é a base das histórias acima e das specs seguintes, mas sozinha não entrega comportamento.

**Independent Test**: rodar o script de portões numa máquina limpa e abrir uma mudança que derruba a cobertura do domínio.

**Acceptance Scenarios**:

1. **Given** o script de portões, **When** roda, **Then** confere formatação, análise estática com avisos como erro, hashes das specs, teste da régua, testes, cenários Gherkin e cobertura, e falha no primeiro portão quebrado.
2. **Given** uma mudança com cobertura do domínio abaixo de 100% ou total abaixo de 80%, **When** os portões rodam, **Then** falham.
3. **Given** um teste de integração e nenhuma infraestrutura disponível, **When** os portões rodam, **Then** o teste falha em vez de ser pulado.
4. **Given** um arquivo novo com o nome da instituição ou um termo proibido, **When** os portões rodam, **Then** a varredura de anonimato falha nomeando o arquivo.

---

### Edge Cases

- **Arquivo de travamento ausente ou malformado, ou commit inexistente:** o build falha antes de empacotar, nomeando o problema.
- **SHA-256 de um arquivo de spec divergente, faltando ou sobrando:** o build falha nomeando o arquivo.
- **Referência cíclica** (`$ref` que volta ao próprio schema): vira `$defs`, sem laço infinito.
- **Operação `GET` sem resposta 2xx `application/json`** (por exemplo, só `application/jwt`): não gera schema e não é erro.
- **Mesmo caminho em APIs diferentes** (`/accounts` em Contas e em Cartão de Crédito): cada um tem o seu schema, pela API e pela versão.
- **Campo string com `format: double`:** o formato é ignorado; o `pattern`, se houver, continua valendo.
- **Exemplo oficial inválido na própria spec:** entra na lista de exceções com motivo; uma exceção que passa a ser válida também quebra o teste, para a lista não envelhecer.

## Requirements *(mandatory)*

### Functional Requirements

**Specs fixadas**

- **FR-001**: O sistema MUST ler as specs oficiais de `open-finance-specs` no commit registrado num arquivo de travamento, começando pelo mesmo commit do Simulador e do Coletor (`7bdb9c1a6c4c265d7aabcdbc662f94c61718135e`) ([PR07](../../docs/00-visao-geral/premissas.md#pr07)).
- **FR-002**: O build MUST conferir o SHA-256 de cada arquivo de spec e falhar, nomeando o arquivo, se algum divergir, faltar ou sobrar.
- **FR-003**: A régua MUST ir dentro do pacote do Validador MQD, para subir sem rede ([C2](../../docs/02-arquitetura/c4/C2-conteineres.md)).
- **FR-004**: O arquivo de travamento MUST cobrir as famílias de dados, consentimento e recursos usadas pelo Simulador e pelo Coletor.

**Conversão e régua**

- **FR-005**: A régua MUST ter um JSON Schema por endpoint (template) × versão para toda operação `GET` com resposta 2xx `application/json` ([RN01](../../docs/01-requisitos/regras-de-negocio.md#rn01)).
- **FR-006**: A conversão MUST seguir [RN02](../../docs/01-requisitos/regras-de-negocio.md#rn02) e [RN03](../../docs/01-requisitos/regras-de-negocio.md#rn03), com o dialeto JSON Schema 2020-12.
- **FR-007**: Um `pattern` que não compila MUST virar aviso com endpoint e campo; a regra é ignorada e a régua sobe ([RN04](../../docs/01-requisitos/regras-de-negocio.md#rn04)).
- **FR-008**: A lista de avisos aceitos MUST ser versionada e fechada; aviso novo ou aviso aceito que sumiu quebra o teste da régua.
- **FR-009**: Cada schema MUST ter `schema_hash`: os 8 primeiros caracteres hexadecimais do SHA-256 do JSON Schema gerado, numa serialização canônica, para o mesmo commit dar sempre o mesmo hash ([RN05](../../docs/01-requisitos/regras-de-negocio.md#rn05)).
- **FR-010**: A régua MUST ter um identificador e expor o commit das specs, e cada schema, a versão da spec e o hash, para que todo resultado grave os três.
- **FR-011**: Dentro da mesma versão maior, MUST valer a versão de spec mais recente do commit ([RN06](../../docs/01-requisitos/regras-de-negocio.md#rn06)).
- **FR-012**: Cada schema MUST dizer se o endpoint está no escopo oficial, por um arquivo versionado copiado da tabela de endpoints validados pelo MQD oficial ([RN07](../../docs/01-requisitos/regras-de-negocio.md#rn07), [F12](../../docs/00-visao-geral/referencias.md#f12)).
- **FR-013**: Uma consulta por template e versão sem schema MUST devolver "sem schema", sem exceção ([RN16](../../docs/01-requisitos/regras-de-negocio.md#rn16)).
- **FR-014**: O exemplo de resposta de cada endpoint, quando a spec tiver um, MUST passar na régua, salvo exceção listada com motivo.

**Tipos de erro**

- **FR-015**: A régua MUST ter uma tabela de equivalência da palavra-chave do JSON Schema para o tipo de erro oficial do cliente oficial fixado (`v.2.3.3`) ([RN09](../../docs/01-requisitos/regras-de-negocio.md#rn09), [RN24](../../docs/01-requisitos/regras-de-negocio.md#rn24)).
- **FR-016**: Toda palavra-chave mantida pela conversão MUST ter linha na tabela, e um teste MUST falhar quando faltar.

**Fundação**

- **FR-017**: A solução MUST seguir os projetos do [C4](../../docs/02-arquitetura/c4/C4-codigo.md), nascendo nesta spec o domínio e a régua; os demais entram nas specs que os usam. Uma dependência fora da fronteira MUST ser apontada por teste de arquitetura.
- **FR-018**: Os portões MUST rodar num script único, num contêiner do SDK, com formatação, análise estática com avisos como erro, hashes, teste da régua, testes, cenários Gherkin, cobertura (100% no domínio e 80% no total) e varredura de anonimato ([RNF09](../../docs/01-requisitos/requisitos.md#rnf09)).
- **FR-019**: Os testes de integração MUST usar contêineres descartáveis e falhar, nunca pular, sem infraestrutura ([RNF11](../../docs/01-requisitos/requisitos.md#rnf11)).
- **FR-020**: Os cenários de [regua.feature](../../docs/01-requisitos/gherkin/regua.feature) desta spec MUST rodar como testes de aceitação, em português ([ADR-007](../../docs/05-adr/ADR-007-gherkin-reqnroll.md)).
- **FR-021**: Relógio MUST ser injetável desde a fundação.

### Key Entities

- **Travamento das specs**: repositório, commit fixado e SHA-256 de cada arquivo usado.
- **Régua**: identificador, commit das specs, versão do cliente oficial de referência, avisos e schemas.
- **Schema de endpoint**: template, versão maior, versão da spec, `schema_hash`, escopo oficial e o JSON Schema.
- **Aviso de conversão**: endpoint, campo, palavra-chave e motivo.
- **Equivalência de tipo**: palavra-chave do JSON Schema e tipo de erro oficial.
- **Exceção de exemplo**: endpoint e motivo pelo qual o exemplo oficial não passa.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% das operações `GET` 2xx `application/json` das specs fixadas têm schema, e 0 schemas são escritos à mão.
- **SC-002**: Gerar a régua duas vezes no mesmo commit dá 100% dos hashes iguais.
- **SC-003**: Um hash de spec adulterado ou um aviso novo quebram o build em 100% das tentativas.
- **SC-004**: 100% dos exemplos oficiais passam na régua, fora a lista de exceções, que fica abaixo de 10% dos endpoints.
- **SC-005**: Os templates da régua são os mesmos do catálogo do Coletor no mesmo commit, conferidos contra uma cópia de referência.
- **SC-006**: Um engenheiro novo roda todos os portões numa máquina limpa com um comando.
- **SC-007**: Nenhuma mudança entra com cobertura abaixo de 100% no domínio ou 80% no total.

## Assumptions

- **Ativação fica para depois.** Nesta spec, a régua empacotada é a única e vale como ativa. A comparação com a régua ativa, a ativação com autor e data e o cenário "Ativar não reescreve o passado" ([RN08](../../docs/01-requisitos/regras-de-negocio.md#rn08)) precisam do banco de estado e da API e entram na spec 007 (configuração). O cenário "Aviso novo bloqueia a ativação" é coberto aqui pelo teste da régua, que impede empacotar.
- A marca `fora_do_escopo_oficial` no resultado e a exclusão da prévia do IQD são da validação e dos indicadores (specs 002 e 006); aqui a régua só diz se o endpoint está no escopo.
- O repositório `open-finance-specs` é o mesmo do Simulador e do Coletor, e o download é feito como neles.
- A tabela de endpoints validados pelo MQD oficial ([F12](../../docs/00-visao-geral/referencias.md#f12)) é copiada para um arquivo versionado, com a data da captura e a fonte; até a conferência humana, vale o recorte de [RN07](../../docs/01-requisitos/regras-de-negocio.md#rn07) por família.
- A paridade com o cliente oficial em contêiner fica na spec 011. Aqui a tabela de tipos segue os nomes documentados em [F16](../../docs/00-visao-geral/referencias.md#f16).
- Não há CI remoto ainda: os portões rodam pelo script, como no Coletor.
