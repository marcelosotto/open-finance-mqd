# Insumo da constituição

Texto para usar no `/speckit-constitution`, depois de aprovar as premissas e as ADRs. A constituição em `.specify/memory/` só é gerada depois dessa aprovação.

1. **A documentação em `docs/` é a fonte da verdade.** Toda spec, plano e tarefa cita os IDs de origem (RN, UC, RF, RNF, ADR, PR, PA). O código não cria regra.
2. **Regra oficial por padrão.** A régua e o cálculo seguem o MQD e o IQD oficiais. Desvio só com ADR, e a RN marca a origem `Desvio` ([PR02](../00-visao-geral/premissas.md#pr02)). Os conflitos seguem a ordem das [fontes](../00-visao-geral/referencias.md#ordem-das-fontes).
3. **Complementa, não substitui.** O Validador MQD só valida e avisa: não reporta ao servidor central nem encaminha nada ao cliente oficial ([PR01](../00-visao-geral/premissas.md#pr01)).
4. **Extras separados.** Regras além do MQD nunca entram no IC ([PR03](../00-visao-geral/premissas.md#pr03)).
5. **Fora do caminho da chamada** ([PR04](../00-visao-geral/premissas.md#pr04)).
6. **Nenhum dado pessoal sem máscara gravado** ([PR05](../00-visao-geral/premissas.md#pr05)).
7. **Cobertura separada da conformidade** ([PR06](../00-visao-geral/premissas.md#pr06)).
8. **Repetível e reprocessável:** relógio e régua injetados, amostragem determinística ([PR08](../00-visao-geral/premissas.md#pr08)).
9. **Anonimato:** nenhum nome, marca, sistema ou dado que identifique a instituição dona da plataforma. Ela é sempre "a instituição" ou "Instituição A", e as outras têm nomes fictícios.
10. **Testes primeiro (inegociável):** Gherkin aprovado antes da implementação, 100% no domínio, 80% no total e corpus de paridade no CI.
11. **Simplicidade:** nenhuma dependência nova sem necessidade demonstrada; trocar um item da stack exige ADR.
12. **Roda 100% local:** docker compose sobe o Validador MQD inteiro, com o Simulador no papel das outras instituições; os testes de integração usam Testcontainers ([RNF11](../01-requisitos/requisitos.md#rnf11)).
13. **Nomes oficiais:** campos do contrato com os nomes do reporte oficial do PCM; o que não tem nome oficial fica em inglês. No texto, "Validador MQD" é o módulo e "MQD oficial" é o do Open Finance Brasil; no código, `mqd`.

**Aprovação:** o staff de engenharia aprova o que é técnico e as ADRs; conformidade e jurídico aprovam o regulatório e a LGPD.

**Portões de CI:** formatação, análise estática, testes, cobertura, paridade com o cliente oficial, teste da régua e varredura de privacidade e de anonimato.
