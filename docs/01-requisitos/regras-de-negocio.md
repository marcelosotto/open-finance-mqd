# Regras de Negócio

> Valem as [premissas](../00-visao-geral/premissas.md), em especial [PR02](../00-visao-geral/premissas.md#pr02): sem ADR, vale o comportamento do MQD oficial. Neste repositório, "Validador MQD" é o módulo da plataforma, e "MQD oficial" é o do Open Finance Brasil. Todas as regras estão em **rascunho**.

Relacionados: [casos de uso](casos-de-uso/README.md) · [requisitos](requisitos.md) · [contrato de entrada](contrato-de-entrada.md) · [confronto com a POC](confronto-com-a-poc.md) · [glossário](glossario.md) · [perguntas](perguntas.md)

**Coluna Origem:**
- `Oficial` cita a [fonte](../00-visao-geral/referencias.md) da regra.
- `Produto` é decisão deste projeto e pode ser mudada pela equipe.
- `Desvio` se afasta do oficial de propósito e cita a ADR que justifica.

## Régua
| ID | Regra | Origem |
|---|---|---|
| <a id="rn01"></a>RN01 | A **régua** é o conjunto de JSON Schemas gerados das specs OpenAPI oficiais das APIs de dados, fixadas por commit. Há um schema por **endpoint (template) × versão**, para toda operação `GET` com resposta 2xx `application/json`. | Desvio [ADR-002](../05-adr/ADR-002-regua-das-specs-por-commit.md): o oficial usa schemas do servidor central, gerados das mesmas specs ([F03](../00-visao-geral/referencias.md#f03)) |
| <a id="rn02"></a>RN02 | A conversão de OpenAPI 3.0 para JSON Schema segue estas regras: <ul><li>`$ref` vira `$defs`, com proteção contra ciclo;</li><li>`nullable: true` vira `type: [t, "null"]`;</li><li>mantém `type`, `required`, `properties`, `items`, `enum`, `pattern`, `minLength`/`maxLength`, `minimum`/`maximum`, `minItems`/`maxItems` e `allOf`/`oneOf`/`anyOf`;</li><li>mantém `additionalProperties` só quando a spec declara;</li><li>descarta `example`, `description`, `discriminator`, `readOnly` e `x-*`.</li></ul> | Produto |
| <a id="rn03"></a>RN03 | `format` só vira regra para `date` e `date-time`. As specs usam `format: double` e `format: integer` em campos string, que não são formatos do JSON Schema: esses ficam de fora. | Produto |
| <a id="rn04"></a>RN04 | Um `pattern` que não compila no motor de expressões regulares vira **aviso** com endpoint e campo, e a regra dele é ignorada. A régua sobe mesmo assim. A lista de avisos aceitos é fechada: um aviso novo quebra o teste da régua. | Produto |
| <a id="rn05"></a>RN05 | Cada schema tem um **`schema_hash`**: os 8 primeiros caracteres hexadecimais do SHA-256 do JSON Schema gerado. Todo resultado grava o hash, a versão da spec e o commit da régua. | Produto |
| <a id="rn06"></a>RN06 | **Versão do endpoint.** A versão maior vem da URL (`v2`). Quando há mais de uma versão de spec dentro da mesma versão maior, vale a **mais recente** do commit fixado, como no oficial. | Oficial [F02](../00-visao-geral/referencias.md#f02) |
| <a id="rn07"></a>RN07 | **Escopo de endpoints.** A régua cobre as famílias da tabela de endpoints validados pelo MQD oficial: contas, cartões, dados cadastrais, operações de crédito, investimentos, câmbio, consentimento, recursos e portabilidade de crédito. Endpoint fora da tabela é validado, mas fica fora da prévia do IQD (marcado `fora_do_escopo_oficial`). | Oficial [F12](../00-visao-geral/referencias.md#f12) + Produto |
| <a id="rn08"></a>RN08 | **Troca de régua.** Uma régua nova entra pelo commit e só passa a valer quando é **ativada**. Resultados antigos não são reescritos, salvo por reprocessamento ([RN76](#rn76)). A ativação fica no histórico, com autor e data. | Produto |
| <a id="rn09"></a>RN09 | A versão do cliente oficial usada como referência de paridade fica fixada (hoje `v.2.3.3`, de 19/11/2026). Uma versão nova abre revisão das regras de paridade (RN20 a RN26). | Produto, sobre [F08](../00-visao-geral/referencias.md#f08) e [F09](../00-visao-geral/referencias.md#f09) |

## Entrada
| ID | Regra | Origem |
|---|---|---|
| <a id="rn10"></a>RN10 | O Validador MQD recebe só os eventos do [contrato de entrada](contrato-de-entrada.md), `resposta.capturada` e `paginacao.concluida`, enviados pela biblioteca de captura ao **ingestor próprio** do Validador MQD. Ninguém fala direto com o broker ([ADR-003](../05-adr/ADR-003-ingestao.md)). | Produto |
| <a id="rn11"></a>RN11 | **No recebimento**, valida-se só a autenticação, o envelope do contrato (campos obrigatórios e tipos), o tamanho e a taxa por produtor. Um campo opcional que o ingestor não conhece, vindo de uma versão MINOR mais nova do contrato, é aceito e ignorado. O corpo **nunca** é recusado pelo conteúdo: um corpo fora do schema é o dado que o MQD mede. | Produto |
| <a id="rn12"></a>RN12 | Só entram respostas **`GET` 2XX com corpo** de endpoint conhecido. A biblioteca de captura já filtra na origem, por um filtro configurável (minimização da LGPD). O ingestor recusa, por defesa, o evento que escapar do filtro. Status de erro, limite e timeout são do Validador PCM. | Oficial [F07](../00-visao-geral/referencias.md#f07) (o cliente oficial valida respostas de sucesso) + Produto (filtro na origem) |
| <a id="rn13"></a>RN13 | Cada evento tem um `eventId` idempotente (UUID v5, gerado pela biblioteca: a mesma ocorrência gera sempre o mesmo valor). Um evento repetido é descartado e contado. | Produto |
| <a id="rn14"></a>RN14 | Todo evento tem **`role`**, com os valores do reporte oficial do PCM: `SERVER` (a instituição como transmissora) ou `CLIENT` (a instituição como receptora). A **instituição contraparte** (`organisationId`) é o `clientOrgId` no `SERVER` (a receptora que chamou) e o `serverOrgId` no `CLIENT` (a transmissora que respondeu). | Oficial [F17](../00-visao-geral/referencias.md#f17) (nomes) + Produto ([PR10](../00-visao-geral/premissas.md#pr10)) |
| <a id="rn15"></a>RN15 | Todo evento tem **`source`** (`trafego`, `coleta` ou `carga`) e **`environment`**. Só entra na prévia do IQD o `role` `SERVER` com `source` `trafego` no ambiente de produção. As outras combinações aparecem em separado. | Produto |
| <a id="rn16"></a>RN16 | Endpoint sem schema na régua vira `not_validated` com o motivo `no_schema` e entra na lista de **endpoints não suportados**, com versão e contagem, como no relatório oficial (`UnsupportedEndpoints`). | Oficial [F06](../00-visao-geral/referencias.md#f06) |
| <a id="rn17"></a>RN17 | **Documento do cliente.** O Validador MQD nunca recebe CPF ou CNPJ em claro fora do corpo. Quando precisa identificar o cliente, recebe o pseudônimo pronto (`documentHash`, HMAC-SHA256) e a versão da chave (`hmacKeyVersion`). A chave HMAC é única na plataforma, fica no cofre de segredos, com versão e rotação, e o Validador MQD nunca a lê. No ambiente local, a chave é falsa e fixa. **Gravação (revista em 23/11/2026, pendente do jurídico, [PA04](perguntas.md#pa04)):** `documentHash` e `hmacKeyVersion` são gravados em `validacoes`, com a retenção dela, para a busca do atendimento ([ADR-009](../05-adr/ADR-009-api-para-o-back-office.md)). A gravação fica atrás de uma chave de implantação: desligada em produção até o jurídico aprovar, ligada no ambiente local. | Produto ([PR05](../00-visao-geral/premissas.md#pr05)) |
| <a id="rn18"></a>RN18 | **Conta e consentimento.** `consentId` é gravado em `validacoes` sempre que vier no evento. `accountHash` (HMAC da conta, com a mesma chave e a mesma `hmacKeyVersion` do `documentHash`, desde o contrato de envio 0.5.0) é gravado como o `documentHash` ([RN17](#rn17)), atrás da mesma chave de implantação. Ele só existe na família Contas e vem vazio quando a biblioteca não conhece a conta, então a busca por conta só encontra validações de Contas. Com a gravação de pseudônimos desligada, a busca por conta responde 422, como a por documento. | Produto ([ADR-009](../05-adr/ADR-009-api-para-o-back-office.md)) |

## Validação de schema (paridade com o MQD)
| ID | Regra | Origem |
|---|---|---|
| <a id="rn20"></a>RN20 | Só o **corpo** da resposta é validado contra o JSON Schema. Esta é a origem `schema`. | Oficial [F08](../00-visao-geral/referencias.md#f08) |
| <a id="rn21"></a>RN21 | Erros de schema condicional (`if`/`then`/`else`) são descartados. | Oficial [F08](../00-visao-geral/referencias.md#f08) |
| <a id="rn22"></a>RN22 | O **caminho do campo** é normalizado como no oficial: <ul><li>quando o caminho contém `data`, os segmentos numéricos (índices de array) são removidos: `data.0.transactionAmount.amount` vira `data.transactionAmount.amount`;</li><li>em `required` e em `additionalProperties`, o campo é o do objeto pai (`data`, e não `data.brandName`); o nome do campo ausente ou a mais fica no caminho de exemplo;</li><li>um erro na raiz do corpo tem o campo `(root)`.</li></ul> Conferido pelo corpus de paridade (spec 011): o cliente `v.2.3.3` relata o pai, e não o campo ausente. | Oficial [F08](../00-visao-geral/referencias.md#f08) |
| <a id="rn23"></a>RN23 | O endpoint é identificado pelo **template** (`/open-banking/accounts/v2/accounts/{accountId}/transactions`), nunca pela URL real. | Oficial [F06](../00-visao-geral/referencias.md#f06) |
| <a id="rn24"></a>RN24 | Todo erro grava duas coisas: <ul><li>o **tipo de erro oficial**, com o nome usado pela biblioteca do cliente oficial (`required`, `invalid_type`, `enum`, `pattern`, `format`, `string_gte`, `string_lte`, `number_gte`, `number_lte`, `array_min_items`, `array_max_items`, `additional_property_not_allowed` e demais);</li><li>a **palavra-chave** do JSON Schema que reprovou.</li></ul> A tabela de equivalência faz parte da régua e tem teste. Como no oficial, um tipo errado encerra a avaliação do campo: `"type": "string"` com `enum` diante do número 10 dá só `invalid_type`. | Oficial [F16](../00-visao-geral/referencias.md#f16) + Produto |
| <a id="rn25"></a>RN25 | **Agrupamento.** Dentro da mesma resposta, a mesma regra no mesmo campo vira **uma** linha com `ocorrencias`. Por exemplo, 37 transações com o mesmo `amount` inválido dão 1 linha com 37 ocorrências. Cada linha guarda um caminho real de exemplo (`/data/37/transactionAmount/amount`), o valor encontrado mascarado e o que a régua pede. | Produto (o oficial agrega por campo e tipo no relatório) |
| <a id="rn26"></a>RN26 | **Resultado por resposta:** <ul><li>`valid`;</li><li>`invalid`, quando há ao menos um erro de qualquer origem;</li><li>`not_validated`, com um destes motivos: `no_schema`, `not_json`, `sampled_out`, `body_too_large` ou `validator_error`.</li></ul> A validação nunca lança erro para fora. | Produto |
| <a id="rn27"></a>RN27 | Um corpo acima do limite (2 MB por padrão, configurável) não é validado e recebe `body_too_large`. | Produto |
| <a id="rn28"></a>RN28 | **Amostragem.** O percentual validado é configurável por papel e por classe de frequência, com 100% como padrão. A escolha é **determinística**: o hash do `x-fapi-interaction-id` define se a resposta entra. A resposta fora da amostra recebe `sampled_out` e conta na cobertura. | Desvio [ADR-008](../05-adr/ADR-008-amostragem-deterministica.md): o oficial usa taxas da configuração central por papel e por vazão ([F06](../00-visao-geral/referencias.md#f06)) |
| <a id="rn29"></a>RN29 | A lista de `x-fapi-interaction-id` com erro é guardada por campo e tipo de erro, como a `XFapiList` do relatório oficial, até 50 por hora. É a evidência que a instituição recebe nos tickets. | Oficial [F06](../00-visao-geral/referencias.md#f06) + Produto (limite) |

## Regras além do MQD
| ID | Regra | Origem |
|---|---|---|
| <a id="rn30"></a>RN30 | **Cabeçalho.** Um `x-fapi-interaction-id` ausente na resposta, ou diferente do enviado na requisição, vira erro da origem `header`. No `CLIENT`, compara `receivedFapiInteractionId` com `fapiInteractionId`. No `SERVER`, `receivedFapiInteractionId` vazio quer dizer que a instituição gerou o valor e não é erro. | Desvio [ADR-005](../05-adr/ADR-005-paridade-e-regras-extras.md) |
| <a id="rn31"></a>RN31 | **Janela de datas.** Um registro de `data[]` com data fora da janela pedida na query vira erro da origem `business`. Os pares de filtro são `fromBookingDate`/`toBookingDate`, `fromTransactionDate`/`toTransactionDate` e `fromDueDate`/`toDueDate`. Data-hora em UTC é comparada no dia de Brasília. | Desvio [ADR-005](../05-adr/ADR-005-paridade-e-regras-extras.md) |
| <a id="rn32"></a>RN32 | Erros `header` e `business` **nunca** entram no IC da prévia ([RN50](#rn50)). Eles entram só na conformidade ampliada ([RN52](#rn52)). | Produto ([PR03](../00-visao-geral/premissas.md#pr03)) |

## Regras entre páginas
| ID | Regra | Origem |
|---|---|---|
| <a id="rn35"></a>RN35 | Quando `meta.totalRecords` difere do total dos registros entregues em todas as páginas da consulta, há erro `business` em `meta.totalRecords`. | Desvio [ADR-005](../05-adr/ADR-005-paridade-e-regras-extras.md) |
| <a id="rn36"></a>RN36 | O mesmo `transactionId` em mais de uma página da mesma consulta é erro `business` em `data.transactionId`. Cada página a mais com o id conta uma ocorrência. | Desvio [ADR-005](../05-adr/ADR-005-paridade-e-regras-extras.md) |
| <a id="rn37"></a>RN37 | Os erros entre páginas ficam no `trace_id` da **primeira** página. Se a paginação foi abortada, nada é avaliado: a biblioteca de captura não envia `paginacao.concluida`. | Produto |

## Máscara, amostras e retenção
| ID | Regra | Origem |
|---|---|---|
| <a id="rn40"></a>RN40 | **Atributos mascarados:** `companyCnpj`, que é sempre mascarado, como no oficial, mais uma lista configurável. Padrão: `cpfNumber`, `cnpjNumber`, `documentNumber`, `partieCnpjCpf`, `civilName`, `socialName`, `email`, `phoneNumber`, `transactionName`. | Oficial [F08](../00-visao-geral/referencias.md#f08) + Produto |
| <a id="rn41"></a>RN41 | **Máscara:** <ul><li>string fica com o primeiro e o último caractere, e o resto vira `*`;</li><li>número vira `0`;</li><li>booleano vira `false`.</li></ul> | Oficial [F08](../00-visao-geral/referencias.md#f08) |
| <a id="rn42"></a>RN42 | A máscara vale para o valor de exemplo do erro e para o payload de amostra, **antes** de gravar. Nenhum documento puro (CPF ou CNPJ) é gravado. | Produto ([PR05](../00-visao-geral/premissas.md#pr05)) |
| <a id="rn43"></a>RN43 | **Amostras:** até `amostrasPorErro` payloads (padrão 5, aceito de 1 a 10) por papel × instituição × endpoint × campo × tipo de erro, por hora. O limite vale para o **ambiente**, não por instância. | Oficial [F08](../00-visao-geral/referencias.md#f08) (1 a 10, padrão 5) + Produto (por hora e por ambiente) |
| <a id="rn44"></a>RN44 | **Retenção (proposta, pendente do jurídico, [PA04](perguntas.md#pa04)):** <ul><li>corpo bruto nos tópicos do MQD no Kafka: 7 dias, com acesso restrito ao ingestor, aos consumidores e à API do Validador MQD ([RN45](#rn45), [RN46](#rn46)). É a janela de reprocessamento, menor que os 30 dias de releitura da plataforma;</li><li>amostras de respostas inválidas, mascaradas com o formato preservado: 7 dias;</li><li>log de ingestão, só com metadados: 30 dias;</li><li>resultados por resposta e erros: 90 dias, para cobrir o IQD do mês anterior, que sai a partir do dia 15;</li><li>agregados por hora e indicadores: 13 meses;</li><li>retorno oficial e conciliação: sem expiração.</li></ul>No ClickHouse, a retenção é aplicada por TTL, com partição mensal. O jurídico também revisa o acesso de operação do fornecedor do ClickHouse no modelo BYOC ([PA05](perguntas.md#pa05)). | Produto |
| <a id="rn45"></a>RN45 | **Corpo mascarado sob demanda.** Pelo `fapiInteractionId`, a API devolve a amostra gravada, se existir; senão, lê o corpo no log (pela posição gravada em `validacoes`) e aplica a máscara de [RN40](#rn40) e [RN41](#rn41) em memória, sem gravar. Depois da retenção do log, responde 410. A resposta nunca vai para cache. | Produto ([ADR-009](../05-adr/ADR-009-api-para-o-back-office.md)) |
| <a id="rn46"></a>RN46 | **Corpo bruto.** O acesso ao corpo sem máscara fica **desligado** por chave de implantação até o jurídico aprovar ([PA04](perguntas.md#pa04)); desligado, responde 403. Ligado, exige o perfil `engenharia`, justificativa e o `acessoId` do BFF, grava o acesso no histórico **antes** de ler o log e responde 410 depois da retenção. A chave não pode ser mudada pela configuração do back-office. | Produto ([ADR-009](../05-adr/ADR-009-api-para-o-back-office.md)) |

## Indicadores
| ID | Regra | Origem |
|---|---|---|
| <a id="rn50"></a>RN50 | **IC da prévia** = respostas validadas sem erro de origem `schema` ÷ respostas validadas. Entram só o recorte da prévia ([RN15](#rn15)) e os endpoints do escopo oficial. É calculado por família de API, por endpoint e por hora, e acumulado no mês civil. | Oficial [F01](../00-visao-geral/referencias.md#f01) (IC = requisições sem erro ÷ total) + Produto (recorte) |
| <a id="rn51"></a>RN51 | **Cobertura** = respostas validadas ÷ respostas recebidas. `not_validated` fica fora do IC e aparece só aqui. | Produto ([PR06](../00-visao-geral/premissas.md#pr06)) |
| <a id="rn52"></a>RN52 | **Conformidade ampliada** = respostas sem erro de nenhuma origem ÷ respostas validadas. Aparece ao lado do IC, nunca no lugar dele. | Produto ([ADR-005](../05-adr/ADR-005-paridade-e-regras-extras.md)) |
| <a id="rn53"></a>RN53 | **Prévia do IQD do mês**, com as fórmulas oficiais: <ul><li>`IQF = (IR × 0,25 + IC × 0,75) × FC` por família;</li><li>`IQD = Σ (IQF × IA)`, em que IA é a participação da família no tráfego validado do mês.</li></ul> IR vem dos tickets registrados ([RN71](#rn71)). FC vem da saúde do cliente oficial ([RN73](#rn73)). Sem dado de IR ou FC, o valor considerado é 1 e a prévia mostra "IR não informado" ou "FC não informado". | Oficial [F01](../00-visao-geral/referencias.md#f01) + Produto (valor padrão) |
| <a id="rn54"></a>RN54 | **Classificação:** CONFORME quando o IQD ou o IQF é maior ou igual a 0,95; NÃO CONFORME abaixo disso. | Oficial [F01](../00-visao-geral/referencias.md#f01), [F10](../00-visao-geral/referencias.md#f10) |
| <a id="rn55"></a>RN55 | **Semáforo** por endpoint e por instituição, configurável: <ul><li>verde: IC maior ou igual a 99%;</li><li>amarelo: IC maior ou igual a 95%;</li><li>vermelho: IC abaixo de 95%;</li><li>sem dado: nenhuma resposta validada.</li></ul> O amarelo nunca fica abaixo do limiar oficial. | Produto, ancorado em [F01](../00-visao-geral/referencias.md#f01) |
| <a id="rn56"></a>RN56 | Uma janela com cobertura abaixo de 80%, ou com menos de 30 respostas validadas, é marcada como **amostra insuficiente**. Ela não fica verde e não dispara alerta de IC. | Produto |
| <a id="rn57"></a>RN57 | O `role` `CLIENT` (receptora) tem os mesmos indicadores, calculados por transmissora contraparte: é o **painel de qualidade das outras instituições**. Eles **nunca** entram na prévia do IQD da instituição. O uso é interno, com a evidência pronta para levar à outra instituição ([PA03](perguntas.md#pa03)). | Produto ([PR10](../00-visao-geral/premissas.md#pr10)) |
| <a id="rn58"></a>RN58 | **A própria instituição fora da visão de cliente.** Quando a coleta busca os dados da própria instituição (em homologação, pelos endpoints de verdade; no ambiente local, pelo banco do Simulador que faz o papel dela), as respostas `CLIENT` cuja contraparte é a própria instituição não entram no painel das outras instituições ([RN57](#rn57)), no gatilho A4 nem na lista de erros. Elas continuam gravadas. A qualidade dela é medida pelo `role` `SERVER`, na prévia do IQD. O `organisationId` vem da configuração `Mqd__Indicadores__InstituicaoPropria`; vazio, nada sai. | Produto (spec 014) |

## Ciclo de vida do erro
| ID | Regra | Origem |
|---|---|---|
| <a id="rn60"></a>RN60 | Um **erro de qualidade** é identificado por: papel × instituição contraparte × endpoint × origem × campo × tipo de erro. | Produto |
| <a id="rn61"></a>RN61 | **Estados do erro:** <ul><li>**novo**: primeira ocorrência nas últimas 24 h;</li><li>**ativo**: segue aparecendo;</li><li>**resolvido**: sem ocorrência há 24 h (configurável) **e com ao menos 30 respostas validadas** do endpoint nesse intervalo. Ficar sem tráfego não resolve um erro;</li><li>**reaberto**: voltou depois de resolvido.</li></ul> | Produto |
| <a id="rn62"></a>RN62 | Todo erro guarda a primeira e a última vez em que apareceu e o `trace_id` da primeira ocorrência, que é a primeira evidência. | Produto |

## Alertas
| ID | Regra | Origem |
|---|---|---|
| <a id="rn65"></a>RN65 | **Gatilhos de alerta** (com a cobertura suficiente de [RN56](#rn56)), em dois ritmos ([PA06](perguntas.md#pa06)): <ul><li>**Em minutos** (avaliados a cada 5 minutos, configurável), para quebra e prazo em risco:<ul><li>**A2:** erro novo de schema no `role` `SERVER`;</li><li>**A5:** cliente oficial sem reporte no dia, cobertura abaixo de 80% ou atraso de ingestão acima de 15 minutos.</li></ul></li><li>**Em até 1 hora**, para tendência de qualidade:<ul><li>**A1:** IC do endpoint, no `role` `SERVER`, abaixo do amarelo na última hora;</li><li>**A3:** prévia do IQF de uma família abaixo de 0,95 no acumulado do mês;</li><li>**A4:** IC de uma transmissora contraparte abaixo do amarelo no `role` `CLIENT`.</li></ul></li></ul> | Produto |
| <a id="rn66"></a>RN66 | Há no máximo **um alerta aberto** por gatilho × papel × instituição × endpoint. Um disparo repetido só atualiza o alerta aberto. | Produto |
| <a id="rn67"></a>RN67 | **Estados do alerta:** aberto → reconhecido → encerrado. O alerta é encerrado sozinho quando a condição fica normal por 2 janelas seguidas. Toda mudança fica no histórico. | Produto |
| <a id="rn68"></a>RN68 | Todo alerta leva evidência: endpoint, campo, tipo de erro, esperado, valor mascarado, até 5 `x-fapi-interaction-id` e o link da investigação. | Produto |
| <a id="rn69"></a>RN69 | **Níveis e destinos** ([PA08](perguntas.md#pa08)), iguais aos do Validador PCM: <ul><li>**informativo:** só no painel. Padrão de A4;</li><li>**amarelo:** painel e chat do time. Padrão de A1, A2 e A5;</li><li>**vermelho:** também na ferramenta de incidentes, com cópia para conformidade quando há impacto regulatório. Padrão de A3 e de A5 quando o cliente oficial passa de 3 dias sem reporte no mês ([RN73](#rn73)).</li></ul>O nível de cada gatilho é configurável, mas A3 nunca fica abaixo de vermelho. | Produto |

## Retorno oficial e conciliação
| ID | Regra | Origem |
|---|---|---|
| <a id="rn70"></a>RN70 | O **retorno oficial** é registrado como veio, sem edição: os tickets semanais (de sábado a sábado) e o IQD mensal. Proposta: carga manual do arquivo no back-office ([PA02](perguntas.md#pa02), pendente). | Oficial [F01](../00-visao-geral/referencias.md#f01) + Produto |
| <a id="rn71"></a>RN71 | Cada ticket fica ligado ao erro interno equivalente (endpoint × campo × tipo de erro) e guarda o prazo de resolução. O IR da prévia é a razão entre os tickets resolvidos no prazo e o total de tickets. | Oficial [F01](../00-visao-geral/referencias.md#f01) |
| <a id="rn72"></a>RN72 | **Conciliação.** Quando chega o IQD do mês, o MQD compara IC, IQF e IQD com a prévia e grava a diferença por família. Uma diferença acima de **1 ponto percentual** no IC abre um item de calibragem da régua. Um ticket sem erro interno equivalente abre um item de investigação. | Produto |
| <a id="rn73"></a>RN73 | **FC da prévia.** É estimado pela saúde do cliente oficial: dias do mês com relatório enviado, lidos das métricas do próprio cliente (Prometheus), quando estão disponíveis. Sem as métricas, o FC fica "não informado" ([RN53](#rn53)). Mais de 3 dias sem reporte no mês dispara o alerta A5 vermelho e marca a família como em risco de desconformidade. Disponibilidade do cliente abaixo de 90% também marca risco. O Validador MQD só lê: não encaminha nada ao cliente oficial, e o envio oficial continua no sistema atual ([PA11](perguntas.md#pa11)). | Oficial [F02](../00-visao-geral/referencias.md#f02), [F04](../00-visao-geral/referencias.md#f04) + Produto |
| <a id="rn74"></a>RN74 | O relatório de desconformidade (5 dias úteis) e o plano de adequação (10 dias úteis) são entregues pela instituição, fora do MQD. O MQD fornece a **evidência** em exportação: série do IC, erros, primeira evidência e data da correção. | Oficial [F10](../00-visao-geral/referencias.md#f10) + Produto |

## Reprocessamento e configuração
| ID | Regra | Origem |
|---|---|---|
| <a id="rn76"></a>RN76 | **Reprocessar** é reler o log de ingestão de um período, dentro da retenção, com uma régua escolhida. Os resultados novos levam o novo `schema_hash`. Os antigos ficam, marcados como substituídos, e os indicadores usam por padrão a régua mais recente de cada período. | Produto ([PR08](../00-visao-geral/premissas.md#pr08)) |
| <a id="rn77"></a>RN77 | Reprocessar não gera alerta nem conta como erro novo. Muda só os indicadores e o ciclo de vida do período reprocessado. | Produto |
| <a id="rn80"></a>RN80 | Uma mudança de configuração (limiares, amostragem, máscara, retenção, gatilhos) vale em até 1 minuto, sem reiniciar, e fica no histórico com autor, data, antes e depois. | Produto |
| <a id="rn81"></a>RN81 | Na configuração, os limiares não podem ficar abaixo dos oficiais: amarelo e gatilho A3 no mínimo em 95%. A máscara não pode tirar `companyCnpj`. | Produto, sobre [F01](../00-visao-geral/referencias.md#f01) e [F08](../00-visao-geral/referencias.md#f08) |

## API do back-office
| ID | Regra | Origem |
|---|---|---|
| <a id="rn82"></a>RN82 | **Quem chama e o histórico.** A API do Validador MQD só aceita o BFF do back-office, por token de serviço ou mTLS interno. Todo pedido traz `X-Correlation-Id`, `X-Usuario` e `X-Perfil`; toda escrita traz também `X-Motivo` e, quando houver aprovação, `X-Aprovador` e `X-Proposta-Id`. Texto com acento em `X-Motivo` e `X-Aprovador` chega codificado por percentual (UTF-8, RFC 3986), como o BFF manda a todos os módulos, e é decodificado antes do histórico. O histórico grava esses valores com o antes e o depois. | Produto ([ADR-009](../05-adr/ADR-009-api-para-o-back-office.md)) |
| <a id="rn83"></a>RN83 | **Concorrência.** Configuração, régua e alerta saem com `ETag`. Uma escrita sem `If-Match` responde 428; com uma versão que já mudou, 412. | Produto |
| <a id="rn84"></a>RN84 | **Busca por pseudônimo.** `documentHash` e `accountHash` só chegam no corpo de um `POST` de consulta, nunca na URL, e esse corpo não vai para o log. O histórico registra quem buscou, o tipo de critério e quantas linhas voltaram, sem o hash. A janela máxima é de 90 dias. Nenhuma resposta traz documento ou conta em claro. | Produto ([PR05](../00-visao-geral/premissas.md#pr05)) |

## <a id="adiados"></a>Adiados
- Carga automática do retorno oficial (tickets e IQD) por integração, que depende de [PA02](perguntas.md#pa02).
- Regras de negócio além de datas e paginação, como saldo × extrato, coerência entre cartão e fatura, e consistência entre famílias.
- Relatório formal para as outras instituições: por enquanto, o uso é interno ([PA03](perguntas.md#pa03)).
- Validação de respostas de erro (4xx e 5xx) contra o schema de erro.

## Perguntas em aberto
Ver [perguntas.md](perguntas.md).
