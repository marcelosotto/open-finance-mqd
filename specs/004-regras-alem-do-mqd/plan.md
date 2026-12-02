# Implementation Plan: Regras além do MQD

**Branch**: branch atual do checkout (a spec é `004-regras-alem-do-mqd`) | **Date**: 2026-12-02 | **Spec**: [spec.md](spec.md)

## Summary

As regras que o MQD oficial não tem, com origem própria ([ADR-005](../../docs/05-adr/ADR-005-paridade-e-regras-extras.md)): `RegraInteractionId` e `RegraJanelaDeDatas` no `ValidadorDeResposta`, e `RegrasEntrePaginas` no worker, sobre o `paginacao.concluida`, com os erros no trace da primeira página ([research](research.md)).

## Technical Context

**Language/Version**: C# 14 / .NET 10. **Primary Dependencies**: nenhuma nova. **Storage**: migração 3 no ClickHouse (`erros_paginacao`). **Testing**: xunit.v3, Reqnroll (dois `.feature`), Testcontainers. **Project Type**: as bibliotecas e o serviço da spec 003.

## Constitution Check

| Princípio | Como o plano atende |
|---|---|
| I. Docs como fonte da verdade | RN30 a RN32 e RN35 a RN37, UC04 e a sequência 02 |
| II. Regra oficial por padrão | O schema não muda; as regras extras são o desvio aceito na ADR-005 |
| IV. Extras separados | Origens `header` e `business`; o IC conta só `schema` |
| VI. Dado pessoal | As regras gravam ids e datas, nenhum dado pessoal |
| VIII. Repetível | `erros_paginacao` gravado como valor, sem dobrar no reprocessamento |
| X. Testes primeiro | Testes das regras, do processador e de integração; os dois `.feature` no Reqnroll |
| XI. Simplicidade | Nenhuma dependência nova |

**Resultado:** sem violação.

## Project Structure

```text
src/Mqd.Dominio/Regras/           # IRegraDaResposta, RegraInteractionId, RegraJanelaDeDatas, RegrasEntrePaginas
src/Mqd.Validacao/                # o ValidadorDeResposta aplica as regras
src/Mqd.Servico/Ingestao/         # ProcessadorDePaginacoes; o worker lê os dois tópicos
src/Mqd.Servico/Armazenamento/    # migração 3, LeituraDaPrimeiraPagina
tests/Mqd.Testes.Unidade/Regras/, tests/Mqd.Testes.Aceitacao/Passos/RegrasPassos.cs
```

## Complexity Tracking

Sem violação da constituição a justificar.
