# ADR-005: Paridade com o MQD oficial e regras extras separadas

**Status:** Aceito em 01/12/2026 pelo staff de engenharia
**Data:** 2026-11-22

## Contexto
O cliente oficial valida só o corpo contra o JSON Schema ([F08](../00-visao-geral/referencias.md#f08)). A POC acrescentou regras úteis que o oficial não tem: `x-fapi-interaction-id` devolvido, janela de datas, `totalRecords` e `transactionId` repetido. Só que ela contava esses erros na mesma taxa. Com isso, a conformidade da POC ficava abaixo do que o oficial mediria, e a prévia perdia o valor.

## Decisão
- A validação de schema segue o oficial: corpo, descarte de `if`, normalização do caminho, endpoint pelo template, tipo de erro oficial, máscara e amostras ([RN20](../01-requisitos/regras-de-negocio.md#rn20) a [RN29](../01-requisitos/regras-de-negocio.md#rn29)).
- **Desvio explícito:** as regras extras existem, cada uma com **origem própria** (`header` ou `business`).
- **IC** (a prévia do oficial) conta só a origem `schema`. A **conformidade ampliada** conta todas as origens e aparece ao lado do IC, nunca no lugar dele ([RN32](../01-requisitos/regras-de-negocio.md#rn32), [RN52](../01-requisitos/regras-de-negocio.md#rn52)).
- Toda regra extra nova exige uma RN com origem `Desvio` citando este ADR.

## Alternativas consideradas
- **Só a paridade, sem extras:** perde problemas reais (paginação incoerente) que geram reclamação de cliente, mesmo sem tocar no IQD.
- **Extras na mesma taxa, como na POC:** a prévia deixa de antecipar o oficial.

## Consequências
- Duas taxas na tela, com nomes diferentes e explicação.
- O alerta de IC (A1) olha só o schema. Os extras alimentam a investigação e o ciclo de vida.
