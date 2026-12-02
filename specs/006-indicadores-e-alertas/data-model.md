# Data model: Indicadores e alertas

## MongoDB (banco `mqd`)

| Coleção | Documento | Índices |
|---|---|---|
| `erros_qualidade` | `_id` (chave do erro), `role`, `contraparte`, `endpoint`, `origemRegra`, `campo`, `tipoOficial`, `estado`, `primeiraVez`, `ultimaVez`, `primeiraEvidencia`, `resolvidoEm` | `_id` |
| `alertas` | `_id`, `gatilho`, `nivel`, `estado`, `role`, `contraparte`, `alvo`, `chave`, `chaveAberta`, `abertoEm`, `atualizadoEm`, `evidencia`, `destinos`, `janelasNormais`, `versao` | único parcial em `chaveAberta`; `(estado, atualizadoEm)` |
| `historico` | `_id`, `quando`, `entidade`, `entidadeId`, `acao`, `antes`, `depois`, `usuario`, `perfil`, `motivo`, `correlationId` | `(entidade, entidadeId, quando)` |

## Consultas no ClickHouse

- Contagens por janela e corte, de `validacoes FINAL` (R1).
- Erros com a primeira e a última vez, a primeira evidência, o esperado e o valor de exemplo, de `erros_validacao FINAL`.
- Até 5 `x-fapi-interaction-id` do erro, de `xfapi_por_erro`.
- Atraso da ingestão: maior `validado_em − timestamp` nos últimos 5 minutos.

## Configuração nova (`Mqd`)

- `Indicadores`: `Verde` (0,99), `Amarelo` (0,95, mínimo 0,95), `CoberturaMinima` (0,80), `ValidadasMinimas` (30), `AmbienteDaPrevia` (`producao`), `LimiarDoA3` (0,95, mínimo 0,95).
- `Ciclo`: `JanelaSemOcorrencia` (24 h), `ValidadasParaResolver` (30).
- `Alertas`: `RitmoCurto` (5 min), `RitmoLongo` (1 h), `Niveis` (por gatilho), `Webhooks` (`Chat`, `Incidentes`, `Conformidade`), `AtrasoMaximo` (15 min).
- `ClienteOficial`: `Prometheus` (URL), `ConsultaDeRelatorios`, `ConsultaDeDisponibilidade`.
- `Mongo`: `Conexao`, `Banco` (`mqd`).
