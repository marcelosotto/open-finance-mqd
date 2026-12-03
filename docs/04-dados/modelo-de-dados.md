# Modelo de dados

Relacionados: [modelo de domínio](../03-design/classes/modelo-de-dominio.md) · [ADR-004](../05-adr/ADR-004-clickhouse-e-estado.md) · [ADR-003](../05-adr/ADR-003-ingestao.md)

Proposta. O banco analítico parte do esquema da POC, com o que faltava para o IQD: `role`, tipo de erro oficial, régua, escopo oficial e substituição por reprocessamento ([confronto](../01-requisitos/confronto-com-a-poc.md#ingestão-e-armazenamento)). Os produtos foram confirmados em [PA05](../01-requisitos/perguntas.md#pa05): ClickHouse gerenciado em BYOC e MongoDB.

## MER

```mermaid
erDiagram
  REGUA ||--|{ SCHEMA_ENDPOINT : contem
  SCHEMA_ENDPOINT ||--o{ VALIDACAO : "valida (schema_hash)"
  VALIDACAO ||--o{ ERRO_VALIDACAO : "tem (trace_id)"
  VALIDACAO ||--o| AMOSTRA : "guarda (trace_id)"
  ERRO_VALIDACAO }o--|| ERRO_QUALIDADE : "alimenta (chave)"
  ERRO_QUALIDADE ||--o{ ALERTA : dispara
  RETORNO_OFICIAL ||--o{ TICKET : contem
  TICKET }o--o| ERRO_QUALIDADE : equivale
  CONCILIACAO }o--|| RETORNO_OFICIAL : usa
  CONCILIACAO ||--o{ ITEM_CALIBRAGEM : abre
  REPROCESSAMENTO }o--|| REGUA : usa

  REGUA {
    string id PK
    string commit_specs
    string versao_cliente_oficial
    bool ativa
    datetime ativada_em
  }
  SCHEMA_ENDPOINT {
    string schema_hash PK
    string regua_id FK
    string endpoint
    string versao_api
    string versao_spec
    string familia
    bool no_escopo_oficial
    int regras
  }
  VALIDACAO {
    string trace_id PK
    datetime validado_em
    datetime timestamp
    string role
    string source
    string contraparte
    string familia
    string endpoint
    string versao_api
    string schema_hash FK
    string resultado
    string motivo
    int registros
    int erros_schema
    int erros_negocio
    int erros_cabecalho
    int custo_us
    string consent_id
    string document_hash
    string account_hash
    string hmac_key_version
    string log_topico
    int log_particao
    long log_offset
    string body_ref
    string reprocessamento_id
    bool substituida
  }
  ERRO_VALIDACAO {
    string trace_id FK
    string origem_regra
    string campo
    string tipo_oficial
    string palavra_chave
    int ocorrencias
    string caminho_exemplo
    string valor_mascarado
    string esperado
  }
  AMOSTRA {
    string trace_id FK
    string campo
    string tipo_oficial
    string payload_mascarado
  }
  ERRO_QUALIDADE {
    string chave PK
    string estado
    datetime primeira_vez
    datetime ultima_vez
    string primeira_evidencia
  }
  ALERTA {
    string id PK
    string gatilho
    string chave
    string estado
    json evidencia
  }
  RETORNO_OFICIAL {
    string id PK
    string tipo
    string periodo
    blob arquivo_original
    string registrado_por
  }
  TICKET {
    string codigo PK
    string retorno_id FK
    string endpoint
    string campo
    string tipo
    date prazo
    date resolvido_em
    string erro_chave FK
  }
  CONCILIACAO {
    string mes PK
    json diferencas_por_familia
  }
  ITEM_CALIBRAGEM {
    string id PK
    string familia
    string motivo
    string situacao
  }
  REPROCESSAMENTO {
    string id PK
    string periodo
    string regua_id FK
    string situacao
  }
```

<!-- svg: 04-dados--modelo-de-dados--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../diagramas/04-dados--modelo-de-dados--1.svg)</sub>

No ClickHouse não há chave estrangeira: as ligações do MER são lógicas, por `trace_id`, `schema_hash` e chave do erro.

## ClickHouse (banco `mqd`)
Um banco por módulo, no ClickHouse gerenciado em BYOC, na conta de nuvem da instituição ([ADR-004](../05-adr/ADR-004-clickhouse-e-estado.md)). Toda tabela tem partição mensal e TTL pela retenção da última coluna. No ambiente local, um contêiner ClickHouse.

| Tabela | Grão | Ordenação | Retenção ([RN44](../01-requisitos/regras-de-negocio.md#rn44)) |
|---|---|---|---|
| `validacoes` | Uma linha por resposta avaliada. Guarda também `consent_id`, os pseudônimos (`document_hash`, `account_hash`, `hmac_key_version`, atrás de chave de implantação, [RN17](../01-requisitos/regras-de-negocio.md#rn17)) e a posição do corpo no log (`log_topico`, `log_particao`, `log_offset` ou `body_ref`, [RN45](../01-requisitos/regras-de-negocio.md#rn45)) | `(role, contraparte, endpoint, validado_em)` | 90 dias |
| `erros_validacao` | Resposta × campo × tipo de erro, com `ocorrencias` | `(role, contraparte, endpoint, campo, tipo_oficial, validado_em)` | 90 dias |
| `xfapi_por_erro` | Até 50 `x-fapi-interaction-id` por erro e hora ([RN29](../01-requisitos/regras-de-negocio.md#rn29)) | `(role, contraparte, endpoint, campo, tipo_oficial, hora)` | 90 dias |
| `amostras` | Payload mascarado, dentro da cota ([RN43](../01-requisitos/regras-de-negocio.md#rn43)) | `(role, contraparte, endpoint, campo, tipo_oficial, validado_em)` | 7 dias |
| `schemas` | Régua: endpoint × versão × hash, `ReplacingMergeTree` | `(endpoint, versao_api, schema_hash)` | Sem expiração |
| `endpoints_nao_suportados` (MV) | Hora × endpoint × versão: contagem de `no_schema` ([RN16](../01-requisitos/regras-de-negocio.md#rn16)) | — | 13 meses |
| `qualidade_1h` (MV) | Hora × `role` × `source` × contraparte × família × endpoint × versão × `schema_hash`: recebidas, validadas, inválidas por schema, inválidas por qualquer origem, não validadas, registros, p95 do custo | — | 13 meses |
| `erros_1h` (MV) | Hora × `role` × `source` × contraparte × endpoint × origem da regra × campo × tipo: respostas, ocorrências, última vez, exemplo | — | 13 meses |
| `busca_validacoes` (MV) | Uma linha por chave de busca de cada validação: `tipo_chave` (`document_hash`, `account_hash`, `consent_id` ou `fapi_interaction_id`), `chave`, `hmac_key_version`, `validado_em`, `trace_id`, `role`. Serve a busca do atendimento em até 1 s ([RNF14](../01-requisitos/requisitos.md#rnf14)) | `(tipo_chave, chave, validado_em)` | 90 dias |
| `log_ingestao` | Um registro por evento recebido pelo ingestor: lote, produtor, `eventId`, aceito ou recusado e motivo. Só metadados, sem corpo | `(recebido_em, producer)` | 30 dias |
| `ciclo_erro` (MV) | Primeira e última vez, e `trace_id` da primeira ocorrência, por erro | — | Sem expiração |

**Diferença em relação à POC:** a POC tinha um único `invalid` em `quality_1h`. Aqui são duas contagens, `invalidas_schema` (para o IC) e `invalidas_total` (para a conformidade ampliada), porque uma resposta pode ter erro de cabeçalho sem ter erro de schema ([RN32](../01-requisitos/regras-de-negocio.md#rn32)).

**Reprocessamento:** a linha nova tem `reprocessamento_id` e o `validado_em` mais recente, e a `FINAL` de `validacoes` passa a contar só ela; a antiga, e os erros antigos da resposta, vão para `resultados_substituidos`, com a régua antiga, a nova e o reprocessamento ([RN76](../01-requisitos/regras-de-negocio.md#rn76), research R1 da [spec 008](../../specs/008-reprocessamento/research.md)). Quando as visões por hora existirem, elas guardam `schema_hash` na chave, e a leitura escolhe o hash mais recente de cada hora.

**Migrações:** versionadas, nunca um script que só cria quando não existe. Esse foi o problema da POC.

## Banco de estado (MongoDB)
| Coleção | Conteúdo | Observação |
|---|---|---|
| `reguas` | Régua: commit, avisos, ativa, ativação | Uma ativa por vez; a troca é atômica |
| `configuracao` | Limiares, amostragem, máscara, retenção, gatilhos | Versionada; o Validador e o Avaliador leem com cache de até 1 min ([RN80](../01-requisitos/regras-de-negocio.md#rn80)) |
| `erros_qualidade` | Estado do ciclo de vida por chave | Atualizado pelo Avaliador |
| `alertas` | Estado, evidência, janelas normais | Um aberto por chave ([RN66](../01-requisitos/regras-de-negocio.md#rn66)) |
| `retornos_oficiais` | Arquivo original e metadados | Imutável |
| `tickets` | Ticket, prazo, resolução, erro ligado | Base do IR |
| `conciliacoes` | Diferenças por família e mês | — |
| `itens_calibragem` | Situação de cada item | — |
| `reprocessamentos` | Período, régua, situação, offset | Retomável |
| `historico` | Quem mudou o quê, antes e depois, com `X-Correlation-Id`, `X-Usuario`, `X-Perfil`, `X-Motivo`, `X-Aprovador` e `X-Proposta-Id` ([RN82](../01-requisitos/regras-de-negocio.md#rn82)) | Toda escrita de configuração, régua, alerta, retorno e reprocessamento; todo acesso ao corpo bruto; toda busca por pseudônimo, sem o hash ([RN84](../01-requisitos/regras-de-negocio.md#rn84)) |

## Redis
| Chave | Conteúdo | Expira |
|---|---|---|
| `evento:{eventId}` | Visto | Retenção do log + 1 dia |
| `amostra:{role}:{contraparte}:{endpoint}:{campo}:{tipo}:{hora}` | Amostras reservadas na hora | 2 horas |

## O que não é gravado
- O corpo sem máscara: só existe nos tópicos do MQD no Kafka, por 7 dias e com acesso restrito ([PR05](../00-visao-geral/premissas.md#pr05), [RN44](../01-requisitos/regras-de-negocio.md#rn44)).
- O documento e a conta do cliente em claro. Eles nunca chegam fora do corpo; o que se grava é o pseudônimo (`documentHash`, `accountHash`), atrás de chave de implantação e pendente do jurídico ([RN17](../01-requisitos/regras-de-negocio.md#rn17), [RN18](../01-requisitos/regras-de-negocio.md#rn18)).
- O corpo mascarado que a API mostra sob demanda: ele é montado em memória a cada pedido ([RN45](../01-requisitos/regras-de-negocio.md#rn45)).
- A resposta válida: grava só o resultado, sem payload.
