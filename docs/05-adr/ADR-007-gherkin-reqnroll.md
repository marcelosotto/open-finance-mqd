# ADR-007: Cenários Gherkin executados com Reqnroll

**Status:** Aceito em 01/12/2026 pelo staff de engenharia
**Data:** 2026-11-22

## Contexto
As regras do MQD são números: IC, IQF, limiares e janelas. Os revisores de negócio e de conformidade precisam ler e aprovar os cenários. O simulador já usa Gherkin com Reqnroll.

## Decisão
Os `.feature` de [gherkin](../01-requisitos/gherkin/) são executados com **Reqnroll** e xUnit, em português (`# language: pt`). Cada cenário cita a RN. Um cenário aprovado roda no CI antes da implementação.

## Consequências
- Mesma ferramenta do simulador, o que permite reaproveitar os passos de infraestrutura (Testcontainers).
- Os cenários com tabela (prévia do IQD, defeitos por campo) viram testes parametrizados.
