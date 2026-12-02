# Data Model: Fundação e régua

Nomes do [C4](../../docs/02-arquitetura/c4/C4-codigo.md). Nada aqui é gravado em banco: a régua é um arquivo embutido ([research R5](research.md#r5)).

## TravaDasSpecs (`specs.lock.json`)
| Campo | Tipo | Regra |
|---|---|---|
| `repositorio` | texto | `dono/nome` no GitHub |
| `commit` | texto | 40 hexadecimais |
| `contratos[]` | lista | `id` (API), `caminhoLocal`, `sha256` (64 hex); `id` único |

## Regua
| Campo | Tipo | Regra |
|---|---|---|
| `reguaId` | texto, 8 hex | Hash da lista ordenada de `endpoint\|versaoApi\|schemaHash` ([R4](research.md#r4)) |
| `commitDasSpecs` | texto | Igual ao do travamento |
| `versaoClienteOficial` | texto | `v.2.3.3` ([RN09](../../docs/01-requisitos/regras-de-negocio.md#rn09)) |
| `avisos[]` | `AvisoDeConversao` | Ordenados por API, endpoint e campo |
| `schemas[]` | `SchemaDeEndpoint` | Chave única `endpoint` × `versaoApi` |

Operação: `Buscar(endpoint, versaoApi) → SchemaDeEndpoint?` — nulo quando não há schema ([RN16](../../docs/01-requisitos/regras-de-negocio.md#rn16)). A régua implementa `IReguaAtiva`.

## SchemaDeEndpoint
| Campo | Tipo | Regra |
|---|---|---|
| `api` | texto | `id` do contrato no travamento (`accounts`) |
| `family` | texto | Igual a `api`, como o Coletor envia no evento |
| `endpoint` | `EndpointTemplate` | Prefixo do servidor + caminho: `/open-banking/accounts/v2/accounts/{accountId}/transactions` ([RN23](../../docs/01-requisitos/regras-de-negocio.md#rn23)) |
| `versaoApi` | texto | Versão maior da URL (`v2`) |
| `versaoSpec` | texto | `info.version` da spec (`2.5.1`); com duas na mesma versão maior, vale a mais recente ([RN06](../../docs/01-requisitos/regras-de-negocio.md#rn06)) |
| `schemaHash` | texto, 8 hex | [RN05](../../docs/01-requisitos/regras-de-negocio.md#rn05) |
| `noEscopoOficial` | booleano | [RN07](../../docs/01-requisitos/regras-de-negocio.md#rn07) |
| `schema` | JSON | JSON Schema 2020-12 com `$defs` |

## EndpointTemplate
Objeto de valor sobre o texto do template. Igualdade ordinal; começa com `/open-banking/`; sem query string.

## AvisoDeConversao
`api`, `endpoint`, `campo` (caminho JSON Pointer no schema), `palavraChave` (`pattern`), `motivo`. Igualdade pelos quatro primeiros, que é o que a lista de aceitos compara.

## EquivalenciaDeTipos
Tabela fixa palavra-chave → tipo oficial ([R7](research.md#r7)). `TipoOficial(palavraChave)` lança para palavra-chave desconhecida, e o teste garante a cobertura de todas as mantidas.

## ExcecaoDeExemplo (`config/excecoes-de-exemplo.json`)
`endpoint`, `versaoApi`, `motivo`.

## EscopoOficial (`config/escopo-oficial.json`)
`fonte`, `capturadoEm`, `familias[]`, `foraDoEscopo[]` (`endpoint`, `versaoApi`, `motivo`).
