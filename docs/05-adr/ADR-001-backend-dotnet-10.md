# ADR-001: Back-end em .NET 10

**Status:** Aceito em 01/12/2026 pelo staff de engenharia
**Data:** 2026-11-22

## Contexto
O simulador e a POC do MQD são em .NET 10. A POC já validou a abordagem com uma biblioteca de JSON Schema para .NET e mediu o custo: cerca de 100 ms por página válida de 1.000 transações. O cliente oficial é escrito em Go ([F08](../00-visao-geral/referencias.md#f08)).

## Decisão
- Ingestão, Validador, Avaliador e API em **.NET 10**.
- Validação com uma biblioteca de JSON Schema 2020-12, com saída em lista. A conversão de OpenAPI 3.0 é própria ([RN02](../01-requisitos/regras-de-negocio.md#rn02)).
- O domínio não depende de broker, banco nem relógio: tudo entra por interfaces ([C4](../02-arquitetura/c4/C4-codigo.md)).

## Alternativas consideradas
- **Go, reaproveitando o código do cliente oficial:** a paridade sairia quase de graça. Mas seria uma segunda stack na plataforma, e o cliente oficial não tem o que o MQD precisa além da validação (agregação, ciclo de vida, prévia). A paridade é garantida por teste ([RNF05](../01-requisitos/requisitos.md#rnf05)).
- **Validar no ClickHouse (funções JSON):** sem JSON Schema completo.

## Consequências
- A biblioteca de .NET e a do cliente oficial dão nomes diferentes aos erros, e a tabela de equivalência resolve isso ([RN24](../01-requisitos/regras-de-negocio.md#rn24)).
- A diferença de comportamento entre as duas bibliotecas é medida pelo corpus de paridade, rodado contra o cliente oficial fixado.
