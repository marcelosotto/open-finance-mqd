# Data Model: Fatia de ponta a ponta

## Log (Redpanda)

| Tópico | Chave | Valor | Retenção |
|---|---|---|---|
| `mqd.resposta.capturada` | `role\|contraparte\|endpoint` | o evento como chegou | 7 dias ([RN44](../../docs/01-requisitos/regras-de-negocio.md#rn44)) |
| `mqd.paginacao.concluida` | `role\|contraparte\|endpoint` | o evento como chegou | 7 dias |

## ClickHouse (banco `mqd`)

| Tabela | Colunas | Motor e ordenação | Retenção |
|---|---|---|---|
| `validacoes` | `trace_id`, `event_id`, `validado_em`, `timestamp`, `role`, `source`, `environment`, `client_org_id`, `server_org_id`, `contraparte`, `familia`, `endpoint`, `versao_api`, `regua_id`, `commit_specs`, `schema_hash`, `versao_spec`, `no_escopo_oficial`, `resultado`, `motivo`, `registros`, `erros_schema`, `erros_negocio`, `erros_cabecalho`, `custo_us`, `consent_id`, `document_hash`, `account_hash`, `hmac_key_version`, `log_topico`, `log_particao`, `log_offset` | `ReplacingMergeTree(validado_em)`, `(role, contraparte, endpoint, trace_id)`, partição `toYYYYMM(timestamp)` | 90 dias |
| `erros_validacao` | `trace_id`, `validado_em`, `timestamp`, `role`, `contraparte`, `familia`, `endpoint`, `versao_api`, `origem_regra`, `campo`, `tipo_oficial`, `palavra_chave`, `ocorrencias`, `caminho_exemplo`, `valor_mascarado`, `esperado` | `ReplacingMergeTree(validado_em)`, `(role, contraparte, endpoint, campo, tipo_oficial, origem_regra, trace_id)` | 90 dias |
| `migracoes` | `versao`, `nome`, `aplicada_em` | `MergeTree`, `versao` | Sem expiração |

## API

| Rota | Origem |
|---|---|
| `POST /ingestao/v1/{eventType}` | contrato de envio 0.5.0 do Coletor |
| `GET /api/v1/validacoes/{fapiInteractionId}` | `ValidacaoDetalhe` do [contrato](../../openapi/validador-mqd.yaml) |
| `POST /api/v1/validacoes/consultas` | `ValidacaoResumo` |
| `GET /api/v1/erros` | `ErroDeQualidade`, com `respostas` e `ocorrencias` |
| `/saude`, `/saude/vivo`, `/saude/pronto` | sondas |
