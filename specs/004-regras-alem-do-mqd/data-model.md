# Data Model: Regras além do MQD

| Mudança | Detalhe |
|---|---|
| `validacoes.erros_paginacao` (migração 3) | `UInt32 DEFAULT 0`: os erros entre páginas gravados na primeira página (RN37) |
| `erros_validacao` | Linhas de origem `header` e `business`, com os tipos `interaction_id_ausente`, `interaction_id_divergente`, `fora_da_janela`, `total_records_divergente` e `transaction_id_repetido` |
| API `errosNegocio` | `erros_negocio + erros_paginacao` |
