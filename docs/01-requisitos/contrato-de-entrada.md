# Contrato de entrada (biblioteca de captura → Validador MQD)

> **Alinhado ao contrato de envio do Coletor 0.5.0 (rascunho).** Este documento diz o que o Validador MQD **recebe**. O contrato que vale é o de envio do Coletor, e os nomes dos campos abaixo são os dele, iguais aos do Validador PCM. A conferência está no fim, em [Diferenças com o Coletor](#diferencas-coletor).

Relacionados: [ADR-003](../05-adr/ADR-003-ingestao.md) · [regras de entrada](regras-de-negocio.md#entrada) · [UC01](casos-de-uso/README.md#uc01)

## Quem envia
- A **biblioteca de captura** do Coletor envia os eventos, e há dois pontos de captura:
  - nos sistemas da instituição que chamam outras instituições (papel `CLIENT`, receptora);
  - como middleware nas APIs que respondem (papel `SERVER`, transmissora).
- O mesmo jeito de medir vale nos dois lados. A biblioteca envia em segundo plano, fora do caminho da chamada ([PR04](../00-visao-geral/premissas.md#pr04)).
- **Ambiente:** produção, com dado real. Em homologação e no ambiente local, o Simulador faz o papel das outras instituições.
- **A própria instituição fora de produção:** em homologação, um dos bancos da coleta aponta para os endpoints de verdade da instituição, e a biblioteca de captura das APIs envia o `SERVER`. No ambiente local, um banco do Simulador faz esse papel e envia o `SERVER` no mesmo formato (`producer` `simulador/captura`, RN131 do Simulador). Nos dois casos, a coleta desse banco como `CLIENT` sai da visão de cliente ([RN58](regras-de-negocio.md#rn58)).
- **Filtro na origem:** a biblioteca só envia ao Validador MQD respostas `GET` 2XX com corpo, por um filtro configurável. É a minimização da LGPD. Os demais eventos não chegam ([RN12](regras-de-negocio.md#rn12)).
- **Documento do cliente:** só a biblioteca usa a chave HMAC da plataforma. O Validador MQD recebe só os pseudônimos prontos (`documentHash` e, na família Contas, `accountHash`) e nunca o documento, a conta nem a chave ([RN17](regras-de-negocio.md#rn17)).

## Como chega
- Pelo **ingestor do próprio Validador MQD** ([ADR-003](../05-adr/ADR-003-ingestao.md)). Cada módulo tem o seu ingestor: o Validador PCM recebe da mesma biblioteca só os metadados, e nunca o corpo.
- `POST /ingestao/v1/{eventType}`, com um array JSON comprimido com gzip, de até **5.000 eventos ou 5 MB**. O transporte é HTTP. gRPC fica como evolução, se o teste de carga pedir.
- Autenticação da biblioteca como produtor: mTLS interno ou token de serviço.
- **Respostas:**
  - **202:** o lote está gravado no log. O corpo da resposta lista, por posição, os eventos recusados e o motivo de cada um (aceite parcial).
  - **400:** o lote inteiro é inválido.
  - **401:** sem credencial.
  - **413:** passou do limite.
  - **429** ou **503**, com `Retry-After`: sobrecarga ou log fora do ar.
- **Entrega:** pelo menos uma vez, com o `eventId` idempotente.
- O ingestor valida só o envelope ([RN11](regras-de-negocio.md#rn11)), e o worker de validação lê do log.

## Envelope comum
| Campo | Tipo | Obrigatório | Uso no Validador MQD |
|---|---|---|---|
| `eventId` | UUID v5 | Sim | Idempotência ([RN13](regras-de-negocio.md#rn13)). Gerado de `eventType` + `captureId` (ou + `correlationId` na paginação) |
| `eventType` | `resposta.capturada` \| `paginacao.concluida` | Sim | Roteamento |
| `schemaVersion` | SemVer | Sim | Leitura compatível |
| `source` | `trafego` \| `coleta` \| `carga` | Sim | Recorte da prévia ([RN15](regras-de-negocio.md#rn15)) |
| `environment` | texto | Sim | Recorte da prévia ([RN15](regras-de-negocio.md#rn15)) |
| `producer` | texto | Sim | Diagnóstico: instância e versão da biblioteca |
| `producedAt` | data-hora UTC com milissegundos | Sim | Atraso de ingestão (gatilho A5) |

## Evento `resposta.capturada`
Um por resposta `GET` 2XX com corpo, nos dois papéis. Os nomes que existem no reporte oficial do PCM seguem o nome oficial ([F17](../00-visao-geral/referencias.md#f17)). Os demais estão em inglês, no mesmo estilo.

| Campo | Tipo | Obrigatório | Uso no Validador MQD | Correspondência no cliente oficial ([F07](../00-visao-geral/referencias.md#f07)) |
|---|---|---|---|---|
| `role` | `CLIENT` \| `SERVER` | Sim | Separação dos indicadores ([RN14](regras-de-negocio.md#rn14)) | Modo `RECEIVER` / `TRANSMITTER` |
| `clientOrgId` | UUID (`organisationId`) | Sim | No `SERVER`, a contraparte é a receptora que chamou | — |
| `serverOrgId` | UUID (`organisationId`) | Sim | No `CLIENT`, a contraparte é a transmissora que respondeu | `serverOrgId` / `transmitterID` |
| `endpoint` | texto (template) | Sim | Escolha do schema ([RN23](regras-de-negocio.md#rn23)) | `endpointName` |
| `apiVersion` | texto (`v2`) | Sim | Escolha do schema ([RN06](regras-de-negocio.md#rn06)) | `version` |
| `family` | texto (`accounts`, `credit-cards-accounts`...) | Sim | IC por família | — |
| `frequencyClass` | texto | Sim | Amostragem ([RN28](regras-de-negocio.md#rn28)) | Taxa por vazão |
| `httpMethod` | `GET` | Sim | Defesa do filtro ([RN12](regras-de-negocio.md#rn12)) | — |
| `statusCode` | inteiro (2XX) | Sim | Defesa do filtro ([RN12](regras-de-negocio.md#rn12)) | — |
| `fapiInteractionId` | UUID | Sim | No `CLIENT`, o valor enviado na requisição. No `SERVER`, o valor usado na resposta: o recebido ou, se não veio, o que a instituição gerou. Vira o `trace_id` | `x-fapi-interaction-id` |
| `receivedFapiInteractionId` | UUID ou vazio | Sim | No `CLIENT`, o valor que voltou na resposta: vazio ou diferente é erro de cabeçalho ([RN30](regras-de-negocio.md#rn30)). No `SERVER`, o valor que veio na requisição; vazio quer dizer que a instituição gerou o valor e não é erro | — |
| `correlationId` | texto (até 100) | Não | Liga as páginas de uma consulta paginada | — |
| `timestamp` | data-hora UTC com milissegundos | Sim | Série por hora | — |
| `query` | texto | Sim (vazio se não houver) | Janela de datas ([RN31](regras-de-negocio.md#rn31)) | — |
| `consentId`, `resourceId` | texto | Não | Investigação. O `consentId` é gravado para a busca ([RN18](regras-de-negocio.md#rn18)) | `consentID` |
| `page` | inteiro ≥ 1 | Sim | Ligação com `paginacao.concluida`; 1 fora da paginação | — |
| `body` | JSON | Sim, salvo com `bodySkipReason` | Validação ([RN20](regras-de-negocio.md#rn20)). A biblioteca envia sempre o corpo; o claim check (`bodyRef`), se for preciso, nasce dentro do ingestor ([ADR-003](../05-adr/ADR-003-ingestao.md)) | Corpo do `POST /ValidateResponse` |
| `bodyBytes` | inteiro | Sim | Limite de tamanho ([RN27](regras-de-negocio.md#rn27)) | — |
| `bodySkipReason` | `corpo_grande_demais` ou vazio | Não | Acima do teto absoluto da biblioteca, o evento chega sem corpo e recebe `body_too_large` ([RN27](regras-de-negocio.md#rn27)) | — |
| `documentHash` | 64 hex ou vazio | Não | Pseudônimo do cliente (HMAC-SHA256 do documento). Gravado em `validacoes` para a busca do atendimento, atrás de chave de implantação e pendente do jurídico ([RN17](regras-de-negocio.md#rn17)) | — |
| `accountHash` | 64 hex ou vazio | Não | Pseudônimo da conta, só na família Contas: HMAC-SHA256 de `conta\|{compeCode}\|{branchCode}\|{number}\|{checkDigit}`, com a mesma chave do `documentHash`. Vazio quando a biblioteca não conhece a conta. Gravado como o `documentHash` ([RN18](regras-de-negocio.md#rn18)) | — |
| `hmacKeyVersion` | texto | Sim se houver `documentHash` ou `accountHash` | Saber com qual versão da chave os pseudônimos foram feitos | — |

**O que o Validador MQD não recebe:** o documento do cliente em claro, a chave HMAC, o token e a URL real com identificadores. Se um dado pessoal vier dentro do corpo, a máscara trata ([RN40](regras-de-negocio.md#rn40)).

## Evento `paginacao.concluida`
Um por consulta paginada que chegou ao fim, sem `links.next`. Sai depois da `resposta.capturada` da última página.

| Campo | Tipo | Obrigatório | Uso no Validador MQD |
|---|---|---|---|
| `correlationId` | texto | Sim | O mesmo das páginas |
| `role` | `CLIENT` | Sim | Só a coleta ativa pagina por conta própria |
| `serverOrgId`, `endpoint`, `apiVersion`, `family` | como acima | Sim | Agregação |
| `firstFapiInteractionId` | UUID | Sim | Onde os erros entre páginas são gravados ([RN37](regras-de-negocio.md#rn37)) |
| `pages[]` | lista com `page`, `fapiInteractionId`, `records`, `totalRecordsDeclared`, `totalPagesDeclared` e `recordIds[]` | Sim | [RN35](regras-de-negocio.md#rn35), [RN36](regras-de-negocio.md#rn36) |

A paginação encerrada antes do fim não gera este evento.

## Garantias pedidas à biblioteca
1. O corpo vai **inteiro**, sem truncar e sem amostrar: a amostragem é do Validador MQD ([RN28](regras-de-negocio.md#rn28)).
2. `endpoint` é o template, nunca a URL real.
3. O `x-fapi-interaction-id` é novo a cada página, e as páginas ficam ligadas pelo `correlationId`.
4. A mesma ocorrência gera sempre o mesmo `eventId` em qualquer reenvio.
5. Uma mudança de campo sobe `schemaVersion`. O ingestor aceita a versão MAJOR atual e a anterior. Numa mudança MINOR, o ingestor aceita o evento e ignora o campo opcional que ainda não conhece ([RN11](regras-de-negocio.md#rn11)).
6. A biblioteca não descarta silenciosamente: todo descarte vira métrica.

## <a id="diferencas-coletor"></a>Diferenças com o Coletor
Conferido contra o contrato de envio do Coletor 0.5.0 em 23/11/2026. A lista anterior foi feita contra o contrato de saída 0.1.0.

| Ponto | Situação |
|---|---|
| Destino: ingestor próprio do Validador MQD, `POST /ingestao/v1/{eventType}` | ✅ Fechado |
| Quem produz: a biblioteca de captura, nos dois papéis | ✅ Fechado |
| Filtro na biblioteca: só `GET` 2XX com corpo | ✅ Fechado |
| Nomes iguais aos do Validador PCM: `documentHash`, `hmacKeyVersion` e `receivedFapiInteractionId`. Sai `fapiInteractionIdGenerated`: no `SERVER`, `receivedFapiInteractionId` vazio quer dizer que a instituição gerou o valor | ✅ Fechado |
| `role`, `eventId` UUID v5 e envelope comum | ✅ Fechado |
| Corpo: a biblioteca envia sempre `body`; o `bodyRef` nasce dentro do ingestor; acima do teto, `bodySkipReason` | ✅ Fechado |
| `paginacao.concluida` só com `role` `CLIENT` (coleta ativa) | ✅ Fechado |
| Campos só de `chamada.capturada` (`processTimespan`, `timeToFirstByte`, `outcome`, `statusOrigin`, `path`, `additionalInfo`, `errorCodes`): o Validador MQD não consome esse evento | ✅ Fora do escopo |
| Corpo sem máscara no log: proposta de 7 dias com acesso restrito | ⏳ Pendente do jurídico ([PA04](perguntas.md#pa04)) |
| `accountHash` (0.5.0): opcional, só na família Contas, mesma chave e mesma `hmacKeyVersion` do `documentHash`. Gravado como o `documentHash` ([RN18](regras-de-negocio.md#rn18)) | ✅ Fechado |
| Campo opcional desconhecido numa versão MINOR: aceito e ignorado pelo ingestor | ✅ Fechado |
