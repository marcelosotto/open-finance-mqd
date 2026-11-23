# Sequência de specs (Spec Kit)

Relacionados: [casos de uso](../01-requisitos/casos-de-uso/README.md) · [cenários Gherkin](../01-requisitos/gherkin/) · [insumo da constituição](insumo-da-constituicao.md)

**Antes de rodar:** aprovar os casos de uso da spec e responder às perguntas que a bloqueiam.

| # | Spec | Casos de uso | Cenários Gherkin | Depende de | Bloqueada por | Comando |
|---|---|---|---|---|---|---|
| 001 | `fundacao-e-regua` | [UC02](../01-requisitos/casos-de-uso/README.md#uc02) | regua | — | — | `/speckit-specify Fundação e régua: solução .NET 10, CI com cobertura, specs oficiais fixadas por commit, conversão OpenAPI para JSON Schema, hash, avisos e tabela de tipos de erro oficiais. Usar docs/ e regua.feature. Nome curto: fundacao-e-regua` |
| 002 | `validacao` | [UC03](../01-requisitos/casos-de-uso/README.md#uc03) | validacao-de-schema, mascaramento | 001 | — | `/speckit-specify Validação: UC03 com paridade com o cliente oficial, amostragem determinística, máscara e corpus de paridade. Usar docs/ e os .feature validacao-de-schema e mascaramento. Nome curto: validacao` |
| 003 | `regras-alem-do-mqd` | [UC03](../01-requisitos/casos-de-uso/README.md#uc03), [UC04](../01-requisitos/casos-de-uso/README.md#uc04) | regras-alem-do-mqd, regras-entre-paginas | 002 | — | `/speckit-specify Regras além do MQD: cabeçalho, janela de datas e regras entre páginas, com origem própria. Usar docs/ e os .feature regras-alem-do-mqd e regras-entre-paginas. Nome curto: regras-alem-do-mqd` |
| 004 | `ingestao-e-gravacao` | [UC01](../01-requisitos/casos-de-uso/README.md#uc01) | ingestao | 003 | [PA04](../01-requisitos/perguntas.md#pa04) (jurídico), [PA12](../01-requisitos/perguntas.md#pa12) (infraestrutura) | `/speckit-specify Ingestão e gravação: UC01 com ingestor próprio (HTTP, JSON gzip em lote), Kafka com releitura, consumidor em lote, deduplicação por eventId UUID, cota de amostras, ClickHouse com migrações, log de ingestão e docker compose com Testcontainers. Usar docs/, ADR-003, ADR-004 e ingestao.feature. Nome curto: ingestao-e-gravacao` |
| 005 | `indicadores-e-alertas` | [UC05](../01-requisitos/casos-de-uso/README.md#uc05), [UC06](../01-requisitos/casos-de-uso/README.md#uc06), [UC07](../01-requisitos/casos-de-uso/README.md#uc07), [UC14](../01-requisitos/casos-de-uso/README.md#uc14) | conformidade, alertas | 004 | — | `/speckit-specify Indicadores e alertas: IC, cobertura, prévia do IQD, ciclo de vida dos erros, gatilhos A1 a A5 em dois ritmos, níveis informativo, amarelo e vermelho e saúde do cliente oficial por Prometheus. Usar docs/ e os .feature conformidade e alertas. Nome curto: indicadores-e-alertas` |
| 006 | `investigacao-e-configuracao` | [UC08](../01-requisitos/casos-de-uso/README.md#uc08), [UC12](../01-requisitos/casos-de-uso/README.md#uc12), [UC13](../01-requisitos/casos-de-uso/README.md#uc13) | investigacao, reprocessamento (parte de configuração) | 005 | — | `/speckit-specify Investigação e configuração: API de leitura, detalhe por interaction id, exportação de evidência e configuração com histórico. Usar docs/ e investigacao.feature. Nome curto: investigacao-e-configuracao` |
| 007 | `reprocessamento` | [UC11](../01-requisitos/casos-de-uso/README.md#uc11) | reprocessamento | 006 | [PA04](../01-requisitos/perguntas.md#pa04) (jurídico) | `/speckit-specify Reprocessamento: UC11, releitura do log com outra régua e substituição dos resultados. Usar docs/ e reprocessamento.feature. Nome curto: reprocessamento` |
| 008 | `retorno-oficial-e-conciliacao` | [UC09](../01-requisitos/casos-de-uso/README.md#uc09), [UC10](../01-requisitos/casos-de-uso/README.md#uc10) | conciliacao | 005 | [PA02](../01-requisitos/perguntas.md#pa02) (canal do retorno oficial) | `/speckit-specify Retorno oficial e conciliação: UC09 e UC10, carga de tickets e IQD, IR e itens de calibragem. Usar docs/ e conciliacao.feature. Nome curto: retorno-oficial-e-conciliacao` |
| 009 | `api-do-back-office` | Telas no back-office ([ADR-009](../05-adr/ADR-009-api-para-o-back-office.md)) | api-do-back-office | 006 | [PA04](../01-requisitos/perguntas.md#pa04) (só a gravação de pseudônimos e o corpo bruto) | `/speckit-specify API do back-office: contrato openapi/validador-mqd.yaml, só o BFF chama, cabeçalhos no histórico, ETag e If-Match, problem+json, busca por pseudônimo em busca_validacoes, corpo mascarado sob demanda, corpo bruto desligado por chave de implantação, sondas de saúde. Usar docs/, ADR-009 e api-do-back-office.feature. Nome curto: api-do-back-office` |

## Ciclo de cada spec
1. `/speckit-specify` da linha.
2. `/speckit-clarify`: resolver ambiguidades.
3. `/speckit-plan`: plano com o Constitution Check.
4. `/speckit-tasks`: tarefas, com testes antes da implementação.
5. `/speckit-analyze`: consistência entre spec, plano e tarefas.
6. `/speckit-implement`: implementação.
