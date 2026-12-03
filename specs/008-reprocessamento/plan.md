# Implementation Plan: Reprocessamento

**Branch**: branch atual do checkout (a spec é `008-reprocessamento`) | **Date**: 2026-12-02 | **Spec**: [spec.md](spec.md)

## Summary

O pedido de reprocessamento conferido no domínio (período na retenção, régua no catálogo), guardado no MongoDB e executado pelo worker: relê o período nos tópicos do MQD, valida com a régua pedida, guarda os resultados antigos como substituídos e grava os novos, sem amostras e sem alerta ([research](research.md), [data model](data-model.md)).

## Technical Context

**Language/Version**: C# 14 / .NET 10. **Primary Dependencies**: as da spec 007, sem dependência nova. **Storage**: MongoDB (pedidos), ClickHouse (resultados e substituídos), Kafka (releitura). **Testing**: xunit.v3, Reqnroll (reprocessamento.feature e alertas.feature), Testcontainers. **Project Type**: as bibliotecas e o serviço da spec 003.

## Constitution Check

| Princípio | Como o plano atende |
|---|---|
| I. Docs como fonte da verdade | UC11, RN76, RN77, RNF06 e a sequência 03 |
| VI. Dado pessoal | Nenhuma amostra nova; a linha substituída já estava mascarada |
| VIII. Repetível | A mesma régua dá o mesmo resultado; a amostragem é determinística (ADR-008) |
| X. Testes primeiro | Pedido no domínio com 100%; executor com fakes; Kafka, ClickHouse e MongoDB no Testcontainers |
| XI. Simplicidade | Uma tabela de substituídos e a `FINAL` que já existe, sem filtro de régua nas consultas |

**Resultado:** sem violação.

## Project Structure

```text
src/Mqd.Dominio/Reprocessamento/   # PedidoDeReprocessamento, EstadoDoReprocessamento
src/Mqd.Servico/Reprocessamento/   # repositório (MongoDB e memória), leitura do período no Kafka, substituição no ClickHouse, executor
src/Mqd.Servico/Api/               # RotasDaOperacao: pedir e acompanhar
```

## Complexity Tracking

Sem violação da constituição a justificar.
