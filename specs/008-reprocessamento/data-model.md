# Data model: Reprocessamento

## ClickHouse (migrações 7 a 9)

- `validacoes` e `erros_validacao` ganham `reprocessamento_id String DEFAULT ''`.
- `resultados_substituidos`: `substituida_em`, `reprocessamento_id`, `tabela`, `role`, `trace_id`, `regua_antiga`, `regua_nova`, `linha` (a linha antiga em JSON). `ReplacingMergeTree`, partição mensal, TTL da retenção dos resultados (90 dias).

## MongoDB (banco `mqd`)

| Coleção | Documento | Índices |
|---|---|---|
| `reprocessamentos` | `_id`, `de`, `ate`, `reguaId`, `estado` (`pendente`, `em_andamento`, `concluido`, `falhou`), `pedidoEm`, `iniciadoEm`, `concluidoEm`, `usuario`, `lidas`, `gravadas`, `antes`, `depois` (IC por endpoint), `erro` | `(estado, pedidoEm)` |
