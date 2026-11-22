# Confronto da POC com as regras oficiais

Compara a validação MQD da POC (biblioteca de validação, ingestão, testes, documento de qualidade de dados e protótipo da tela, no commit `d3fe839`) com as [fontes oficiais](../00-visao-geral/referencias.md). As principais são o código do cliente oficial na tag `v.2.3.3` ([F08](../00-visao-geral/referencias.md#f08)) e a página do IQD ([F01](../00-visao-geral/referencias.md#f01)).

A comparação foi feita lendo o código, sem executar nenhum dos dois. A interpretação ainda precisa de revisão humana. Quando a POC diverge do oficial, vale o oficial, salvo ADR.

**Resumo:**
- **A POC acerta a base:** valida o corpo contra JSON Schema, descarta `if`, agrega por campo, identifica o endpoint pelo template, usa a mesma máscara e separa cobertura de conformidade.
- **Ela erra em três pontos que mudam o número:**
  - mistura erros de cabeçalho e de negócio na taxa que deveria antecipar o oficial;
  - usa nomes de erro diferentes dos oficiais;
  - normaliza o caminho mais do que o oficial.
- **Não tem:** o papel transmissora (o único que conta para o IQD), as fórmulas do IQD, o retorno oficial e uma ingestão durável.

| Situação | O que significa |
|---|---|
| ✅ Conforme | Igual à regra oficial |
| ⚠️ Parcial | Existe, mas falta parte da regra |
| ❌ Diverge | Faz diferente da regra oficial |
| ➖ Ausente | Não existe na POC |

## Régua
| Tema | POC | Regra oficial | Situação | Regra |
|---|---|---|---|---|
| Fonte dos schemas | Specs OpenAPI no repositório, convertidas na subida | Schemas do servidor central, gerados das mesmas specs por um gerador não público | ⚠️ Inevitável; vira desvio explícito | [RN01](regras-de-negocio.md#rn01), [ADR-002](../05-adr/ADR-002-regua-das-specs-por-commit.md) |
| Fixação da versão | `specs/manifest.json`, sem commit | — | ⚠️ Fixar por commit, como o simulador | [PR07](../00-visao-geral/premissas.md#pr07) |
| Conversão OpenAPI → JSON Schema | Conversor próprio, com `$defs`, `nullable` e `additionalProperties` só quando declarado | Não publicada | ✅ Boa base; a calibragem vem da conciliação | [RN02](regras-de-negocio.md#rn02) |
| `format` | Só `date` e `date-time` | Não publicado | ✅ Manter e medir | [RN03](regras-de-negocio.md#rn03) |
| Pattern que não compila | Aviso, regra ignorada, lista conhecida | — | ✅ | [RN04](regras-de-negocio.md#rn04) |
| Hash e versão em cada linha | Sim | — | ✅ Acrescentar o commit | [RN05](regras-de-negocio.md#rn05) |
| Versões que convivem | Pela versão da URL | Vale a mais recente | ⚠️ Explicitar a regra | [RN06](regras-de-negocio.md#rn06) |
| Escopo | Todo GET 2xx das 15 specs | Tabela de endpoints validados pelo MQD | ⚠️ Falta marcar o que fica fora do escopo oficial | [RN07](regras-de-negocio.md#rn07) |
| Endpoints não suportados | `no_schema`, contado | `UnsupportedEndpoints` no relatório, com versão e contagem | ✅ Expor como lista | [RN16](regras-de-negocio.md#rn16) |

## Validação
| Tema | POC | Regra oficial | Situação | Regra |
|---|---|---|---|---|
| Só o corpo | Sim (`schema`) | Sim | ✅ | [RN20](regras-de-negocio.md#rn20) |
| Erros de `if` | Descartados pelo caminho da avaliação | Descartados quando a **descrição** do erro contém `"if"` | ⚠️ A regra oficial é por texto e pode descartar mais. O corpus de paridade decide | [RN21](regras-de-negocio.md#rn21), [RNF05](requisitos.md#rnf05) |
| Normalização do caminho | Remove índices **sempre** | Remove segmentos numéricos **só quando o caminho contém `data`** | ❌ | [RN22](regras-de-negocio.md#rn22) |
| Nome do erro | Palavra-chave do JSON Schema (`type`, `maxLength`, `additionalProperties`) | Tipo da biblioteca do cliente (`invalid_type`, `string_lte`, `additional_property_not_allowed`) | ❌ Gravar os dois, com tabela de equivalência | [RN24](regras-de-negocio.md#rn24) |
| Agrupamento por campo e regra | Uma linha com `occurrences` | O relatório agrega por campo e tipo, com `TotalCount` | ✅ | [RN25](regras-de-negocio.md#rn25) |
| Lista de `x-fapi-interaction-id` | Um `trace_id` de exemplo por agregado | `XFapiList` por campo e tipo | ⚠️ Guardar a lista, limitada | [RN29](regras-de-negocio.md#rn29) |
| Amostragem | Percentual por classe de frequência, com sorteio livre | Taxa por papel e por vazão, vinda da configuração central | ⚠️ Determinística por hash, com 100% como padrão | [RN28](regras-de-negocio.md#rn28), [ADR-008](../05-adr/ADR-008-amostragem-deterministica.md) |
| Nunca lança exceção | Sim | — | ✅ | [RN26](regras-de-negocio.md#rn26) |
| Corpo grande demais | 2 MB, `body_too_large` | — | ✅ | [RN27](regras-de-negocio.md#rn27) |

## Regras além do MQD
| Tema | POC | Proposta | Situação | Regra |
|---|---|---|---|---|
| `x-fapi-interaction-id` diferente ou ausente | Erro `header` | Mantém, separado | ✅ | [RN30](regras-de-negocio.md#rn30) |
| Janela de datas | Erro `business`, no dia de Brasília | Mantém, separado | ✅ | [RN31](regras-de-negocio.md#rn31) |
| `totalRecords` e `transactionId` repetido | Calculados pelo Coletor, com as páginas na memória dele | Evento `paginacao.concluida` no contrato | ⚠️ A regra fica no MQD, e o Coletor só envia o resumo | [RN35](regras-de-negocio.md#rn35) a [RN37](regras-de-negocio.md#rn37) |
| Peso na taxa | Qualquer erro deixa a resposta `invalid` e derruba a conformidade | O IC só conta `schema` | ❌ A taxa da POC não antecipa o oficial | [RN32](regras-de-negocio.md#rn32), [ADR-005](../05-adr/ADR-005-paridade-e-regras-extras.md) |

## Máscara e amostras
| Tema | POC | Regra oficial | Situação | Regra |
|---|---|---|---|---|
| Regra da máscara | Primeiro e último caractere, `0` e `false` | Igual | ✅ | [RN41](regras-de-negocio.md#rn41) |
| `companyCnpj` | Na lista padrão, removível | Sempre incluído | ⚠️ Tornar fixo | [RN40](regras-de-negocio.md#rn40), [RN81](regras-de-negocio.md#rn81) |
| Teste de que o CPF nunca aparece | Sim | — | ✅ Manter e ampliar para todas as saídas | [RNF08](requisitos.md#rnf08) |
| Amostras por erro | 5 por hora, **por processo** | De 1 a 10, padrão 5, por grupo, endpoint, campo e erro | ⚠️ Por ambiente, não por processo | [RN43](regras-de-negocio.md#rn43) |
| Retenção | 30 dias de detalhe, 7 de amostra | — | ⚠️ 30 dias não cobrem o IQD, que sai depois do dia 15 do mês seguinte | [RN44](regras-de-negocio.md#rn44) |

## Indicadores
| Tema | POC | Regra oficial | Situação | Regra |
|---|---|---|---|---|
| Conformidade | `valid / (valid + invalid)`, por resposta, com qualquer erro | IC = requisições sem erro ÷ total, por família | ⚠️ A fórmula é a mesma, mas a contagem difere | [RN50](regras-de-negocio.md#rn50) |
| Cobertura separada | Sim | — | ✅ | [RN51](regras-de-negocio.md#rn51) |
| IQF, IQD, IR, FC e IA | Ausentes | Fórmulas oficiais | ➖ | [RN53](regras-de-negocio.md#rn53) |
| Semáforo | Verde a partir de 99%, amarelo a partir de 95% | Conforme a partir de 0,95 | ✅ Amarelo ancorado no oficial | [RN55](regras-de-negocio.md#rn55) |
| Papel | Só receptora (o coletor e a carga) | A obrigação é da transmissora | ➖ O papel que conta para o IQD não existe | [PR10](../00-visao-geral/premissas.md#pr10) |
| Resolvido | Sem ocorrência há N horas | — | ⚠️ Ficar sem tráfego parece resolvido; exigir respostas no período | [RN61](regras-de-negocio.md#rn61) |
| Alertas | Só o semáforo na tela | — | ➖ | [RN65](regras-de-negocio.md#rn65) |
| Tickets e IQD oficiais | Ausentes | Tickets semanais e IQD mensal | ➖ | [RN70](regras-de-negocio.md#rn70) a [RN72](regras-de-negocio.md#rn72) |

## Ingestão e armazenamento
| Tema | POC | Problema | Proposta |
|---|---|---|---|
| Entrada | Canal em memória no processo do coletor; cheio, descarta | Perde no restart, não permite reprocessar e prende o MQD ao Coletor | Endpoint de ingestão + log com releitura ([ADR-003](../05-adr/ADR-003-ingestao.md)) |
| Validação no handler HTTP do coletor | Corpo lido no caminho da chamada | Acopla | O Coletor só publica; o MQD valida no seu processo |
| Banco | ClickHouse, banco próprio, com MVs por hora | Bom para o volume e para agregados | Manter, com papel, tipo de erro oficial e commit da régua ([ADR-004](../05-adr/ADR-004-clickhouse-e-estado.md)) |
| Estado (alertas, configuração, retorno oficial) | Configuração global do cadastro | Estado transacional num banco analítico | Banco de estado ([ADR-004](../05-adr/ADR-004-clickhouse-e-estado.md)) |
| Criação do esquema | Script idempotente que não altera tabela existente; mudança exige `DROP` | Sem migração | Migrações versionadas |
| Cursor por texto | Contorno de perda de milissegundos no driver | — | Manter o cuidado na spec de leitura |

## Observações da POC
- **Exemplos das specs.** O exemplo oficial de todo GET 2xx valida, com uma exceção conhecida: `customers/v2/personal/financial-relations`. Ali, o gerador preenche `"string"` em campos com `pattern: ^\d{14}$`. Manter a lista explícita.
- **Formato de data.** O gerador de exemplos da POC escrevia data-hora fora do `pattern` da própria spec. Foi corrigido, mas mostra que o teste "o exemplo oficial valida" protege a régua.
- **Custo medido:** cerca de 100 ms por página válida de 1.000 transações e cerca de 250 ms por página inválida, porque a lista detalhada só é montada quando a página reprova. A técnica de duas passadas fica ([RNF13](requisitos.md#rnf13)).

## O que aproveitar da POC
- O conversor OpenAPI → JSON Schema e o hash da régua
- O validador de duas passadas, o agrupamento por campo e o caminho de exemplo
- A máscara e o teste de que o documento nunca aparece
- As regras de cabeçalho, de janela de datas e entre páginas, como origens separadas
- O esquema do banco analítico (validações, erros, amostras, schemas e agregados por hora e por ciclo de vida), como ponto de partida do [modelo de dados](../04-dados/modelo-de-dados.md)
- As subabas do protótipo: visão geral, transmissoras, endpoints, campos com erro, novos erros e investigação
- Os 25 testes da biblioteca, como ponto de partida dos cenários
