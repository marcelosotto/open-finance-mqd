# Research: Retorno oficial e conciliação

## R1. Formato provisório do arquivo
**Decisão:** enquanto [PA02](../../docs/01-requisitos/perguntas.md#pa02) não traz o exemplo anonimizado, o arquivo é CSV em UTF-8, com cabeçalho, separado por vírgula ou ponto e vírgula (o do cabeçalho vale; com ponto e vírgula, a vírgula decimal é aceita).

| Tipo | Colunas obrigatórias | Observação |
|---|---|---|
| `tickets` | `codigo`, `family`, `endpoint`, `campo`, `tipoOficial`, `emitidoEm`, `prazo`, `resolvidoEm` | Datas em ISO 8601; `resolvidoEm` vazio é ticket aberto |
| `iqd` | `mes`, `family`, `ic`, `ir`, `fc`, `iqf`, `ia`, `iqd` | Uma linha por família; `mes` em `AAAA-MM`, o mesmo em todas; `iqd` repetido |

Cabeçalho diferente, linha com coluna a menos, data ou número que não dá para ler ou arquivo vazio é formato desconhecido: 422 com a linha e a coluna, e nada é gravado ([UC09](../../docs/01-requisitos/casos-de-uso/README.md#uc09)).
**Por quê:** a proposta de PA02 é a carga manual de um arquivo; CSV é o que a planilha de quem recebe o retorno exporta. O leitor fica isolado no domínio, para trocar sem mexer no resto.

## R2. Guardado como veio
**Decisão:** coleção `retornos_oficiais` no MongoDB com os bytes originais, o SHA-256, o tipo, o período (a semana dos tickets ou o mês do IQD), o nome do arquivo, quem registrou e quando. Não há escrita depois do insert; a API responde 405 a `PUT`, `PATCH` e `DELETE`. O mesmo SHA-256 de novo é 409, para não duplicar tickets. Limite de 5 MB.

## R3. Ligação do ticket
**Decisão:** o ticket liga a todos os erros internos do papel `SERVER` com o mesmo endpoint, campo e tipo oficial, de qualquer contraparte ([RN71](../../docs/01-requisitos/regras-de-negocio.md#rn71)): o ticket é da instituição, e o erro interno é por receptora. Um ticket que reaparece é atualizado pelo código, com a ligação refeita.

## R4. IR da prévia
**Decisão:** por família e mês de emissão, IR = tickets resolvidos no prazo ÷ tickets decididos, em que decidido é resolvido ou com o prazo vencido. Sem ticket decidido, IR 1 com o aviso "IR não informado" ([RN53](../../docs/01-requisitos/regras-de-negocio.md#rn53)).
**Por quê:** um ticket aberto dentro do prazo ainda pode ser resolvido; contá-lo como falha puxaria a prévia para baixo antes do tempo.

## R5. Conciliação
**Decisão:** ao registrar o IQD do mês, e quando pedida por `POST /api/v1/conciliacoes/{mes}`, o MQD calcula a prévia do mês e compara por família IC, IQF e o IQD. A diferença de IC fica em pontos percentuais, com 2 casas. Diferença acima de 1 ponto, ou família do oficial sem tráfego na prévia, abre item de calibragem da régua para a família; ticket emitido no mês sem erro interno abre item de investigação ([RN72](../../docs/01-requisitos/regras-de-negocio.md#rn72), [PA10](../../docs/01-requisitos/perguntas.md#pa10)). Uma nova rodada troca a conciliação do mês e não repete item já aberto (chave por mês e família, ou por ticket).

## R6. Evidência
**Decisão:** a exportação da spec 007 passa a trazer os tickets ligados aos erros da família no período, e o aviso dos tickets sai.
