# Research: Investigação e configuração

## R1. Seções da configuração
**Decisão:** as seções do contrato, com os campos abaixo. Uma seção nunca alterada sai com os valores da implantação (`Mqd:*`) e a versão 0.

| Seção | Campos | Regras ([RN81](../../docs/01-requisitos/regras-de-negocio.md#rn81)) |
|---|---|---|
| `semaforo` | `verde`, `amarelo`, `coberturaMinima`, `validadasMinimas` | amarelo de 0,95 a 1; verde do amarelo a 1; cobertura de 0 a 1; validadas ≥ 1 |
| `gatilhos` | `limiarDoA3`, `atrasoMaximoMinutos`, `janelaSemOcorrenciaHoras`, `validadasParaResolver` | limiar do A3 de 0,95 a 1; os demais ≥ 1 |
| `destinos-de-alerta` | `niveis` (gatilho → `informativo`, `amarelo` ou `vermelho`) | A3 sempre vermelho ([RN69](../../docs/01-requisitos/regras-de-negocio.md#rn69)) |
| `amostragem` | `regras` (`role`, `frequencyClass` opcional, `percentual`), `amostrasPorErro` | percentual de 0 a 100, sem regra repetida; amostras de 1 a 10 ([RN28](../../docs/01-requisitos/regras-de-negocio.md#rn28), [RN43](../../docs/01-requisitos/regras-de-negocio.md#rn43)) |
| `mascara` | `atributos` | sempre com `companyCnpj` ([RN40](../../docs/01-requisitos/regras-de-negocio.md#rn40)) |
| `limites` | `limiteDoCorpoEmBytes`, `interacoesPorErro` | corpo de 1 byte a 4 MB, o teto da biblioteca; interações de 1 a 50 ([RN29](../../docs/01-requisitos/regras-de-negocio.md#rn29)) |
| `retencao` | `corpoNoLogDias`, `amostrasDias`, `logDeIngestaoDias`, `resultadosDias` | só leitura: `PUT` responde 405 ([RN44](../../docs/01-requisitos/regras-de-negocio.md#rn44)) |

Os webhooks dos destinos ficam na implantação, porque são segredos.

## R2. Vigência em até 1 minuto
**Decisão:** a configuração editável e a régua ativa ficam no MongoDB, na coleção `configuracao` (um documento por seção e um para a régua ativa, com `versao`). Cada processo relê a cada 30 segundos (`Mqd:Configuracao:Intervalo`), e a API relê logo depois de cada escrita. O avaliador, as rotas dos indicadores e o worker leem a configuração vigente a cada uso ([RN80](../../docs/01-requisitos/regras-de-negocio.md#rn80)).
**Por quê:** a releitura periódica não depende de mensageria nova e fica bem abaixo de 1 minuto.

## R3. Concorrência
**Decisão:** o `ETag` é `"v{versao}"`. A escrita só grava se a versão guardada for a do `If-Match` (filtro por versão no MongoDB): sem o cabeçalho, 428; com outra versão, 412 ([RN83](../../docs/01-requisitos/regras-de-negocio.md#rn83)).

## R4. Catálogo de réguas e ativação
**Decisão:** o catálogo é a régua embutida mais os arquivos `*.json` no formato da régua em `Mqd:Reguas:Pasta`, gerados por `mqd regua gerar`, que já recusa aviso fora da lista aceita. A ativação grava a régua ativa com a versão e o histórico. O worker confere a régua ativa a cada lote, depois da releitura, e troca o processador inteiro: um lote nunca mistura réguas, e os resultados gravados não mudam ([RN08](../../docs/01-requisitos/regras-de-negocio.md#rn08), [sequência 03](../../docs/03-design/sequencia/03-troca-de-regua.md)).
**Por quê:** a geração pela API, da sequência 03, pede baixar as specs dentro do serviço; a ferramenta da régua já faz isso no CI.

## R5. Corpo da resposta
**Decisão:** `GET /respostas/{id}/corpo` procura a amostra em `amostras`; sem amostra, lê o evento no log pela posição gravada em `validacoes` (`log_topico`, `log_particao`, `log_offset`) e mascara o corpo em memória com a máscara vigente, sem gravar ([RN45](../../docs/01-requisitos/regras-de-negocio.md#rn45)). Depois de `timestamp` + retenção do log, 410. A resposta traz `origem` (`amostra` ou `log`), `disponivelAte` e `destaques`, os caminhos de exemplo dos erros da resposta, que o back-office realça.

## R6. Aviso de amostra expirada
**Decisão:** o detalhe da validação traz `corpoDisponivelAte` (o maior fim entre a amostra e o log) e, numa resposta inválida depois desse instante, `avisos: ["amostra expirada"]` ([UC08](../../docs/01-requisitos/casos-de-uso/README.md#uc08), fluxo alternativo).

## R7. Detalhe do erro
**Decisão:** a chave opaca da spec 006 é lida de volta (papel, contraparte, endpoint, origem, campo e tipo). O detalhe junta o agregado de `erros_validacao`, o estado do avaliador, as contrapartes com o mesmo papel, endpoint, origem, campo e tipo (instituições afetadas) e os `x-fapi-interaction-id` de `xfapi_por_erro` agrupados por hora, até 50 por hora, nas últimas 24 horas antes da última ocorrência.

## R8. Exportação de evidência
**Decisão:** `GET /api/v1/evidencias?family=&de=&ate=`, janela de até 92 dias, em JSON com `Content-Disposition: attachment`. Leva a série diária do IC no recorte da prévia ([RN15](../../docs/01-requisitos/regras-de-negocio.md#rn15)), os erros do papel `SERVER` da família no período, com a primeira evidência e a data da correção (`resolvidoEm` do avaliador), e os tickets ligados, vazios até a spec 009, com o aviso "tickets entram com o retorno oficial". Só sai o valor já mascarado na gravação ([RN42](../../docs/01-requisitos/regras-de-negocio.md#rn42)).

## R9. Histórico
**Decisão:** o registro do histórico ganha `aprovador`, `propostaId` e `secao`. `GET /configuracao/historico` lista configuração e régua, do mais recente ao mais antigo, com o filtro por seção. Toda escrita exige `X-Motivo`.
