# Tasks: Fundação e régua

**Input**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/)

**Testes primeiro** ([princípio X](../../.specify/memory/constitution.md)): em cada história, o teste é escrito e falha antes do código.

## Phase 1: Setup

- [ ] T001 Criar `global.json` (SDK 10.0.100, `latestFeature`), `Directory.Build.props`, `Directory.Packages.props` (versões do Coletor: Microsoft.OpenApi 3.11.0, Microsoft.OpenApi.YamlReader 3.11.0, JsonSchema.Net 9.6.0, xunit.v3 3.2.2, xunit.runner.visualstudio 3.1.5, Microsoft.NET.Test.Sdk 18.11.0, Reqnroll.xunit.v3 3.3.4, coverlet.collector 10.1.0, NetArchTest.Rules 1.3.2, Microsoft.Extensions.TimeProvider.Testing 10.11.0), `.editorconfig` e `.gitignore` (inclui `.specs/`, `bin/`, `obj/`, `TestResults/`, `*.feature.cs`) na raiz
- [ ] T002 Criar `Mqd.slnx` com `src/Mqd.Dominio`, `src/Mqd.Regua`, `tools/Mqd.Ferramentas`, `tests/Mqd.Testes.Unidade`, `tests/Mqd.Testes.Aceitacao` (Reqnroll, `reqnroll.json` com `language.feature = pt`, liga `docs/01-requisitos/gherkin/regua.feature`) e `tests/Mqd.Testes.Arquitetura`; `tests/Directory.Build.props` com `<Using Include="Xunit"/>`
- [ ] T003 Criar `specs.lock.json` copiando repositório, commit `7bdb9c1a6c4c265d7aabcdbc662f94c61718135e` e os 15 contratos com SHA-256 do travamento do Coletor

## Phase 2: Foundational

- [ ] T004 Teste e implementação de `TravaDasSpecs` (leitura, `commit` com 40 hex, `id` único, `sha256` com 64 hex) em `src/Mqd.Regua/Travamento/TravaDasSpecs.cs` e `tests/Mqd.Testes.Unidade/Regua/TravaDasSpecsTests.cs`
- [ ] T005 Comandos `specs baixar` e `specs verificar` em `tools/Mqd.Ferramentas/Comandos/` (baixar como `BaixarSpecs` do Coletor; verificar nomeia arquivo divergente, faltando ou sobrando), com testes usando `HttpMessageHandler` falso e pasta temporária em `tests/Mqd.Testes.Unidade/Ferramentas/`
- [ ] T006 [P] Entidades do domínio em `src/Mqd.Dominio/Regua/`: `EndpointTemplate` (começa com `/open-banking/`, sem query string, igualdade ordinal), `SchemaDeEndpoint`, `AvisoDeConversao` (igualdade por `api`, `endpoint`, `campo`, `palavraChave`), `Regua` com `Buscar(endpoint, versaoApi)` que devolve nulo sem schema e `IReguaAtiva`; testes em `tests/Mqd.Testes.Unidade/Dominio/`

## Phase 3: User Story 2 — Conversão (P1)

Vem antes da US1 porque a geração depende dela. Teste independente: trechos sintéticos convertidos e comparados com o JSON Schema esperado.

- [ ] T007 [US2] Testes do conversor em `tests/Mqd.Testes.Unidade/Regua/ConversorOpenApiTests.cs`: `$ref` vira `#/$defs/X` só com os alcançados, ciclo termina, `nullable: true` vira `type: [t, "null"]`, `additionalProperties` só quando declarado, `format` só `date`/`date-time`, descarte de `example`, `description`, `discriminator`, `readOnly` e `x-*`, `allOf`/`oneOf`/`anyOf` mantidos, `$schema` 2020-12
- [ ] T008 [US2] Implementar `ConversorDeSchema` sobre `JsonNode` em `src/Mqd.Regua/Conversao/ConversorDeSchema.cs` até T007 passar
- [ ] T009 [US2] Leitura das specs com Microsoft.OpenApi (resolve resposta por `$ref`, reserializa como 3.0 JSON, monta `endpoint` = prefixo do `servers[0]` + caminho, `versaoApi` da URL, `versaoSpec` de `info.version`) em `src/Mqd.Regua/Leitura/LeitorDeSpecs.cs`, com teste sobre um YAML mínimo em `tests/Mqd.Testes.Unidade/Regua/LeitorDeSpecsTests.cs`

## Phase 4: User Story 3 — Avisos (P1)

- [ ] T010 [US3] Testes: `pattern` que não compila no .NET vira `AvisoDeConversao` com campo em JSON Pointer e sai do schema; `ConferenciaDeAvisos` falha com aviso novo e com aviso aceito ausente, nomeando endpoint e campo, em `tests/Mqd.Testes.Unidade/Regua/AvisosTests.cs`
- [ ] T011 [US3] Implementar no `ConversorDeSchema` e em `src/Mqd.Regua/Conversao/ConferenciaDeAvisos.cs`; criar `config/avisos-aceitos.json` (lista vazia esperada, [R3](research.md#r3))

## Phase 5: User Story 1 — Régua gerada (P1) 🎯 MVP

Teste independente: gerar a régua no commit fixado e conferir schema, hash e versão em toda operação `GET` 2xx `application/json`.

- [ ] T012 [US1] Testes de `HashDoSchema` (8 hex minúsculos do SHA-256 da forma canônica, ordem das chaves não muda o hash) e do `reguaId` em `tests/Mqd.Testes.Unidade/Regua/HashDoSchemaTests.cs`
- [ ] T013 [US1] Implementar `src/Mqd.Regua/Conversao/HashDoSchema.cs`
- [ ] T014 [US1] `GeradorDeRegua` (trava + pasta → `Regua`, ordenada, operação repetida é erro) e serialização no formato de [contracts/regua.schema.json](contracts/regua.schema.json) em `src/Mqd.Regua/Geracao/`; `ReguaEmbutida` lê `src/Mqd.Regua/Recursos/regua.json` como recurso
- [ ] T015 [US1] Comandos `regua gerar` e `regua conferir` em `tools/Mqd.Ferramentas/Comandos/`, com teste de que gerar duas vezes dá os mesmos bytes
- [ ] T016 [US1] Rodar `specs baixar`, `specs verificar` e `regua gerar`; versionar `src/Mqd.Regua/Recursos/regua.json` (72 schemas esperados, [R1](research.md#r1))
- [ ] T017 [US1] Montador de exemplo ([R6](research.md#r6)) em `src/Mqd.Regua/Exemplos/MontadorDeExemplo.cs` e teste que valida o exemplo de cada schema da régua embutida com JsonSchema.Net, com `config/excecoes-de-exemplo.json` (`endpoint`, `versaoApi`, `motivo`) e falha para exceção que passou a valer, em `tests/Mqd.Testes.Unidade/Regua/ExemplosTests.cs`

## Phase 6: User Story 4 — Busca e escopo (P1)

- [ ] T018 [US4] Testes: versão mais recente vence dentro da mesma versão maior (trava sintética com 2.4.2 e 2.5.1), `noEscopoOficial` pelo `config/escopo-oficial.json` (`fonte`, `capturadoEm`, `familias[]`, `foraDoEscopo[]`), busca sem schema devolve nulo, em `tests/Mqd.Testes.Unidade/Regua/BuscaTests.cs`
- [ ] T019 [US4] Implementar no `GeradorDeRegua` e criar `config/escopo-oficial.json` com as 15 famílias ([R7](research.md#r7))

## Phase 7: User Story 5 — Tipos de erro (P2)

- [ ] T020 [US5] Teste: toda palavra-chave mantida pela conversão está em `EquivalenciaDeTipos` ou é estrutural; mapeamentos de [R7](research.md#r7) em `tests/Mqd.Testes.Unidade/Regua/EquivalenciaDeTiposTests.cs`
- [ ] T021 [US5] Implementar `src/Mqd.Regua/Conversao/EquivalenciaDeTipos.cs`

## Phase 8: User Story 6 — Portões (P2)

- [ ] T022 [US6] Comando `cobertura conferir` (100% de linhas e ramos no domínio `Mqd.Dominio.*;Mqd.Regua.Conversao.*`, 80% de linhas no total), como `ConferirCobertura` do Coletor, com teste em `tests/Mqd.Testes.Unidade/Ferramentas/`
- [ ] T023 [US6] Comando `anonimato varrer` (lista de `--termos` ou `MQD_TERMOS_PROIBIDOS`, palavra inteira, sem diferenciar maiúsculas, arquivos versionados e mensagens dos commits locais não enviados; falha sem lista; não repete o termo na saída), com teste
- [ ] T024 [US6] Teste de arquitetura em `tests/Mqd.Testes.Arquitetura/FronteirasTests.cs`: `Mqd.Dominio` não depende de nenhum outro projeto nem de Microsoft.OpenApi ou JsonSchema.Net
- [ ] T025 [US6] `tools/portoes-no-docker.sh` (contêiner `sdk:10.0`, socket do Docker, `TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal`, lista de termos montada só leitura; restaurar, formatação, build `-warnaserror`, specs, `regua conferir`, testes com cobertura, `cobertura conferir`, `anonimato varrer`)

## Phase 9: Aceitação e polimento

- [ ] T026 Passos do Reqnroll para os cenários de `regua.feature` desta spec em `tests/Mqd.Testes.Aceitacao/Passos/ReguaPassos.cs`; os cenários que dependem da ativação ("Ativar não reescreve o passado") e da validação ("Endpoint fora da tabela oficial", na parte do resultado) ficam com a etiqueta `@spec-007`/`@spec-002` e são contados como adiados pelo script
- [ ] T027 Rodar `bash tools/portoes-no-docker.sh` até ficar verde e atualizar o `README.md` (situação e como rodar os portões)

## Dependencies

- Setup → Foundational → US2 → US3 → US1 → US4 → US5 → US6 → Aceitação.
- US5 e US6 (T020 a T025) podem andar em paralelo com US1 e US4 depois da Foundational.

## Implementation Strategy

MVP: até T017, a régua gerada e embutida. O resto fecha os portões e a aceitação, que é o que a constituição exige para dar a spec por pronta.
