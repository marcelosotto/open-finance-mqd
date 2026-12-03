# Implementation Plan: Investigação e configuração

**Branch**: branch atual do checkout (a spec é `007-investigacao-e-configuracao`) | **Date**: 2026-12-02 | **Spec**: [spec.md](spec.md)

## Summary

A configuração editável no domínio, com as regras de RN81, guardada no MongoDB e relida a cada 30 segundos por todos os papéis; o catálogo de réguas com a ativação, que o worker aplica a partir do lote seguinte; e as rotas de investigação (erro, corpo, validação com aviso), exportação de evidência, configuração, histórico e réguas do contrato ([research](research.md), [data model](data-model.md)).

## Technical Context

**Language/Version**: C# 14 / .NET 10. **Primary Dependencies**: as da spec 006, sem dependência nova. **Storage**: MongoDB (configuração, régua ativa, histórico), ClickHouse (leitura), Kafka (leitura do corpo pelo offset). **Testing**: xunit.v3, Reqnroll (investigacao.feature, reprocessamento.feature e regua.feature), Testcontainers. **Project Type**: as bibliotecas e o serviço da spec 003.

## Constitution Check

| Princípio | Como o plano atende |
|---|---|
| I. Docs como fonte da verdade | RN08, RN25, RN29, RN40 a RN46, RN62, RN74, RN80 a RN83, UC08, UC12, UC13 e a sequência 03; a rota nova entra no contrato |
| II. Regra oficial por padrão | Nenhum limiar abaixo do oficial, `companyCnpj` sempre na máscara, A3 sempre vermelho |
| VI. Dado pessoal | O corpo do log é mascarado em memória e nunca gravado; a exportação só leva valores mascarados |
| VIII. Repetível | A troca de régua não reescreve resultados; um lote usa uma régua só |
| X. Testes primeiro | Regras da configuração com 100% no domínio; rotas com fakes; MongoDB no Testcontainers |
| XI. Simplicidade | Releitura periódica em vez de mensageria; catálogo por pasta em vez de geração pela API |

**Resultado:** sem violação.

## Project Structure

```text
src/Mqd.Dominio/Configuracao/      # Configuracao, seções, ConferenciaDaConfiguracao
src/Mqd.Servico/Configuracao/      # FormatoDaConfiguracao, IRepositorioDeConfiguracao, ConfiguracaoVigente, CatalogoDeReguas
src/Mqd.Servico/Ingestao/          # ValidacaoVigente: processadores trocados pela régua e configuração vigentes
src/Mqd.Servico/Api/               # RotasDaInvestigacao, RotasDaConfiguracao, LeituraDaInvestigacao, LeituraDoLog
```

## Complexity Tracking

Sem violação da constituição a justificar.
