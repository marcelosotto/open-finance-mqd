# Referências

## <a id="ordem-das-fontes"></a>Ordem das fontes
Quando duas fontes divergem, vale esta ordem. Uma divergência que afete comportamento vira pergunta em aberto, nunca uma escolha silenciosa. Desvio intencional da regra oficial só com ADR.

1. Regulação: Resolução Conjunta nº 1/2020 e instruções normativas do Banco Central, em especial o Manual de Monitoramento
2. Páginas oficiais do MQD e do IQD no portal do Open Finance Brasil (FAQ, especificação técnica, índice, reporte)
3. Código e documentação do cliente oficial do MQD (`OpenBanking-Brasil/mqd-client`), na versão fixada
4. Specs OpenAPI oficiais das APIs de dados, fixadas por commit
5. Decisões deste projeto (premissas, regras de produto e ADRs)

A POC é só estudo e não entra nessa ordem.

## Fontes usadas

Acesso em 22/11/2026. Página publicada no portal não prova vigência para uma instituição específica. O código do cliente oficial foi lido na tag `v.2.3.3`. A interpretação ainda precisa de revisão humana.

| ID | Fonte | Usada para |
|---|---|---|
| <a id="f01"></a>F01 | [Índice de Qualidade dos Dados (IQD), v4 de 10/07/2026](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/498500234) | Fórmulas IC, IR, FC, IQF e IQD; limiar de 0,95; tickets semanais; cálculo a partir do dia 15 |
| <a id="f02"></a>F02 | [FAQ — MQD](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/362579143/FAQ+-+MQD) | Definição, obrigatoriedade, disponibilidade mínima do cliente (90%), versão mais recente por padrão |
| <a id="f03"></a>F03 | [MQD — Especificação Técnica](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/362578617) | Schemas gerados das specs OpenAPI oficiais pelo gerador central |
| <a id="f04"></a>F04 | [Reporte de informações (item 2.4)](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/498500110) | Escopo de transmissoras; desconformidade com mais de 3 dias sem reporte no mês; separação MQD e PCM |
| <a id="f05"></a>F05 | [mqd-client — README](https://github.com/OpenBanking-Brasil/mqd-client) | Componentes do cliente oficial |
| <a id="f06"></a>F06 | [mqd-client — docs](https://github.com/OpenBanking-Brasil/mqd-client/tree/main/docs) | Arquitetura, servidor central, configuração central, formato do relatório, endpoints da fase 2 |
| <a id="f07"></a>F07 | [mqd-client — especificação OpenAPI](https://github.com/OpenBanking-Brasil/mqd-client/blob/main/docs/specification/mqd-client-openapi.yml) | Rota `POST /ValidateResponse` e cabeçalhos |
| <a id="f08"></a>F08 | [mqd-client — código-fonte](https://github.com/OpenBanking-Brasil/mqd-client/tree/main/src), tag `v.2.3.3` | Descarte de erros de `if`, normalização do caminho, máscara, `SamplesPerError`, variáveis, modos transmissor e receptor |
| <a id="f09"></a>F09 | [mqd-client — releases](https://github.com/OpenBanking-Brasil/mqd-client/releases) | Versão `v.2.3.3`, de 19/11/2026 |
| <a id="f10"></a>F10 | [IN BCB nº 575/2024 — Manual de Monitoramento v2.0](https://www.normasbrasil.com.br/norma/instrucao-normativa-575-2024_470925.html) (texto em agregador; o PDF não foi achado no portal do BCB) | Obrigação de implementar o MQD, índice com mínimo de 95% e apuração mensal, relatório de desconformidade e plano de adequação |
| <a id="f11"></a>F11 | [Resolução Conjunta nº 1/2020](https://normativos.bcb.gov.br/Lists/Normativos/Attachments/51028/Res_Conj_0001_v9_L.pdf) | Estrutura de Governança (art. 44) |
| <a id="f12"></a>F12 | [Tabela de endpoints validados pelo MQD](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/619413971) | Escopo de endpoints |
| <a id="f13"></a>F13 | IN BCB nº 706/2026 — Manual de Monitoramento v3.0 | Segundo as referências do Coletor, foi publicada em 29/01/2026, vale desde 02/02/2026, revoga a IN 575/2024 e mantém o MQD obrigatório como transmissora. **As regras do IQD no texto ainda não foram conferidas aqui.** Conferir antes de aprovar as regras ([R02](../07-gerenciamento/riscos.md)) |
| <a id="f14"></a>F14 | [Onboarding de Transmissores de Dados](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/995131396) | MQD sem apontamentos e PCM exigidos no onboarding |
| <a id="f15"></a>F15 | Specs OpenAPI oficiais das APIs de dados (`open-finance-specs`), fixadas por commit, as mesmas do simulador | Fonte da régua interna ([ADR-002](../05-adr/ADR-002-regua-das-specs-por-commit.md)) |
| <a id="f16"></a>F16 | [Biblioteca `xeipuuv/gojsonschema`](https://github.com/xeipuuv/gojsonschema), usada pelo cliente oficial | Nomes dos tipos de erro reportados (`required`, `invalid_type`, `enum`, `pattern`...) |
| <a id="f17"></a>F17 | PCM: [Documentação da API](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/1062109185), API v3.9.3 (página v14, de 18/11/2026), e [Reporte](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/37879861/Reporte), v56 | Nomes oficiais do registro de chamada usados no contrato de entrada (`role` `CLIENT`/`SERVER`, `fapiInteractionId`, `timestamp`, `clientOrgId`, `serverOrgId`, `endpoint`, `statusCode`, `httpMethod`, `correlationId`) |

## O que não foi encontrado
- Os schemas do servidor central: o gerador e o servidor do MQD não são públicos ([F03](#f03)). A régua interna sai das specs públicas ([ADR-002](../05-adr/ADR-002-regua-das-specs-por-commit.md)).
- Painel público com o IQD de cada participante.
- Prazo formal de retorno ao participante além do ciclo semanal dos tickets e do mensal do IQD.

## Material interno
- POC: biblioteca de validação, ingestão e testes do MQD no repositório da POC (commit `d3fe839`), com o documento de qualidade de dados, o prompt de fases e o protótipo da tela
- Padrão de documentação: repositório `open-finance-simulator`
