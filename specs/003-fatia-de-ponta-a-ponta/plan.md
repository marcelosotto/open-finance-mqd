# Implementation Plan: Fatia de ponta a ponta

**Branch**: branch atual do checkout (a spec é `003-fatia-de-ponta-a-ponta`) | **Date**: 2026-12-02 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/003-fatia-de-ponta-a-ponta/spec.md`

## Summary

O Validador MQD passa a rodar: uma imagem com três papéis. O **ingestor** recebe o lote gzip do Coletor no contrato 0.5.0, confere só o envelope e grava no Redpanda antes do 202. O **worker** lê `mqd.resposta.capturada` em lote, valida com a spec 002 e grava `validacoes` e `erros_validacao` no ClickHouse, com migrações versionadas. A **API** responde a busca do Atendimento, o detalhe por `fapiInteractionId` e os erros de qualidade. No compose do back-office, ela entra no lugar do ingestor falso e do dublê ([research](research.md)).

## Technical Context

**Language/Version**: C# 14 / .NET 10, ASP.NET Core mínimo ([ADR-001](../../docs/05-adr/ADR-001-backend-dotnet-10.md))

**Primary Dependencies**: Confluent.Kafka 2.12; ClickHouse pela interface HTTP; as mesmas versões do Coletor.

**Storage**: Redpanda (log, 7 dias) e ClickHouse (banco `mqd`, 90 dias).

**Testing**: xunit.v3, WebApplicationFactory, Reqnroll (ingestao.feature), Testcontainers.Redpanda e Testcontainers.ClickHouse.

**Target Platform**: contêiner Linux (`aspnet:10.0`), no compose do back-office.

**Project Type**: serviço web com worker.

**Performance Goals**: ingestor responde só depois do log ([RNF02](../../docs/01-requisitos/requisitos.md#rnf02)); resposta no indicador em minutos ([RNF03](../../docs/01-requisitos/requisitos.md#rnf03)).

**Constraints**: nenhum evento aceito se perde ([RNF04](../../docs/01-requisitos/requisitos.md#rnf04)); o corpo nunca é recusado pelo conteúdo ([RN11](../../docs/01-requisitos/regras-de-negocio.md#rn11)); valores na SQL só como parâmetros.

**Scale/Scope**: o tráfego do ambiente local (cerca de 10 mil fluxos de coleta).

## Constitution Check

| Princípio | Como o plano atende |
|---|---|
| I. Docs como fonte da verdade | FRs citam UC01, UC08, RN10 a RN18, ADR-003, ADR-004 e ADR-009; desvios do C4 e do modelo de dados registrados no research |
| II. Regra oficial por padrão | A validação é a da spec 002; o ingestor não muda veredito |
| III. Complementa, não substitui | Nada fala com o cliente oficial |
| IV. Extras separados | Contagens por origem já separadas em `validacoes` |
| V. Fora do caminho da chamada | 202 depois do log; a validação é assíncrona no worker |
| VI. Dado pessoal mascarado | Só o resultado mascarado vai ao ClickHouse; pseudônimos atrás da chave de implantação; documento em claro no envelope é recusado |
| VII. Cobertura separada | `not_validated` gravado com o motivo |
| VIII. Repetível | Posição no log gravada; `ReplacingMergeTree` por `trace_id`; régua e hash em cada linha |
| IX. Anonimato | Varredura nos portões; só bancos fictícios |
| X. Testes primeiro | Envelope, processador e consulta com testes de unidade; ingestao.feature no Reqnroll; integração com contêineres |
| XI. Simplicidade | Um projeto de serviço; nenhuma dependência além das do Coletor |
| XII. Roda local | Compose do back-office e Testcontainers |
| XIII. Nomes oficiais | Campos do contrato de entrada e do contrato da API |

**Resultado:** sem violação. Reavaliado depois do desenho: sem violação; o desvio do C4 (um projeto de serviço) está em [research R3](research.md#r3).

## Project Structure

```text
src/
├── Mqd.Dominio/Ingestao/       # ConferenciaDoEnvelope, ChaveDaParticao, TiposDeEvento
├── Mqd.Servico/
│   ├── Ingestor/               # RotasDoIngestor, LogKafka, CriacaoDosTopicos
│   ├── Ingestao/               # ProcessadorDeLote, WorkerDeValidacao
│   ├── Armazenamento/          # ClienteClickHouse, Migracoes
│   ├── Api/                    # RotasDaApi, LeituraDeResultados
│   └── Composicao.cs, Opcoes.cs, Problemas.cs
└── Mqd.Host/                   # Program.cs (papéis e --verificar)
tests/
├── Mqd.Testes.Unidade/Ingestao/
├── Mqd.Testes.Aceitacao/Passos/IngestaoPassos.cs
└── Mqd.Testes.Integracao/      # Redpanda e ClickHouse em contêiner
Dockerfile
```

## Complexity Tracking

Sem violação da constituição a justificar.
