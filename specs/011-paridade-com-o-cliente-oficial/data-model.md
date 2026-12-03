# Data model: Paridade com o cliente oficial

Sem tabela nem coleção nova. Dois arquivos versionados em `tests/Paridade`, um caso por linha:

| Arquivo | Conteúdo |
|---|---|
| `corpus.json` | `formato`, `reguaId`, `commitDasSpecs`, `bases` (`endpoint`, `versaoApi`, `corpo`) e `casos` (`id`, `base`, `operacao` `remover`, `definir` ou `alongar`, `ponteiro` e `valor`) |
| `resultado-do-oficial.json` | `formato`, `clienteOficial`, `commitDoCliente`, `reguaId` e `casos` (`id`, `resultado` `valid` ou `invalid`, `erros` como pares campo e descrição do oficial) |

O `x-fapi-interaction-id` de cada caso é um UUID v4 tirado do SHA-256 de `paridade|<id>`, para ligar o relatório ao caso.
