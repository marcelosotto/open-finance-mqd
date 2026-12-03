# Implementation Plan: Retorno oficial e conciliação

**Branch**: branch atual do checkout (a spec é `009-retorno-oficial-e-conciliacao`) | **Date**: 2026-12-02 | **Spec**: [spec.md](spec.md)

## Summary

O leitor do arquivo provisório, o IR e a conciliação no domínio; o retorno, os tickets, as conciliações e os itens no MongoDB; a carga pela API com o arquivo imutável, a ligação ao erro interno, o IR na prévia e a conciliação com os itens ([research](research.md), [data model](data-model.md)).

## Technical Context

**Language/Version**: C# 14 / .NET 10. **Primary Dependencies**: as da spec 008, sem dependência nova. **Storage**: MongoDB. **Testing**: xunit.v3, Reqnroll (conciliacao.feature), Testcontainers. **Project Type**: as bibliotecas e o serviço da spec 003.

## Constitution Check

| Princípio | Como o plano atende |
|---|---|
| I. Docs como fonte da verdade | UC09, UC10, RN53, RN70 a RN72, PA02 (proposta), PA10 e a sequência 05 |
| II. Regra oficial por padrão | Fórmulas do IQD da F01; o IR dos tickets como na F01 |
| VIII. Repetível | O arquivo guardado como veio, com o SHA-256; a conciliação refeita dá o mesmo |
| X. Testes primeiro | Leitor, IR e conciliação com 100% no domínio; MongoDB no Testcontainers |
| XI. Simplicidade | CSV provisório, trocável só no leitor |

**Resultado:** sem violação.

## Project Structure

```text
src/Mqd.Dominio/RetornoOficial/    # LeitorDoRetorno, Ticket, IqdOficial, IndiceDeResolucao, Conciliacao
src/Mqd.Servico/RetornoOficial/    # repositório (MongoDB e memória), ServicoDoRetorno, FonteDoIr
src/Mqd.Servico/Api/               # RotasDoRetorno: retornos, arquivo, conciliações
```

## Complexity Tracking

Sem violação da constituição a justificar.
