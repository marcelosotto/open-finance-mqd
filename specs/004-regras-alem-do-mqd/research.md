# Research: Regras além do MQD

## <a id="r1"></a>R1 — Onde as regras rodam

- **Decisão:** as regras da resposta (`IRegraDaResposta`) ficam no domínio e rodam no `ValidadorDeResposta`, depois do schema e só quando o corpo foi validado; os erros entram na mesma lista, com a origem própria. As regras entre páginas (`RegrasEntrePaginas`) também ficam no domínio, e o worker as aplica ao `paginacao.concluida`.
- **Por quê:** [C4](../../docs/02-arquitetura/c4/C4-codigo.md) já desenha `IRegraDaResposta` com `RegraInteractionId` e `RegraJanelaDeDatas`; o resumo da paginação leva só contagens e ids ([sequência 02](../../docs/03-design/sequencia/02-regras-entre-paginas.md)).

## <a id="r2"></a>R2 — Campos de cada par de filtro

- **Levantamento** (régua fixada e janela de coleta do Coletor, 02/12/2026): Contas usa `fromBookingDate`/`toBookingDate` e `transactionDateTime`; Cartão, `fromTransactionDate`/`toTransactionDate` e `transactionDateTime`; faturas, `fromDueDate`/`toDueDate` e `dueDate`; investimentos, `fromTransactionDate`/`toTransactionDate` e `transactionDate`. Fundos usa `fromTransactionConversionDate`, que [RN31](../../docs/01-requisitos/regras-de-negocio.md#rn31) não lista: fica de fora.
- **Brasília:** UTC−3 fixo, sem horário de verão desde 2019, como no Coletor.

## <a id="r3"></a>R3 — Gravar os erros entre páginas sem contar em dobro

- **Decisão:** migração 3 acrescenta `erros_paginacao` em `validacoes`. O worker lê a linha da primeira página (`FINAL`), grava `erros_paginacao` com o valor da avaliação (não somado), troca `valid` por `invalid` e regrava com `validado_em` novo, que o `ReplacingMergeTree` escolhe. Os erros vão para `erros_validacao` com a hora da primeira página.
- **Ordem:** no mesmo lote, as páginas são gravadas antes das paginações. Se a primeira página ainda não existe (chegou em outro lote, depois), os erros saem com a hora do evento e a linha não é regravada.
- **Alternativa:** somar em `erros_negocio`. Rejeitada: um reprocessamento contaria de novo.
