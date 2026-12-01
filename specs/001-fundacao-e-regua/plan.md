# Implementation Plan: Fundação e régua

**Branch**: branch atual do checkout (a spec é `001-fundacao-e-regua`) | **Date**: 2026-12-01 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/001-fundacao-e-regua/spec.md`

## Summary

A solução .NET 10 do Validador MQD nasce com o domínio e a régua. Uma ferramenta de linha de comando baixa as specs oficiais no commit travado (o mesmo do Simulador e do Coletor), confere os SHA-256, converte cada operação `GET` 2xx `application/json` em JSON Schema 2020-12 pelas regras RN02 e RN03, calcula o `schema_hash` e grava a régua num arquivo versionado. Esse arquivo vai embutido no pacote e é a régua ativa até a spec 007. Os portões rodam num script único dentro do contêiner do SDK, como no Coletor ([research](research.md)).

## Technical Context

**Language/Version**: C# 14 / .NET 10 ([ADR-001](../../docs/05-adr/ADR-001-backend-dotnet-10.md))

**Primary Dependencies**: Microsoft.OpenApi e Microsoft.OpenApi.YamlReader 3.11 (leitura das specs), JsonSchema.Net 9.6 (validação 2020-12, usada no teste dos exemplos e na spec 002). As mesmas versões do Coletor.

**Storage**: nenhum. A régua é um arquivo JSON versionado e embutido (`src/Mqd.Regua/Recursos/regua.json`).

**Testing**: xunit.v3, Reqnroll.xunit.v3 (regua.feature em português), NetArchTest (fronteiras), coverlet (cobertura).

**Target Platform**: contêiner Linux (`mcr.microsoft.com/dotnet/sdk:10.0` nos portões; `aspnet:10.0` nas imagens das specs seguintes).

**Project Type**: serviço de back-end com bibliotecas e uma ferramenta de linha de comando.

**Performance Goals**: carregar a régua embutida em menos de 2 s na subida; buscar o schema de um endpoint em tempo constante (dicionário).

**Constraints**: sem rede na subida; geração determinística (mesmo commit, mesmos bytes); nenhum schema escrito à mão.

**Scale/Scope**: 15 specs, 72 operações `GET` 2xx `application/json` no commit `7bdb9c1a…` (levantamento em [research R1](research.md#r1)).

## Constitution Check

| Princípio | Como o plano atende |
|---|---|
| I. Docs como fonte da verdade | Cada requisito cita RN, UC, ADR e PR; a tabela de tipos e o escopo oficial vêm de F16 e F12, em arquivos com a fonte |
| II. Regra oficial por padrão | A conversão segue RN02 e RN03; a fonte dos schemas é o desvio já aceito na ADR-002 |
| III. Complementa, não substitui | Nada aqui fala com o servidor central ou com o cliente oficial |
| IV. Extras separados | Não se aplica (só a régua de schema) |
| V. Fora do caminho da chamada | Não se aplica nesta spec |
| VI. Dado pessoal mascarado | A régua não tem dado pessoal; os exemplos das specs são fictícios |
| VII. Cobertura separada | Não se aplica nesta spec |
| VIII. Repetível | Hash por serialização canônica; régua com identificador, commit e hash ([research R4](research.md#r4)); relógio injetável |
| IX. Anonimato | Varredura de termos proibidos nos portões ([research R8](research.md#r8)) |
| X. Testes primeiro | Cenários de regua.feature no Reqnroll e testes de unidade antes do código; 100% no domínio e 80% no total |
| XI. Simplicidade | Só as dependências que o Coletor já usa; nenhuma nova |
| XII. Roda local | Portões em contêiner; a régua sobe sem rede |
| XIII. Nomes oficiais | Tipos de erro com os nomes do cliente oficial; projetos `Mqd.*` como no C4 |

**Resultado:** sem violação. Reavaliado depois do desenho: sem violação.

## Project Structure

### Documentation (this feature)

```text
specs/001-fundacao-e-regua/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── regua.schema.json      # formato do arquivo da régua embutida
│   └── ferramentas.md         # comandos da ferramenta
└── tasks.md                   # /speckit-tasks
```

### Source Code (repository root)

```text
Mqd.slnx
Directory.Build.props, Directory.Packages.props, global.json, .editorconfig
specs.lock.json                         # repositório, commit e SHA-256 das specs
config/
├── escopo-oficial.json                 # famílias e endpoints validados pelo MQD oficial (F12)
├── avisos-aceitos.json                 # lista fechada de avisos de conversão (RN04)
└── excecoes-de-exemplo.json            # exemplos que não passam, com motivo
                                        # (a lista de termos proibidos fica fora do repositório, R8)
src/
├── Mqd.Dominio/                        # Regua, SchemaDeEndpoint, EndpointTemplate, AvisoDeConversao, IReguaAtiva
└── Mqd.Regua/
    ├── Travamento/                     # leitura do specs.lock.json e conferência de SHA-256
    ├── Conversao/                      # ConversorOpenApi, HashDoSchema, EquivalenciaDeTipos
    ├── Exemplos/                       # montagem do exemplo a partir dos `example` dos campos
    └── Recursos/regua.json             # régua gerada, embutida
tools/
└── Mqd.Ferramentas/                    # specs baixar|verificar, regua gerar|conferir, cobertura conferir, anonimato varrer
tests/
├── Mqd.Testes.Unidade/
├── Mqd.Testes.Aceitacao/               # regua.feature
└── Mqd.Testes.Arquitetura/
tools/portoes-no-docker.sh              # portões, como o cobertura-no-docker.sh do Coletor
```

**Structure Decision**: projetos `Mqd.*` do [C4](../../docs/02-arquitetura/c4/C4-codigo.md). Nesta spec nascem só `Mqd.Dominio` e `Mqd.Regua`; `Mqd.Validacao`, `Mqd.Ingestor`, `Mqd.Ingestao` e `Mqd.Api` nascem nas specs 002 e 003. O teste de integração com Testcontainers nasce na spec 003, a primeira com infraestrutura.

## Complexity Tracking

Sem violação da constituição a justificar.
