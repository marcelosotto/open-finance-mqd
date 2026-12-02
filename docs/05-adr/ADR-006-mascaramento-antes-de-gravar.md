# ADR-006: Máscara antes de gravar

**Status:** Aceito em 01/12/2026 pelo staff de engenharia (depende de [PA04](../01-requisitos/perguntas.md#pa04))
**Data:** 2026-11-22

## Contexto
O corpo das APIs de dados traz CPF, CNPJ, nomes, e-mails e telefones. A investigação precisa do valor que errou e do payload. O cliente oficial mascara atributos de uma lista, sempre com `companyCnpj`: a string fica com o primeiro e o último caractere, o número vira 0 e o booleano vira false ([F08](../00-visao-geral/referencias.md#f08)).

## Decisão
- A máscara do oficial vale para o valor de exemplo e para o payload, **antes** de qualquer gravação no MQD ([RN40](../01-requisitos/regras-de-negocio.md#rn40) a [RN42](../01-requisitos/regras-de-negocio.md#rn42)).
- A lista padrão é a do oficial, acrescida dos atributos pessoais das APIs de dados. `companyCnpj` não pode sair.
- O corpo bruto só existe no log de ingestão, com retenção curta e acesso restrito ([ADR-003](ADR-003-ingestao.md)). A API mostra o corpo mascarado em memória e o bruto só com justificativa, desligado até o jurídico aprovar ([ADR-009](ADR-009-api-para-o-back-office.md)).
- Um teste percorre todas as saídas (tabelas, logs, alertas, exportações) e falha se um documento de exemplo aparecer ([RNF08](../01-requisitos/requisitos.md#rnf08)).

## Alternativas consideradas
- **Mascarar no Coletor:** o log não teria dado pessoal, mas a validação precisa do valor real para `pattern` e `type`. Uma máscara antes da validação mudaria o veredito.
- **Hash do documento:** permite cruzar, mas o CPF tem espaço pequeno, então um hash simples é reversível por força bruta. Por isso o pseudônimo usado é HMAC com a chave da plataforma, que o Validador MQD não lê ([RN17](../01-requisitos/regras-de-negocio.md#rn17)).
- **Não guardar payload:** é a opção B de [PA04](../01-requisitos/perguntas.md#pa04). A investigação fica só com o campo e o valor mascarado.

## Consequências
- Dado pessoal em claro no MQD só no log, por até 7 dias. Pseudônimos ficam em `validacoes` por 90 dias, se o jurídico aprovar ([ADR-009](ADR-009-api-para-o-back-office.md)).
- Um atributo pessoal fora da lista sai sem máscara. A lista é revisada a cada versão nova das specs.
