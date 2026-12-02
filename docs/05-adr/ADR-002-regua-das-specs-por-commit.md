# ADR-002: Régua gerada das specs oficiais, fixadas por commit

**Status:** Aceito em 01/12/2026 pelo staff de engenharia
**Data:** 2026-11-22

## Contexto
O cliente oficial baixa os schemas do servidor central. Esses schemas são gerados das specs OpenAPI oficiais por um gerador que não é público, e o acesso ao servidor é feito com o certificado da instituição ([F03](../00-visao-geral/referencias.md#f03), [F06](../00-visao-geral/referencias.md#f06)). A regra oficial seria usar os mesmos schemas, mas o MQD interno não tem acesso a eles de forma suportada.

## Decisão
**Desvio explícito:**
- O MQD gera a régua das **specs OpenAPI oficiais públicas**, fixadas por commit, o mesmo mecanismo do simulador ([F15](../00-visao-geral/referencias.md#f15)).
- Todo resultado grava o commit, a versão da spec e o `schema_hash` ([RN05](../01-requisitos/regras-de-negocio.md#rn05)).
- A distância para o oficial é **medida**, não presumida: a conciliação mensal compara o IC da prévia com o oficial, com meta de diferença de até 1 ponto ([RN72](../01-requisitos/regras-de-negocio.md#rn72)).
- Diferença acima da meta abre um item de calibragem no conversor ou na régua.

## Alternativas consideradas
- **Usar a configuração central baixada pelo cliente oficial:** seria a régua exata. Mas depende de o cliente oficial expor ou guardar o que baixou, e de os termos de uso permitirem esse uso. Fica como evolução, se [PA10](../01-requisitos/perguntas.md#pa10) pedir a régua exata.
- **Escrever schemas à mão:** contraria a fonte oficial e envelhece.

## Consequências
- A prévia é uma estimativa. A tela mostra a régua em uso, e a conciliação mostra o erro da estimativa.
- Uma versão nova das specs entra trocando o commit, com comparação antes de ativar ([UC02](../01-requisitos/casos-de-uso/README.md#uc02)).
- O MQD e o simulador usam o mesmo commit em homologação, então o defeito injetado pelo simulador é medido com a régua que ele violou.
