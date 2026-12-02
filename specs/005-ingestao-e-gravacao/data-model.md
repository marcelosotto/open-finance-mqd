# Data model: Ingestão e gravação

## ClickHouse (migrações 4 a 6)

| Tabela | Colunas | Motor e ordem | TTL |
|---|---|---|---|
| `amostras` (4) | `trace_id`, `validado_em`, `timestamp`, `hora`, `role`, `contraparte`, `familia`, `endpoint`, `versao_api`, `origem_regra`, `campo`, `tipo_oficial`, `payload_mascarado` | `ReplacingMergeTree(validado_em)`, `(role, contraparte, endpoint, campo, tipo_oficial, origem_regra, trace_id)` | 7 dias |
| `xfapi_por_erro` (5) | `hora`, `timestamp`, `role`, `contraparte`, `endpoint`, `origem_regra`, `campo`, `tipo_oficial`, `trace_id` | `ReplacingMergeTree`, `(role, contraparte, endpoint, origem_regra, campo, tipo_oficial, hora, trace_id)` | 90 dias |
| `log_ingestao` (6) | `recebido_em`, `lote_id`, `producer`, `produtor`, `event_type`, `posicao`, `event_id`, `aceito`, `motivo`, `bytes` | `MergeTree`, `(recebido_em, produtor)` | 30 dias |

`producer` é o campo do envelope; `produtor` é o nome da credencial.

## Redis

| Chave | Valor | Expira |
|---|---|---|
| `{prefixo}evento:{eventId}` | `1` | retenção do log + 1 dia |
| `{prefixo}amostra:{role}:{contraparte}:{endpoint}:{campo}:{tipo}:{hora}` | contador | 2 horas |
| `{prefixo}xfapi:{role}:{contraparte}:{endpoint}:{campo}:{tipo}:{hora}` | contador | 2 horas |

O prefixo padrão é `mqd:`.

## Configuração nova (`Mqd`)

- `Redis:Conexao` (vazia: implementações em memória, só para uma instância), `Redis:Prefixo`.
- `Amostras:PorErro` (1 a 10, padrão 5), `Amostras:InteracoesPorErro` (50).
- `Ingestor:EventosPorSegundo` (10.000), `Ingestor:Rajada` (20.000), `Ingestor:Produtores` (nome → token).
- `Kafka:TopicoDoLogDeIngestao` (`mqd.log-ingestao`), `Kafka:RetencaoDoLogDeIngestaoEmDias` (30).
