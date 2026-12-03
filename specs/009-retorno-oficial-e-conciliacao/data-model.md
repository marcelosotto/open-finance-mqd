# Data model: Retorno oficial e conciliação

## MongoDB (banco `mqd`), sem expiração

| Coleção | Documento | Índices |
|---|---|---|
| `retornos_oficiais` | `_id`, `tipo`, `periodo`, `arquivo` (bytes), `sha256`, `nomeDoArquivo`, `tamanho`, `linhas`, `registradoPor`, `em` | único em `sha256` |
| `tickets` | `_id` (código), `retornoId`, `family`, `endpoint`, `campo`, `tipoOficial`, `emitidoEm`, `prazo`, `resolvidoEm`, `errosLigados` | `(family, emitidoEm)` |
| `conciliacoes` | `_id` (mês), `familias` (IC, IQF e diferença), `iqdOficial`, `iqdPrevia`, `em` | `_id` |
| `itens` | `_id` (chave do item), `tipo` (`calibragem`, `investigacao`), `mes`, `family`, `ticket`, `motivo`, `situacao`, `em` | `(mes, tipo)` |
