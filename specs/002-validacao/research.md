# Research: Validação

## <a id="r1"></a>R1 — Como ler os erros do JsonSchema.Net

- **Decisão:** avaliar com a saída hierárquica (`OutputFormat.Hierarchical`) e percorrer a árvore só pelos nós inválidos. Cada nó traz `EvaluationPath` (o caminho no schema), `InstanceLocation` (o ponteiro JSON no corpo) e `Errors` (palavra-chave → mensagem). As mensagens nunca são lidas: o que a régua pede e os campos ausentes de `required` saem do próprio schema, seguindo o `EvaluationPath` a partir da raiz, com `$ref` resolvido em `$defs`.
- **Palavras-chave que só resumem os filhos** (`properties`, `items`, `allOf`, `$ref`, `additionalProperties` no nó pai, `then`, `else`) não viram erro. `additionalProperties` vira erro no nó filho, que aponta para o campo extra.
- **Levantamento** (experimento em contêiner, 02/12/2026, versão 9.6.0): o filho de `items` aparece com o segmento `items` repetido no `EvaluationPath` (`/properties/data/items/items`); o caminho é seguido ignorando a repetição. O `SchemaLocation` não serve para achar o nó do schema, porque traz identificadores internos.
- **Alternativa:** ler as mensagens (`Required properties ["a"] are not present`). Rejeitada: o texto muda com a cultura e a versão.

## <a id="r2"></a>R2 — Custo

- **Decisão:** cada schema é compilado uma vez por `schema_hash` e guardado num dicionário concorrente. Primeiro avalia com `OutputFormat.Flag`; a saída hierárquica só é pedida quando o corpo é inválido.
- **Por quê:** [RNF13](../../docs/01-requisitos/requisitos.md#rnf13); a maior parte do tráfego é válida.

## <a id="r3"></a>R3 — Condicionais e composições

- **Decisão:** qualquer nó cujo `EvaluationPath` passe por `if`, `then` ou `else` é descartado, com os descendentes ([RN21](../../docs/01-requisitos/regras-de-negocio.md#rn21)). Em `anyOf` e `oneOf` sem ramo válido, vale um erro na palavra-chave composta (`number_any_of`, `number_one_of`), sem os erros dos ramos. Em `allOf`, valem os erros de cada parte.
- **Levantamento:** o commit fixado não usa `if`, `allOf`, `anyOf` nem `oneOf` ([research R1 da spec 001](../001-fundacao-e-regua/research.md#r1)); o comportamento é coberto por schemas sintéticos e conferido contra o cliente oficial na spec 011.

## <a id="r4"></a>R4 — Valor de exemplo e o que a régua pede

- **Valor encontrado:** o valor no ponteiro da instância. Texto sai sem aspas; número e booleano, como no JSON; objeto e lista, em JSON compacto, mascarado por dentro e cortado em 200 caracteres. Se qualquer segmento do caminho for um atributo da lista de máscara, o valor inteiro é mascarado. Em `required`, o valor é vazio.
- **O que a régua pede:** o valor da palavra-chave no schema (`pattern`, `enum`, `type`, `format`, limites). Em `required`, `campo obrigatório`; em `additionalProperties`, `sem campos além dos declarados`; em `anyOf`/`oneOf`, `um dos schemas`.
- **Palavra-chave fora da tabela:** usa a própria palavra-chave como tipo, em vez de falhar; o teste da tabela da spec 001 impede que isso aconteça com as palavras-chave que a conversão mantém.

## <a id="r5"></a>R5 — Amostragem

- **Decisão:** SHA-256 dos bytes UTF-8 do `fapiInteractionId`; os 8 primeiros bytes viram um inteiro sem sinal, e a resposta entra quando `inteiro % 10000 < percentual × 100`. 100% e 0% decidem sem calcular o hash. A busca do percentual é por papel × classe de frequência, depois por papel, e por fim o padrão de 100% ([ADR-008](../../docs/05-adr/ADR-008-amostragem-deterministica.md)).
- **Por quê:** distribuição uniforme, repetível em qualquer instância e linguagem, com resolução de 0,01%.

## <a id="r6"></a>R6 — Cenários que pedem schema que a régua não tem

- **Campo extra onde a spec proíbe**, no contexto de `/accounts/v2/accounts/{accountId}/transactions`: a spec de contas não usa `additionalProperties: false`. O passo do cenário fecha o objeto do registro de transação numa cópia do schema, só no teste. Um teste de unidade cobre o mesmo erro com um schema real da régua que proíbe campo extra (`/funds/v1/investments/{investmentId}/transactions`).
- **Ramo `then` de um `if`** e **lista fora de `data`**: schemas sintéticos no passo, porque o commit fixado não tem `if` e o endpoint do contexto não tem lista fora de `data`.
