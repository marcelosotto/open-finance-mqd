# Implementation Plan: Zoom da instituição

**Branch**: branch atual do checkout | **Date**: 2026-12-03 | **Spec**: [spec.md](spec.md)

## Summary

Parâmetros novos nas rotas que já existem, sem tabela nova: `agrupar` e `limiares` na conformidade (pela leitura agrupada da spec 006), `de`, `ate` e `ordem` nos erros (filtro e `ORDER BY respostas` no ClickHouse) e `contraparte` nos alertas (filtro no MongoDB).

## Constitution Check

| Princípio | Como o plano atende |
|---|---|
| I. Docs como fonte da verdade | RN29, RN55 a RN57 e RN60 a RN62 |
| X. Testes primeiro | Rotas em memória e um teste no ClickHouse de verdade |
| XI. Simplicidade | Nenhuma tabela, coleção ou migração nova |

**Resultado:** sem violação.
