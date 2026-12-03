# Data model: Investigação e configuração

## MongoDB (banco `mqd`)

| Coleção | Documento | Índices |
|---|---|---|
| `configuracao` | `_id` (nome da seção ou `regua-ativa`), `valor` (JSON da seção ou id da régua), `versao`, `em` | `_id` |
| `historico` | os campos da spec 006 mais `secao`, `aprovador` e `propostaId` | `(entidade, entidadeId, quando)`; `(entidade, quando)` |

## Consultas no ClickHouse

- Amostra da resposta: `amostras FINAL` por `trace_id` (e `role`).
- Posição no log: `log_topico`, `log_particao` e `log_offset` de `validacoes FINAL`.
- Interações do erro por hora: `xfapi_por_erro FINAL`, até 50 por hora.
- Contrapartes afetadas: `erros_validacao FINAL` com o mesmo papel, endpoint, origem, campo e tipo.
- Erros da família no período: `erros_validacao FINAL` por `familia`, agregado por chave.

## Configuração nova (`Mqd`)

- `Configuracao:Intervalo` (30 s): releitura da configuração e da régua ativa.
- `Reguas:Pasta` (vazio): pasta com as réguas do catálogo, além da embutida.
