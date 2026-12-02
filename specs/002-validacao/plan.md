# Implementation Plan: Validação

**Branch**: branch atual do checkout (a spec é `002-validacao`) | **Date**: 2026-12-02 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/002-validacao/spec.md`

## Summary

Nasce o projeto `Mqd.Validacao`, com o `ValidadorDeResposta` do [C4](../../docs/02-arquitetura/c4/C4-codigo.md): recebe a resposta capturada, decide tamanho e amostragem, busca o schema na régua da spec 001, valida o corpo com JsonSchema.Net, descarta os erros condicionais, normaliza o campo, traduz a palavra-chave para o tipo oficial, agrupa por origem × campo × tipo, mascara o valor de exemplo e o payload de amostra e devolve o resultado, sem exceção para fora. As regras puras (caminho normalizado, máscara, amostragem, agrupamento, lista de não suportados e os tipos do resultado) ficam em `Mqd.Dominio.Validacao`, sob o portão de 100% ([research](research.md)).

## Technical Context

**Language/Version**: C# 14 / .NET 10 ([ADR-001](../../docs/05-adr/ADR-001-backend-dotnet-10.md))

**Primary Dependencies**: JsonSchema.Net 9.6, a mesma da spec 001. Nenhuma dependência nova.

**Storage**: nenhum. A gravação é da spec 003.

**Testing**: xunit.v3; Reqnroll para validacao-de-schema.feature e mascaramento.feature; NetArchTest para as fronteiras novas.

**Target Platform**: biblioteca usada pelo worker da spec 003 (contêiner Linux).

**Project Type**: biblioteca.

**Performance Goals**: página de 1.000 transações em até 150 ms válida e 400 ms inválida ([RNF13](../../docs/01-requisitos/requisitos.md#rnf13)). Schema compilado uma vez por régua e reaproveitado; corpo válido passa só pela avaliação rápida, sem a saída detalhada ([research R2](research.md#r2)).

**Constraints**: nunca lançar exceção para fora ([RN26](../../docs/01-requisitos/regras-de-negocio.md#rn26)); resposta fora da amostra ou grande demais não é lida; nenhum valor de atributo mascarado sai sem máscara.

**Scale/Scope**: 72 schemas da régua; um resultado por resposta.

## Constitution Check

| Princípio | Como o plano atende |
|---|---|
| I. Docs como fonte da verdade | Cada FR cita UC03 e as RNs; os cenários vêm dos dois `.feature` aprovados |
| II. Regra oficial por padrão | RN20 a RN25 e RN41 seguem o oficial; os desvios são os já aceitos (ADR-008 na amostragem) |
| III. Complementa, não substitui | Nada fala com o cliente oficial nem com o servidor central |
| IV. Extras separados | Só a origem `schema` nesta spec; o campo `origem` já existe para as regras da spec 004 |
| V. Fora do caminho da chamada | Biblioteca usada pelo worker, depois do log |
| VI. Dado pessoal mascarado | Máscara no valor de exemplo e no payload antes de sair da validação; teste procura o CPF em todo o resultado |
| VII. Cobertura separada | `not_validated` com motivo, fora do IC |
| VIII. Repetível | Amostragem pelo hash do `fapiInteractionId`; resultado leva régua e `schema_hash`; relógio injetado (`TimeProvider`) |
| IX. Anonimato | Varredura nos portões; nomes de bancos só os fictícios dos `.feature` |
| X. Testes primeiro | Testes de unidade e passos do Reqnroll escritos antes do código de cada fase |
| XI. Simplicidade | Nenhuma dependência nova; um projeto novo, previsto no C4 |
| XII. Roda local | Biblioteca pura, sem infraestrutura |
| XIII. Nomes oficiais | Motivos e resultados com os nomes de RN26; tipos de erro da tabela da régua |

**Resultado:** sem violação. Reavaliado depois do desenho: sem violação.

## Project Structure

### Documentation (this feature)

```text
specs/002-validacao/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── checklists/requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/
├── Mqd.Dominio/
│   └── Validacao/        # RespostaCapturada, ResultadoDaValidacao, ErroDeQualidade, FalhaDeSchema,
│                         # CaminhoNormalizado, AgrupadorDeErros, Mascarador, ConfiguracaoDaMascara,
│                         # AmostradorPorHash, ConfiguracaoDaAmostragem, EndpointsNaoSuportados
└── Mqd.Validacao/        # ValidadorDeResposta, ValidadorDeSchema (JsonSchema.Net), ConfiguracaoDaValidacao
tests/
├── Mqd.Testes.Unidade/Validacao/
├── Mqd.Testes.Aceitacao/Passos/ValidacaoPassos.cs, MascaramentoPassos.cs
└── Mqd.Testes.Arquitetura/FronteirasTests.cs     # Mqd.Validacao não depende de Mqd.Ferramentas nem do leitor OpenAPI
```

**Structure Decision**: `Mqd.Validacao` depende de `Mqd.Dominio`, `Mqd.Regua` (tabela de tipos) e JsonSchema.Net, como no C4. O domínio continua sem JsonSchema.Net. O portão de 100% passa a cobrir `Mqd.Dominio.*` inteiro, que já inclui as regras novas.

## Complexity Tracking

Sem violação da constituição a justificar.
