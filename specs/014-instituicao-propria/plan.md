# Implementation Plan: Instituição própria

**Branch**: branch atual do checkout | **Date**: 2026-12-03 | **Spec**: [spec.md](spec.md)

## Summary

Uma opção, `OpcoesDosIndicadores.InstituicaoPropria`, e um filtro `NOT (role = 'CLIENT' AND contraparte = …)` no filtro comum da leitura dos indicadores (série, agrupada, painel e A4) e na lista de erros. Sem tabela nova.

## Constitution Check

| Princípio | Como o plano atende |
|---|---|
| I. Docs como fonte da verdade | RN58 nova, ligada a RN57 e RN15 |
| X. Testes primeiro | Rotas em memória e o ClickHouse de verdade |
| XI. Simplicidade | Um filtro, nenhuma migração |

**Resultado:** sem violação.
