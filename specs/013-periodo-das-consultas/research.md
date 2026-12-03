# Research: Período das consultas

## R1. `de` e `ate` têm prioridade sobre `mes`
**Decisão:** nas instituições, com `de` ou `ate`, os dois são obrigatórios e o `mes` é ignorado; sem eles, o mês de antes.
**Por quê:** o back-office de antes continua funcionando, e o seletor manda sempre o período resolvido.

## R2. Os exemplos do erro na hora cheia
**Decisão:** `xfapi_por_erro` é particionada por hora; o filtro começa na hora cheia de `de` e corta pelo `timestamp` de cada exemplo.
**Por quê:** um período de 5 minutos no meio da hora não pode perder os exemplos daquela hora.

## R3. Sem ocorrência no período
**Decisão:** 404 com o título "Erro sem ocorrência no período", para a tela dizer isso em vez de "não encontrado".
