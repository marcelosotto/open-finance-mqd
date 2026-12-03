# Implementation Plan: API do back-office

**Branch**: branch atual do checkout (a spec é `010-api-do-back-office`) | **Date**: 2026-12-02 | **Spec**: [spec.md](spec.md)

## Summary

Fecha o contrato do ADR-009 sobre o que as specs 003 a 009 entregaram: quem pede em todo pedido, a busca por `busca_validacoes` com o histórico sem o hash, o corpo bruto ligado com o registro antes da leitura e o Swagger UI, com o api-do-back-office.feature inteiro como aceitação ([research](research.md), [data model](data-model.md)).

## Technical Context

**Language/Version**: C# 14 / .NET 10. **Primary Dependencies**: `Swashbuckle.AspNetCore.SwaggerUI` 9.0.6 (só a interface, a versão do BFF). **Storage**: ClickHouse (`busca_validacoes`), MongoDB (histórico). **Testing**: xunit.v3, Reqnroll (api-do-back-office.feature), Testcontainers. **Project Type**: as bibliotecas e o serviço da spec 003.

## Constitution Check

| Princípio | Como o plano atende |
|---|---|
| I. Docs como fonte da verdade | ADR-009, RN11, RN17, RN18, RN44 a RN46, RN81 a RN84 e RNF14 |
| VI. Dado pessoal | O hash só no corpo do `POST`, nunca no log nem no histórico; o corpo bruto atrás da chave e do perfil |
| X. Testes primeiro | O feature inteiro na aceitação; a busca e o corpo do log no Testcontainers |
| XI. Simplicidade | Uma dependência só de interface, a mesma do BFF |

**Resultado:** sem violação.

## Project Structure

```text
src/Mqd.Servico/Api/      # filtro de quem pede, busca pela tabela, corpo bruto, contrato e Swagger UI
src/Mqd.Servico/Armazenamento/Migracoes.cs   # 10 a 12: busca_validacoes, a visão e a carga
```

## Complexity Tracking

Sem violação da constituição a justificar.
