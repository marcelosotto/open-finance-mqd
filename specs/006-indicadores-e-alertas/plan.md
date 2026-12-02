# Implementation Plan: Indicadores e alertas

**Branch**: branch atual do checkout (a spec é `006-indicadores-e-alertas`) | **Date**: 2026-12-02 | **Spec**: [spec.md](spec.md)

## Summary

Indicadores (IC, cobertura, conformidade ampliada, semáforo), prévia do IQD, ciclo de vida do erro e os gatilhos A1 a A5 no domínio, com um papel novo, o **avaliador**, que roda nos dois ritmos, guarda o estado no MongoDB e avisa pelos webhooks do nível. A API entrega as rotas de indicadores, instituições, erros e alertas do contrato ([research](research.md), [data model](data-model.md)).

## Technical Context

**Language/Version**: C# 14 / .NET 10. **Primary Dependencies**: MongoDB.Driver 3.13.0 e Testcontainers.MongoDb 4.16.0, as versões do Coletor. **Storage**: MongoDB (estado), ClickHouse (leitura). **Testing**: xunit.v3, Reqnroll (conformidade.feature e alertas.feature), Testcontainers. **Project Type**: as bibliotecas e o serviço da spec 003.

## Constitution Check

| Princípio | Como o plano atende |
|---|---|
| I. Docs como fonte da verdade | RN15, RN50 a RN57, RN60 a RN62, RN65 a RN69, RN73, UC05 a UC07, UC14 e a sequência 04 |
| II. Regra oficial por padrão | Fórmulas do IQD e o limiar de 0,95 da F01; nenhum limiar abaixo do oficial (RN81) |
| IV. Extras separados | O IC só com `schema`; a conformidade ampliada ao lado, nunca no lugar |
| VI. Dado pessoal | A evidência leva só o valor já mascarado e os `x-fapi-interaction-id` |
| VIII. Repetível | Indicadores lidos com `FINAL`, sem contagem em dobro |
| X. Testes primeiro | Domínio com 100%, avaliador com fakes, MongoDB e API no Testcontainers |
| XI. Simplicidade | Uma dependência nova, prevista no ADR-004; sem visões materializadas antes do teste de carga |

**Resultado:** sem violação.

## Project Structure

```text
src/Mqd.Dominio/Indicadores/      # Contagem, Limiares, Semaforo, PreviaDoIqd, SaudeDoClienteOficial
src/Mqd.Dominio/Ciclo/            # EstadoDoErro, CicloDoErro
src/Mqd.Dominio/Alertas/          # Gatilho, Nivel, Alerta, CicloDoAlerta, PoliticaDeAlertas, Gatilhos
src/Mqd.Servico/Indicadores/      # LeituraDeIndicadores (ClickHouse), ClienteOficialPrometheus, LagDoLog
src/Mqd.Servico/Estado/           # IRepositorioDeEstado: MongoDB e memória
src/Mqd.Servico/Avaliacao/        # Avaliador (dois ritmos), Notificador
src/Mqd.Servico/Api/              # rotas de indicadores, instituições, erros e alertas
```

## Complexity Tracking

Sem violação da constituição a justificar.
