# Research: API do back-office

## R1. Quem pede
**Decisão:** o filtro do grupo `/api/v1` confere, depois do token, `X-Usuario` (até 200 caracteres) e `X-Perfil` (`atendimento`, `configuracao` ou `engenharia`): ausente ou fora da lista, 400 `cabecalho-invalido`. Sem `X-Correlation-Id`, a API gera um UUID, usa no problem+json e no histórico e o devolve no cabeçalho da resposta ([RN82](../../docs/01-requisitos/regras-de-negocio.md#rn82)).
**Por quê:** o BFF já manda os três; gerar o id ausente não perde o rastro de uma chamada interna e não quebra quem ainda não manda.

## R2. `busca_validacoes`
**Decisão:** tabela `ReplacingMergeTree` com `tipo_chave`, `chave`, `hmac_key_version`, `timestamp`, `trace_id` e `role`, ordenada por `(tipo_chave, chave, timestamp, trace_id, role)`, TTL de 90 dias, alimentada por uma visão materializada sobre `validacoes` que gera uma linha por chave não vazia (`document_hash`, `account_hash`, `consent_id`, `trace_id`), e carregada com o que já estava gravado na migração. A consulta acha os `trace_id` na tabela e lê o resumo de `validacoes FINAL` só deles ([RNF14](../../docs/01-requisitos/requisitos.md#rnf14)).
**Por quê:** o `has()` sobre `validacoes` inteira não usa a chave de ordenação; a tabela de busca vai direto às linhas da chave. A linha regravada (regras entre páginas, reprocessamento) cai na mesma chave e é deduplicada.

## R3. Histórico da busca
**Decisão:** a busca por `documentHashes` ou `accountHashes` grava no histórico o tipo `consulta-por-pseudonimo`, quem, o perfil, o `X-Correlation-Id`, o tipo do critério, a janela e quantas linhas voltaram, sem o hash ([RN84](../../docs/01-requisitos/regras-de-negocio.md#rn84)). O corpo do pedido não é registrado em log nenhum: o MQD não liga o log de corpo do ASP.NET, e as mensagens da API não levam o critério.

## R4. Corpo bruto
**Decisão:** com a chave ligada, a ordem é: perfil `engenharia` (403), `X-Motivo` (400), corpo com `acessoId` em UUID e justificativa de 10 a 1000 caracteres (422), validação existente (404), registro no histórico do tipo `corpo-bruto` com o `acessoId`, a justificativa, o chamado e o `fapiInteractionId` e só então a leitura do log; depois da retenção, 410 ([RN46](../../docs/01-requisitos/regras-de-negocio.md#rn46)). A chave fica só na implantação (`Mqd:AcessoAoCorpoBruto`), fora da configuração do back-office.

## R5. Swagger UI
**Decisão:** o contrato é embutido no assembly do serviço e servido em `/swagger/validador-mqd.yaml`, com o Swagger UI em `/swagger` (`Swashbuckle.AspNetCore.SwaggerUI` 9.0.6, a versão do BFF), fora do grupo autenticado: o contrato não tem dado.
