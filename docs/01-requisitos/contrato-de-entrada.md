# Contrato de entrada (Coletor → MQD)

> **Pendente de alinhamento com o Coletor.** Este documento diz o que o MQD **assume receber**. O contrato que vale é o de saída do Coletor. Quando ele for publicado, este arquivo passa a só apontar para ele e listar as diferenças.

Relacionados: [ADR-003](../05-adr/ADR-003-ingestao.md) · [regras de entrada](regras-de-negocio.md#entrada) · [UC01](casos-de-uso/README.md#uc01)

## Como chega
- Por uma **API de ingestão única da plataforma**, em lote (HTTP/2 ou gRPC), com o broker escondido atrás dela ([ADR-003](../05-adr/ADR-003-ingestao.md)). Quem é dono dessa API ainda está em aberto.
- **Entrega:**
  - pelo menos uma vez, com `eventId` idempotente;
  - aceite parcial: a resposta do lote diz quais eventos foram aceitos e quais foram recusados;
  - sobrecarga responde `429` ou `503` com `Retry-After`.
- A ingestão valida só o envelope ([RN11](regras-de-negocio.md#rn11)). O MQD lê do log, no grupo de consumo `mqd`.

## Evento `resposta.capturada`
Um por resposta 2xx de endpoint conhecido, nos dois papéis.

| Campo | Tipo | Obrigatório | Uso no MQD | Correspondência no cliente oficial ([F07](../00-visao-geral/referencias.md#f07)) |
|---|---|---|---|---|
| `eventId` | string (`traceId:pagina:resposta`) | Sim | Idempotência ([RN13](regras-de-negocio.md#rn13)) | — |
| `versaoContrato` | string | Sim | Leitura compatível | — |
| `papel` | `transmissora` \| `receptora` | Sim | Separação dos indicadores ([RN14](regras-de-negocio.md#rn14)) | Modo `TRANSMITTER` / `RECEIVER` |
| `origem` | `producao` \| `carga` \| `homologacao` | Sim | Recorte da prévia ([RN15](regras-de-negocio.md#rn15)) | — |
| `contraparteOrgId` | string (`organisationId`) | Sim | Agregação por instituição | `serverOrgId` / `transmitterID` |
| `endpoint` | string (template completo) | Sim | Escolha do schema ([RN23](regras-de-negocio.md#rn23)) | `endpointName` |
| `versaoApi` | string (`v2`) | Sim | Escolha do schema ([RN06](regras-de-negocio.md#rn06)) | `version` |
| `familia` | string (`accounts`, `credit-cards-accounts`...) | Sim | IC por família | — |
| `classeFrequencia` | string | Sim | Amostragem ([RN28](regras-de-negocio.md#rn28)) | Taxa por vazão |
| `status` | inteiro | Sim | Só 2xx entram ([RN12](regras-de-negocio.md#rn12)) | — |
| `xFapiInteractionIdEnviado` | string | Sim | Regra de cabeçalho ([RN30](regras-de-negocio.md#rn30)) | — |
| `xFapiInteractionIdRecebido` | string | Não (ausente é erro) | Regra de cabeçalho, `trace_id` | `x-fapi-interaction-id` |
| `query` | string | Sim (vazia se não houver) | Janela de datas ([RN31](regras-de-negocio.md#rn31)) | — |
| `momento` | data-hora UTC com milissegundos | Sim | Série por hora | — |
| `consentId` | string | Não | Investigação | `consentID` |
| `pagina` | inteiro | Sim | Ligação com `paginacao.concluida` | — |
| `corpo` | bytes (JSON) **ou** `corpoRef` | Sim, um dos dois | Validação ([RN20](regras-de-negocio.md#rn20)) | Corpo do `POST /ValidateResponse` |
| `corpoRef` | URI em object storage | Quando o corpo passa do limite de mensagem | Claim check ([ADR-003](../05-adr/ADR-003-ingestao.md)) | — |

**O que o MQD não precisa:** o documento do cliente, o token e a URL real com identificadores. Se vierem no corpo, a máscara trata ([RN40](regras-de-negocio.md#rn40)). Fora do corpo, não devem vir.

## Evento `paginacao.concluida`
Um por consulta paginada que chegou ao fim (sem `links.next`).

| Campo | Tipo | Obrigatório | Uso no MQD |
|---|---|---|---|
| `eventId` | string (`traceId:0:paginacao`) | Sim | Idempotência |
| `papel`, `origem`, `contraparteOrgId`, `endpoint`, `versaoApi` | como acima | Sim | Agregação |
| `traceIdPrimeiraPagina` | string | Sim | Onde os erros são gravados ([RN37](regras-de-negocio.md#rn37)) |
| `paginas[]` | lista com `traceId`, `registros`, `totalRecordsDeclarado` e `transactionIds[]` | Sim | [RN35](regras-de-negocio.md#rn35), [RN36](regras-de-negocio.md#rn36) |

A paginação abortada não gera este evento.

## Garantias pedidas ao Coletor
1. O corpo vai **inteiro**, sem truncar e sem amostrar: a amostragem é do MQD ([RN28](regras-de-negocio.md#rn28)).
2. `endpoint` é o template, nunca a URL real.
3. O `x-fapi-interaction-id` enviado é gerado por página, para ligar cada página ao seu `trace_id`.
4. Uma mudança de campo sobe `versaoContrato`, e o MQD aceita a versão atual e a anterior.

## Pontos em aberto com o Coletor
| Ponto | Impacto |
|---|---|
| O Coletor enxerga as respostas que a instituição **envia** como transmissora? | Sem isso, a prévia do IQD não existe ([PA01](perguntas.md#pa01)) |
| O corpo sem máscara pode transitar e ficar no log por 7 dias? | Reprocessamento e LGPD ([PA04](perguntas.md#pa04)) |
| Quem é dono da API de ingestão e do log | Operação, C2 |
| O Coletor também encaminha a resposta ao cliente oficial? | FC e paridade ([PA11](perguntas.md#pa11)) |
