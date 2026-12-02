# ADR-004: ClickHouse para resultados e banco de estado para o resto

**Status:** Aceito em 01/12/2026 pelo staff de engenharia. Revisado em 23/11/2026: ClickHouse gerenciado em BYOC e MongoDB confirmados ([PA05](../01-requisitos/perguntas.md#pa05)). Falta o time de infraestrutura confirmar o Redis e onde tudo roda ([PA12](../01-requisitos/perguntas.md#pa12)).
**Data:** 2026-11-22

## Contexto
O MQD grava uma linha por resposta e outra por erro, em volume de tráfego, e lê quase sempre agregados por hora. Ao mesmo tempo, tem estado com transição (alertas, ciclo de vida, régua ativa, reprocessamento) e documentos imutáveis (retorno oficial). A POC usou ClickHouse para tudo o que era do MQD, e a configuração ficava no cadastro dela.

## Decisão
- **ClickHouse** para resultados, erros, amostras, régua e agregados (visões materializadas por hora). A escrita é em lotes grandes ([ADR-003](ADR-003-ingestao.md)).
  - **Gerenciado no modelo BYOC** (Bring Your Own Cloud): roda na conta de nuvem da instituição, com dados, discos e rede dela. O fornecedor do ClickHouse opera só pelo plano de controle. O jurídico revisa esse acesso de operação junto com a retenção ([PA04](../01-requisitos/perguntas.md#pa04)).
  - **Um banco por módulo** (`mqd` para o Validador MQD), partição mensal e TTL pela retenção ([RN44](../01-requisitos/regras-de-negocio.md#rn44)).
  - No ambiente local e nos testes, um contêiner ClickHouse.
- **Banco de estado** para configuração, alertas, ciclo de vida, régua ativa, retorno oficial, conciliação, reprocessamento e histórico. **MongoDB** ([PA05](../01-requisitos/perguntas.md#pa05)).
- **Redis** para idempotência e cota de amostras, compartilhadas entre instâncias.

## Alternativas consideradas
- **Só ClickHouse:** estado com transição exige `ReplacingMergeTree` e leitura com `FINAL`, sem atualização atômica. Um alerta aberto em duplicidade é exatamente o que [RN66](../01-requisitos/regras-de-negocio.md#rn66) proíbe.
- **Só um banco relacional:** bom para o estado, mas caro para bilhões de linhas e para agregação por hora.
- **Cota de amostras no ClickHouse:** a leitura antes de cada gravação não escala, e o limite por processo da POC não vale para o ambiente.

## Consequências
- Três dependências no MQD, todas com papel claro.
- Perder o Redis reabre a cota de amostras da hora e pode duplicar um evento repetido. Os dois casos são aceitáveis: a tabela de resultados também deduplica por `trace_id`.
- O retorno oficial fica no banco de estado e nunca expira.
