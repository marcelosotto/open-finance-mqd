# Contrato de entrada (biblioteca de captura → Validador MQD)

> **Pendente de alinhamento com o Coletor.** Este documento diz o que o Validador MQD **assume receber**. O contrato que vale é o de saída do Coletor (versão 0.1.0, rascunho). Os nomes dos campos abaixo já são os dele. Quando ele for aprovado, este arquivo passa a só apontar para ele e listar as diferenças.

Relacionados: [ADR-003](../05-adr/ADR-003-ingestao.md) · [regras de entrada](regras-de-negocio.md#entrada) · [UC01](casos-de-uso/README.md#uc01)

## Quem envia
- A **biblioteca de captura** do Coletor envia os eventos, e há dois pontos de captura:
  - nos sistemas da instituição que chamam outras instituições (papel `CLIENT`, receptora);
  - como middleware nas APIs que respondem (papel `SERVER`, transmissora).
- O mesmo jeito de medir vale nos dois lados. A biblioteca envia em segundo plano, fora do caminho da chamada ([PR04](../00-visao-geral/premissas.md#pr04)).
- **Ambiente:** produção, com dado real. Em homologação e no ambiente local, o Simulador faz o papel das outras instituições.
- **Filtro na origem:** a biblioteca só envia ao Validador MQD respostas `GET` 2XX com corpo, por um filtro configurável. É a minimização da LGPD. Os demais eventos não chegam ([RN12](regras-de-negocio.md#rn12)).
- **Documento do cliente:** só a biblioteca usa a chave HMAC da plataforma. O Validador MQD recebe só o apelido pronto e nunca o documento ([RN17](regras-de-negocio.md#rn17)).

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
| `fapiInteractionId` | UUID | Sim | No `CLIENT`, o valor enviado. No `SERVER`, o recebido. Regra de cabeçalho ([RN30](regras-de-negocio.md#rn30)) | — |
| `fapiInteractionIdResponse` | UUID ou vazio | Sim (vazio é erro) | Regra de cabeçalho; vira o `trace_id` | `x-fapi-interaction-id` |
| `correlationId` | texto (até 100) | Não | Liga as páginas de uma consulta paginada | — |
| `timestamp` | data-hora UTC com milissegundos | Sim | Série por hora | — |
| `query` | texto | Sim (vazio se não houver) | Janela de datas ([RN31](regras-de-negocio.md#rn31)) | — |
| `consentId`, `resourceId` | texto | Não | Investigação | `consentID` |
| `page` | inteiro ≥ 1 | Sim | Ligação com `paginacao.concluida`; 1 fora da paginação | — |
| `body` | JSON | Um de `body` ou `bodyRef` | Validação ([RN20](regras-de-negocio.md#rn20)) | Corpo do `POST /ValidateResponse` |
| `bodyRef` | URI | Um de `body` ou `bodyRef` | Claim check, quando o corpo passa do limite de mensagem ([ADR-003](../05-adr/ADR-003-ingestao.md)) | — |
| `bodyBytes` | inteiro | Sim | Limite de tamanho ([RN27](regras-de-negocio.md#rn27)) | — |
| `customerPseudonym` | 64 hex ou vazio | Não | Não usado nem gravado na primeira versão ([RN17](regras-de-negocio.md#rn17)) | — |
| `pseudonymKeyVersion` | texto | Sim se houver apelido | Saber com qual versão da chave o apelido foi feito | — |

**O que o Validador MQD não recebe:** o documento do cliente em claro, a chave HMAC, o token e a URL real com identificadores. Se um dado pessoal vier dentro do corpo, a máscara trata ([RN40](regras-de-negocio.md#rn40)).

## Evento `paginacao.concluida`
Um por consulta paginada que chegou ao fim, sem `links.next`. Sai depois da `resposta.capturada` da última página.

| Campo | Tipo | Obrigatório | Uso no Validador MQD |
|---|---|---|---|
| `correlationId` | texto | Sim | O mesmo das páginas |
| `role`, `serverOrgId`, `endpoint`, `apiVersion`, `family` | como acima | Sim | Agregação |
| `firstFapiInteractionId` | UUID | Sim | Onde os erros entre páginas são gravados ([RN37](regras-de-negocio.md#rn37)) |
| `pages[]` | lista com `page`, `fapiInteractionId`, `records`, `totalRecordsDeclared`, `totalPagesDeclared` e `recordIds[]` | Sim | [RN35](regras-de-negocio.md#rn35), [RN36](regras-de-negocio.md#rn36) |

A paginação encerrada antes do fim não gera este evento.

## Garantias pedidas à biblioteca
1. O corpo vai **inteiro**, sem truncar e sem amostrar: a amostragem é do Validador MQD ([RN28](regras-de-negocio.md#rn28)).
2. `endpoint` é o template, nunca a URL real.
3. O `x-fapi-interaction-id` é novo a cada página, e as páginas ficam ligadas pelo `correlationId`.
4. A mesma ocorrência gera sempre o mesmo `eventId` em qualquer reenvio.
5. Uma mudança de campo sobe `schemaVersion`. O ingestor aceita a versão MAJOR atual e a anterior.
6. A biblioteca não descarta silenciosamente: todo descarte vira métrica.

## <a id="diferencas-coletor"></a>Diferenças com o contrato de saída do Coletor (0.1.0)
| Ponto | Contrato do Coletor 0.1.0 | Validador MQD | Situação |
|---|---|---|---|
| Destino | API de ingestão única da plataforma | Ingestor próprio do Validador MQD | O Coletor precisa atualizar o contrato |
| Quem produz | O Coletor, com o gateway enviando o lado `SERVER` | A biblioteca de captura, nos dois lados | O Coletor precisa atualizar o contrato |
| Filtro | O Coletor envia todo 2XX conhecido, e o MQD filtra | A biblioteca envia só `GET` 2XX com corpo | O Coletor precisa atualizar o contrato |
| Corpo sem máscara no log | Depende do jurídico | Proposta de 7 dias com acesso restrito ([PA04](perguntas.md#pa04)) | Pendente do jurídico |
| Nomes, `role` e `eventId` UUID | Nomes oficiais | Iguais | ✅ Alinhado |
