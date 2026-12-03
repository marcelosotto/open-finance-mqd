# Research: Reprocessamento

## R1. Resultados substituídos
**Decisão:** antes de gravar os resultados novos, o worker copia as linhas atuais de `validacoes` e `erros_validacao` das respostas reprocessadas para `resultados_substituidos` (a linha em JSON, a tabela, a régua antiga, a nova, o reprocessamento e quando), apaga as linhas de erro antigas dessas respostas (`DELETE` leve) e grava as novas, com `validado_em` mais recente e o `reprocessamento_id`. A `validacoes` é `ReplacingMergeTree(validado_em)`: com `FINAL`, só a linha nova conta.
**Por quê:** os indicadores usam a régua mais recente sem filtro novo e sem contar em dobro ([RN76](../../docs/01-requisitos/regras-de-negocio.md#rn76)). Um erro que a régua nova não acusa some de `erros_validacao`, mas fica no histórico substituído. Manter as duas versões na mesma tabela pediria mudar a chave de ordenação e filtrar a régua em toda consulta.

## R2. O período no log
**Decisão:** o worker procura nos tópicos de respostas e de paginações o offset de cada partição pelo instante `de` (`OffsetsForTimes`) e lê até o fim que havia no início do pedido, ou até 1 hora depois de `ate` pelo instante do log. Só entra a resposta cujo `timestamp` do evento está no período. A paginação entra quando a primeira página foi reprocessada no mesmo pedido, para as regras entre páginas ([RN35](../../docs/01-requisitos/regras-de-negocio.md#rn35)) refazerem a primeira página com a régua nova.
**Por quê:** o instante do log é o da ingestão, sempre depois do `timestamp` da resposta; a hora de folga cobre o atraso da biblioteca de captura.

## R3. Quem executa
**Decisão:** o pedido fica na coleção `reprocessamentos` do MongoDB. O papel `worker` procura um pedido pendente a cada 5 segundos e o toma com uma troca atômica de `pendente` para `em_andamento`: duas instâncias nunca executam o mesmo pedido. O progresso é gravado a cada lote.

## R4. Sem alerta
**Decisão:** as linhas gravadas pelo reprocessamento levam `reprocessamento_id`. O avaliador lê, por erro, se todas as ocorrências vieram de reprocessamento; esse erro nasce ativo, não novo, e não dispara A2 ([RN77](../../docs/01-requisitos/regras-de-negocio.md#rn77)). O reprocessamento não grava amostras nem interações, que são a evidência da validação original.

## R5. Antes e depois
**Decisão:** no início e no fim, o worker grava no pedido o IC por endpoint do período (`validacoes FINAL`), para a comparação de [UC11](../../docs/01-requisitos/casos-de-uso/README.md#uc11).
