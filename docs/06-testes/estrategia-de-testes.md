# Estratégia de Testes

- **Meta:** 100% no domínio e 80% no total ([RNF09](../01-requisitos/requisitos.md#rnf09)). O CI quebra abaixo disso.
- **Testes primeiro:** o teste nasce falhando antes do código. Um cenário Gherkin aprovado roda no CI antes da implementação.

| Camada | Ferramenta | O que prova |
|---|---|---|
| Domínio | xUnit | Normalização do caminho, agrupamento, tipo oficial, máscara, IC, IQF, IQD, ciclo de vida, gatilhos e estados do alerta |
| Régua | xUnit sobre o commit fixado | Todo GET 2xx gera schema; avisos dentro da lista; exemplo oficial de cada endpoint válido (com a lista de exceções); hash estável; formatos ignorados |
| Mutação de corpo | xUnit parametrizado | Cada alteração num corpo válido gera exatamente o tipo e o campo esperados (`required`, `pattern`, `enum`, `invalid_type`, `additional_property_not_allowed`...) |
| **Paridade com o oficial** | Corpus de respostas validado no cliente oficial fixado (`v.2.3.3`), em contêiner e contra um servidor central falso que lê os relatórios dele; o resultado fica gravado no repositório, e o CI compara o Validador MQD com esse resultado, sem Go ([spec 011](../../specs/011-paridade-com-o-cliente-oficial/spec.md)) | Mesmo veredito por resposta e mesmos campos e tipos de erro ([RNF05](../01-requisitos/requisitos.md#rnf05)). Protege [PR02](../00-visao-geral/premissas.md#pr02). Uma diferença vira ADR ou correção |
| Contrato com o Coletor | Schema do envelope, versionado, testado dos dois lados | O Coletor só publica o que o MQD lê ([contrato de entrada](../01-requisitos/contrato-de-entrada.md)) |
| Integração | Testcontainers (broker, ClickHouse, Redis, banco de estado) | Offset confirmado só depois de gravar, deduplicação, cota de amostras com duas instâncias, visões materializadas, migrações |
| Aceitação | Reqnroll com os `.feature` ([ADR-007](../05-adr/ADR-007-gherkin-reqnroll.md)) | Regras em linguagem de negócio |
| Ponta a ponta | docker compose: Simulador com defeitos ligados → biblioteca de captura → ingestor → Validador MQD | O defeito injetado pelo simulador aparece no campo e no tipo certos, e a resposta sem defeito fica `valid` |
| Privacidade | Varredura de todas as saídas | O documento de exemplo nunca aparece ([RNF08](../01-requisitos/requisitos.md#rnf08)) |
| Reprocessamento | Integração com log real | Reler um dia com outra régua: resultados novos, antigos marcados, nenhum alerta |
| Carga | k6 na ingestão e corpus grande no Validador | [RNF01](../01-requisitos/requisitos.md#rnf01), [RNF02](../01-requisitos/requisitos.md#rnf02), [RNF13](../01-requisitos/requisitos.md#rnf13) |

## Regras específicas
- **Tempo:** relógio injetado. Nenhum teste espera uma hora ou 24 horas de verdade.
- **Amostragem:** determinística por hash, então os testes não dependem de sorteio.
- **Corpus de paridade:** fica versionado no repositório (`tests/Paridade`). Ele nasce dos exemplos das specs mais as mutações cegas de cada campo e cresce com cada item de calibragem ([RN72](../01-requisitos/regras-de-negocio.md#rn72)). Nenhum dado real entra no corpus. Quando a régua, o gerador ou a versão fixada do cliente mudam, `bash tools/paridade/rodar-cliente-oficial.sh` regenera o corpus e o resultado do oficial; o teste falha até isso ser feito.
- **Números da prévia:** os cenários de IQD usam valores com conta conhecida ([conformidade.feature](../01-requisitos/gherkin/conformidade.feature)).
- **Simulador como fonte de dado ruim:** os defeitos e as anomalias do simulador são o catálogo de casos de ponta a ponta. O MQD não testa contra transmissora real.
