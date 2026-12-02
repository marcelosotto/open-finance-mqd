# ADR-008: Amostragem determinística, com 100% como padrão

**Status:** Aceito em 01/12/2026 pelo staff de engenharia
**Data:** 2026-11-22

## Contexto
O cliente oficial valida uma fração das respostas, com taxas que vêm da configuração central, por papel e por faixa de vazão (`TransmitterValidationRate`, `ReceiverValidationRate`, de `ExtremelyHigh` a `VeryLow`) ([F06](../00-visao-geral/referencias.md#f06)). As taxas vigentes não são públicas. A POC sorteava por classe de frequência, com sorteio livre, o que não se repete num reprocessamento.

## Decisão
**Desvio explícito:**
- O padrão é validar **100%**. A prévia fica mais estável que a do oficial, e o IC estimado não depende da sorte da amostra.
- Quando o custo pedir, o percentual é configurável por papel e por classe de frequência. A escolha é **determinística**: o hash do `x-fapi-interaction-id`, comparado com o percentual ([RN28](../01-requisitos/regras-de-negocio.md#rn28)).
- O que fica fora da amostra conta na cobertura, nunca no IC ([PR06](../00-visao-geral/premissas.md#pr06)).

## Alternativas consideradas
- **Copiar as taxas oficiais:** não são públicas, e a amostra do oficial é independente da nossa, então copiar a taxa não copia o sorteio.
- **Sorteio livre:** não é repetível, e um reprocessamento daria outro resultado.

## Consequências
- O custo de CPU escala com o tráfego total, e [RNF13](../01-requisitos/requisitos.md#rnf13) define o orçamento.
- O IC oficial, calculado sobre uma amostra, oscila em torno do IC da prévia. A conciliação mede isso.
