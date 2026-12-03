# Research: Zoom da instituição

## R1. Agrupar na mesma rota
**Decisão:** `agrupar` na conformidade, com a leitura `Agrupada` que a prévia e o avaliador já usam (colunas `familia` e `endpoint`). Uma linha por grupo, com o `periodo` igual ao início da janela.
**Por quê:** uma rota a menos no contrato e no BFF; o corte por papel, contraparte, família e endpoint vale igual.

## R2. Impacto pelas respostas
**Decisão:** `ordem=impacto` ordena por `respostas` (respostas distintas com o erro), depois pela última ocorrência.
**Por quê:** o IC conta respostas, não registros (RN50). As ocorrências seguem na linha, para o analista ver o tamanho do estrago dentro de cada resposta.

## R3. Período dos erros
**Decisão:** `de` (incluso) e `ate` (excluso) filtram as ocorrências pelo `timestamp` antes do agrupamento; primeira e última vez, respostas e ocorrências passam a ser do período.
