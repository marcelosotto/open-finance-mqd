# Implementation Plan: Ingestão e gravação

**Branch**: branch atual do checkout (a spec é `005-ingestao-e-gravacao`) | **Date**: 2026-12-02 | **Spec**: [spec.md](spec.md)

## Summary

Completa a UC01 sobre a fatia da spec 003: deduplicação por `eventId` e cota de amostras no Redis, amostras e interações por erro no ClickHouse, log de ingestão pelo tópico próprio, taxa por produtor com 429 e o docker compose do repositório ([research](research.md), [data model](data-model.md)).

## Technical Context

**Language/Version**: C# 14 / .NET 10. **Primary Dependencies**: StackExchange.Redis 2.9.32 e Testcontainers.Redis 4.16.0, as versões do Coletor. **Storage**: migrações 4 a 6 no ClickHouse; Redis. **Testing**: xunit.v3, Reqnroll (ingestao.feature e mascaramento.feature sem adiados), Testcontainers. **Project Type**: as bibliotecas e o serviço da spec 003.

## Constitution Check

| Princípio | Como o plano atende |
|---|---|
| I. Docs como fonte da verdade | RN13, RN29, RN43, RN44, ADR-003, ADR-004 e o modelo de dados |
| II. Regra oficial por padrão | Amostras de 1 a 10, padrão 5, como no oficial (F08) |
| VI. Dado pessoal | Amostra só mascarada, retenção de 7 dias, cota com falha fechada; log de ingestão sem corpo |
| VII. Durável | O 202 só sai com eventos e registros confirmados; o `eventId` só é marcado depois da gravação |
| VIII. Repetível | Hora da amostra pelo `timestamp` da resposta |
| X. Testes primeiro | Testes do balde, do leitor de `eventId`, da gravação do lote e do Redis real |
| XI. Simplicidade | Duas dependências, já usadas na plataforma; MongoDB só na 006 |

**Resultado:** sem violação.

## Project Structure

```text
src/Mqd.Dominio/Ingestao/         # LimiteDeTaxa, IdDoEvento, ConfiguracaoDasAmostras, ChaveDaCota
src/Mqd.Servico/Estado/           # IDeduplicacao, ICotaPorHora: Redis e memória
src/Mqd.Servico/Ingestao/         # GravacaoDoLote; o worker lê também o tópico do log de ingestão
src/Mqd.Servico/Ingestor/         # produtores, taxa e registros de ingestão
src/Mqd.Servico/Armazenamento/    # migrações 4 a 6, IGravadorDeLinhas
docker-compose.yml                # o Validador MQD sozinho
```

## Complexity Tracking

Sem violação da constituição a justificar.
