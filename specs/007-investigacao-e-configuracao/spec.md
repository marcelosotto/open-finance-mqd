# Feature Specification: Investigação e configuração

**Feature Branch**: `007-investigacao-e-configuracao` (o trabalho segue na branch atual do checkout)

**Created**: 2026-12-02

**Status**: Implementada em 2026-12-02

**Input**: User description: "Investigação e configuração: API de leitura, detalhe por interaction id, exportação de evidência e configuração com histórico. Usar docs/ e investigacao.feature. Nome curto: investigacao-e-configuracao"

**Origem em `docs/`**: [UC08](../../docs/01-requisitos/casos-de-uso/README.md#uc08), [UC12](../../docs/01-requisitos/casos-de-uso/README.md#uc12), [UC13](../../docs/01-requisitos/casos-de-uso/README.md#uc13), [RN08](../../docs/01-requisitos/regras-de-negocio.md#rn08), [RN25](../../docs/01-requisitos/regras-de-negocio.md#rn25), [RN28](../../docs/01-requisitos/regras-de-negocio.md#rn28), [RN29](../../docs/01-requisitos/regras-de-negocio.md#rn29), [RN40](../../docs/01-requisitos/regras-de-negocio.md#rn40) a [RN45](../../docs/01-requisitos/regras-de-negocio.md#rn45), [RN55](../../docs/01-requisitos/regras-de-negocio.md#rn55), [RN62](../../docs/01-requisitos/regras-de-negocio.md#rn62), [RN74](../../docs/01-requisitos/regras-de-negocio.md#rn74), [RN80](../../docs/01-requisitos/regras-de-negocio.md#rn80) a [RN83](../../docs/01-requisitos/regras-de-negocio.md#rn83), [ADR-009](../../docs/05-adr/ADR-009-api-para-o-back-office.md), [sequência 03](../../docs/03-design/sequencia/03-troca-de-regua.md), o contrato [openapi/validador-mqd.yaml](../../openapi/validador-mqd.yaml), os cenários de [investigacao.feature](../../docs/01-requisitos/gherkin/investigacao.feature), os de configuração de [reprocessamento.feature](../../docs/01-requisitos/gherkin/reprocessamento.feature) e o de ativação de [regua.feature](../../docs/01-requisitos/gherkin/regua.feature).

## Clarifications

### Session 2026-12-02

- O usuário pediu para seguir com todas as specs restantes ("Faça tudo"). As escolhas que as RNs deixam abertas estão no [research](research.md), como proposta do produto: os campos de cada seção da configuração, o intervalo de releitura, o catálogo de réguas por pasta e o formato da exportação.
- A exportação de evidência ([UC13](../../docs/01-requisitos/casos-de-uso/README.md#uc13)) não tinha rota no contrato: entra `GET /api/v1/evidencias`, e o contrato ganha a rota.
- Os tickets ligados vêm do retorno oficial, da spec 009: até lá, a exportação traz a lista vazia, com o aviso.
- O corpo bruto ligado, a busca por pseudônimo e os demais cenários de api-do-back-office.feature são da spec 010. Aqui o corpo bruto só responde 403 com `corpo-bruto-desligado`, que é o padrão da implantação ([RN46](../../docs/01-requisitos/regras-de-negocio.md#rn46)).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Do campo à resposta (Priority: P1)

Como analista, quero abrir um erro e ver o esperado, o valor mascarado, o caminho real, a primeira e a última vez, a primeira evidência, as instituições afetadas e até 50 `x-fapi-interaction-id` por hora ([UC08](../../docs/01-requisitos/casos-de-uso/README.md#uc08), [RN25](../../docs/01-requisitos/regras-de-negocio.md#rn25), [RN29](../../docs/01-requisitos/regras-de-negocio.md#rn29), [RN62](../../docs/01-requisitos/regras-de-negocio.md#rn62)).

**Acceptance Scenarios**:

1. **Given** o erro `pattern` em `data.transactionAmount.amount` do Banco Beta, **When** Paula abre o erro, **Then** ela vê o esperado, o valor mascarado, a primeira e a última vez e o `x-fapi-interaction-id` da primeira ocorrência.
2. **Given** o mesmo erro em duas transmissoras, **Then** o detalhe lista as duas como afetadas.
3. **Given** uma chave que não existe, **Then** a resposta é 404.

### User Story 2 - Payload mascarado e amostra expirada (Priority: P1)

Como analista, quero abrir a resposta pelo `x-fapi-interaction-id` e ver o payload mascarado com o trecho inválido destacado; sem amostra, o corpo lido do log e mascarado em memória; depois da retenção, os erros com o aviso ([RN42](../../docs/01-requisitos/regras-de-negocio.md#rn42) a [RN45](../../docs/01-requisitos/regras-de-negocio.md#rn45)).

**Acceptance Scenarios**:

1. **Given** uma resposta inválida com amostra guardada, **When** Paula abre a resposta, **Then** ela vê o payload mascarado e os caminhos do valor inválido destacados, com `Cache-Control: no-store`.
2. **Given** uma resposta de 3 dias atrás sem amostra, **When** o corpo é pedido, **Then** ele volta do log, mascarado, e nada é gravado.
3. **Given** uma resposta inválida de 10 dias atrás, **When** Paula abre a resposta, **Then** ela vê os erros e o aviso "amostra expirada"; o corpo responde 410.

### User Story 3 - Configuração com histórico (Priority: P1)

Como operador, quero mudar limiares, gatilhos, níveis, amostragem, máscara e limites pela API, com efeito em até 1 minuto sem reiniciar, e ver no histórico quem mudou, o motivo, o aprovador, o antes e o depois ([UC12](../../docs/01-requisitos/casos-de-uso/README.md#uc12), [RN80](../../docs/01-requisitos/regras-de-negocio.md#rn80) a [RN83](../../docs/01-requisitos/regras-de-negocio.md#rn83)).

**Acceptance Scenarios**:

1. **When** Tiago muda o limite do verde de 99% para 98%, **Then** o novo valor vale em até 1 minuto e o histórico tem o autor, o antes e o depois.
2. **When** Tiago tenta pôr o amarelo em 90%, **Then** a mudança é recusada com 422 no campo do amarelo.
3. **When** a máscara perde `companyCnpj`, **Then** a mudança é recusada com 422.
4. **When** a escrita vem sem `If-Match`, **Then** 428; com versão velha, 412 e nada muda; na seção `retencao`, 405.

### User Story 4 - Ativar régua (Priority: P2)

Como operador, quero ver as réguas geradas e ativar outra, com a troca atômica e sem reescrever o passado ([RN08](../../docs/01-requisitos/regras-de-negocio.md#rn08)).

**Acceptance Scenarios**:

1. **Given** resultados de ontem com a régua "a1b2c3d4", **When** Tiago ativa a régua "e5f6a7b8", **Then** os resultados de ontem continuam com "a1b2c3d4" e os novos gravam "e5f6a7b8".
2. **Given** uma régua que não está no catálogo, **Then** a ativação responde 404; sem `If-Match`, 428; com versão velha, 412.

### User Story 5 - Exportar evidência (Priority: P2)

Como conformidade, quero exportar a evidência de uma família num período: a série do IC, os erros, a primeira evidência, a data da correção e os tickets ligados, sem dado pessoal sem máscara ([UC13](../../docs/01-requisitos/casos-de-uso/README.md#uc13), [RN74](../../docs/01-requisitos/regras-de-negocio.md#rn74)).

**Acceptance Scenarios**:

1. **When** Sílvia exporta a evidência de cartões em outubro, **Then** o arquivo tem a série do IC, os erros, a primeira evidência, a data da correção e os tickets ligados, e nenhum dado pessoal sem máscara.

### Edge Cases

- Uma seção nunca alterada sai com os valores da implantação e o `ETag` `"v0"`.
- Duas escritas com o mesmo `If-Match`: só a primeira grava; a outra recebe 412.
- A seção `retencao` é só leitura: muda por implantação, depois do jurídico ([RN44](../../docs/01-requisitos/regras-de-negocio.md#rn44)).
- O gatilho A3 nunca fica abaixo de vermelho, nem pela configuração ([RN69](../../docs/01-requisitos/regras-de-negocio.md#rn69)).
- Sem MongoDB configurado, a configuração e a régua ativa ficam na memória da instância (só para uma instância e testes).
- Um lote do worker usa uma régua só: a troca vale a partir do lote seguinte.
- O corpo lido do log nunca é gravado; a resposta não vai para cache.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: `GET /api/v1/erros/{chave}` MUST trazer o erro com esperado, valor mascarado, caminho de exemplo, primeira e última vez, primeira evidência, estado, instituições afetadas e até 50 `x-fapi-interaction-id` por hora ([RN29](../../docs/01-requisitos/regras-de-negocio.md#rn29), [RN62](../../docs/01-requisitos/regras-de-negocio.md#rn62)).
- **FR-002**: `GET /api/v1/respostas/{fapiInteractionId}/corpo` MUST devolver a amostra mascarada, se existir; senão, o corpo lido do log e mascarado em memória, sem gravar; 410 depois da retenção do log; sempre com `Cache-Control: no-store` e os caminhos dos erros destacados ([RN45](../../docs/01-requisitos/regras-de-negocio.md#rn45)).
- **FR-003**: `GET /api/v1/validacoes/{fapiInteractionId}` MUST trazer `corpoDisponivelAte` e, numa resposta inválida sem corpo disponível, o aviso "amostra expirada" ([RN44](../../docs/01-requisitos/regras-de-negocio.md#rn44)).
- **FR-004**: `GET` e `PUT /api/v1/configuracao/{secao}` MUST ler e trocar a seção inteira, com `ETag` e `If-Match` (428 sem ele, 412 com versão velha), 422 por campo e 405 em `retencao` ([RN83](../../docs/01-requisitos/regras-de-negocio.md#rn83)).
- **FR-005**: A configuração MUST recusar o amarelo e o limiar do A3 abaixo de 95%, a máscara sem `companyCnpj` e o A3 abaixo de vermelho ([RN81](../../docs/01-requisitos/regras-de-negocio.md#rn81)).
- **FR-006**: Toda mudança MUST valer em até 1 minuto em todas as instâncias, sem reiniciar ([RN80](../../docs/01-requisitos/regras-de-negocio.md#rn80)).
- **FR-007**: Toda escrita MUST ficar no histórico com usuário, perfil, motivo, aprovador, proposta, `X-Correlation-Id`, antes e depois, listado por `GET /api/v1/configuracao/historico` ([RN82](../../docs/01-requisitos/regras-de-negocio.md#rn82)).
- **FR-008**: `GET /api/v1/reguas` e `POST /api/v1/reguas/{reguaId}/ativacao` MUST listar o catálogo e trocar a régua ativa; os resultados gravados não mudam ([RN08](../../docs/01-requisitos/regras-de-negocio.md#rn08)).
- **FR-009**: `GET /api/v1/evidencias` MUST exportar a evidência da família no período em JSON, como anexo, só com valores já mascarados ([RN74](../../docs/01-requisitos/regras-de-negocio.md#rn74)).
- **FR-010**: `POST /api/v1/respostas/{fapiInteractionId}/corpo-bruto` MUST responder 403 com `corpo-bruto-desligado` enquanto a chave de implantação estiver desligada ([RN46](../../docs/01-requisitos/regras-de-negocio.md#rn46)).
- **FR-011**: Os cenários de investigacao.feature, os de configuração de reprocessamento.feature e o de ativação de regua.feature MUST rodar como testes de aceitação.

### Key Entities

- **Seção da configuração**: nome, valores, versão, quando mudou.
- **Régua do catálogo**: id, commit das specs, versão do cliente oficial, avisos, se está ativa.
- **Ativação da régua**: régua ativa, versão, quando.
- **Registro do histórico**: tipo, seção, quem, perfil, motivo, aprovador, proposta, correlação, antes e depois.
- **Evidência exportada**: família, período, série do IC, erros com a data da correção, tickets.

## Success Criteria *(mandatory)*

- **SC-001**: Todos os cenários de investigacao.feature, os de configuração de reprocessamento.feature e o de ativação de regua.feature passam.
- **SC-002**: Uma mudança do semáforo vale para a API e para o avaliador em até 1 minuto, sem reiniciar.
- **SC-003**: Nenhuma resposta da investigação ou da exportação traz um documento em claro.
- **SC-004**: No ambiente local, o analista vai de um erro do Simulador ao payload mascarado em 3 pedidos.

## Assumptions

- A configuração editável fica no MongoDB, na coleção `configuracao`, sobre os valores da implantação ([ADR-004](../../docs/05-adr/ADR-004-clickhouse-e-estado.md)). Cada processo relê a cada 30 segundos.
- O catálogo de réguas é a régua embutida mais os arquivos gerados pela ferramenta da régua numa pasta da implantação. A régua ativa fica no MongoDB; sem registro, vale a embutida.
- O reprocessamento (UC11) é da spec 008; o retorno oficial e os tickets, da 009; a busca por pseudônimo e o corpo bruto ligado, da 010.
