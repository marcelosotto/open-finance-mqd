# Implementation Plan: Período das consultas

**Branch**: branch atual do checkout | **Date**: 2026-12-03 | **Spec**: [spec.md](spec.md)

## Summary

Parâmetros novos nas rotas que já existem, sem tabela nova: `de` e `ate` nas instituições (a leitura agrupada da spec 006 já recebia a janela), `de` e `ate` no detalhe do erro (filtro por `timestamp` em `erros_validacao` e `xfapi_por_erro`) e `toStartOfMinute` na série.

## Constitution Check

| Princípio | Como o plano atende |
|---|---|
| I. Docs como fonte da verdade | RN29, RN57 e RN60 a RN62 |
| X. Testes primeiro | Rotas em memória e um teste no ClickHouse de verdade |
| XI. Simplicidade | Nenhuma tabela, coleção ou migração nova |

**Resultado:** sem violação.
