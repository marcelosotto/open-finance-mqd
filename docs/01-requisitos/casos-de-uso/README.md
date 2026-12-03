# Casos de Uso

Relacionados: [regras de negócio](../regras-de-negocio.md) · [requisitos](../requisitos.md) · [personas](../../00-visao-geral/personas.md) · [glossário](../glossario.md) · [cenários Gherkin](../gherkin/)

## Atores
| Ator | Descrição |
|---|---|
| **Analista** | Acompanha a conformidade e investiga (Paula). |
| **Engenheiro** | Corrige as APIs da instituição e recebe os alertas técnicos (Renato). |
| **Conformidade** | Responde pelo IQD, registra o retorno oficial e concilia (Sílvia). |
| **Operador** | Mantém régua, configuração e reprocessamento (Tiago). |
| **Biblioteca de captura** | Parte do Coletor que roda nos sistemas que chamam (`CLIENT`) e nas APIs que respondem (`SERVER`) e entrega as respostas e os resumos de paginação ao ingestor do Validador MQD. |
| **Sistema** | Processos automáticos do MQD: validação, agregação e alertas. |

## Diagrama

```mermaid
flowchart LR
  A([Analista])
  E([Engenheiro])
  C([Conformidade])
  O([Operador])
  COL([Biblioteca de captura])
  S([Sistema])

  subgraph Entrada["Entrada e régua"]
    UC01[UC01 Receber eventos da biblioteca de captura]
    UC02[UC02 Gerar e ativar a régua]
  end
  subgraph Validacao["Validação"]
    UC03[UC03 Validar resposta]
    UC04[UC04 Avaliar regras entre páginas]
  end
  subgraph Indicadores["Indicadores e alertas"]
    UC05[UC05 Acompanhar a prévia do IQD]
    UC06[UC06 Acompanhar conformidade]
    UC07[UC07 Tratar alerta]
    UC14[UC14 Acompanhar a saúde]
  end
  subgraph Investigacao["Investigação"]
    UC08[UC08 Investigar erro]
    UC13[UC13 Exportar evidência]
  end
  subgraph Oficial["Retorno oficial"]
    UC09[UC09 Registrar retorno oficial]
    UC10[UC10 Conciliar]
  end
  subgraph Operacao["Operação"]
    UC11[UC11 Reprocessar período]
    UC12[UC12 Configurar]
  end

  COL --> UC01
  S --> UC03 & UC04
  O --> UC02 & UC11 & UC12 & UC14
  A --> UC06 & UC08
  E --> UC07 & UC08
  C --> UC05 & UC09 & UC10 & UC13
```

<!-- svg: 01-requisitos--casos-de-uso--README--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/01-requisitos--casos-de-uso--README--1.svg)</sub>

## Status dos casos de uso
| Status | Significado |
|---|---|
| **Rascunho** | Escrito, ainda não revisado pela equipe. |
| **Em revisão** | Sendo validado; pode ter pontos em aberto. |
| **Aprovado** | Revisado ponto a ponto, sem perguntas em aberto. Pronto para virar spec. |
| **Adiado** | Fora desta versão. |
| **Removido** | Decidido que não faz parte do MQD. |

Todos começam como **Rascunho**.

## Entrada e régua

### <a id="uc01"></a>UC01 — Receber eventos da biblioteca de captura
- **Status:** Rascunho
- **Ator:** Biblioteca de captura
- **Objetivo:** entregar ao Validador MQD, sem atrasar a chamada, as respostas `GET` 2XX com corpo e os resumos de paginação.
- **Fluxo principal:**
  1. A biblioteca envia, em segundo plano, um lote de eventos ao ingestor do Validador MQD (HTTP, JSON gzip).
  2. O ingestor autentica e confere o envelope de cada evento.
  3. Grava no Kafka e responde 202, com os eventos aceitos e os recusados.
  4. O worker de validação lê o log em lote.
- **Fluxo alternativo — evento repetido:** o `eventId` já foi processado, e o evento é descartado e contado ([RN13](../regras-de-negocio.md#rn13)).
- **Fluxo alternativo — sobrecarga:** o ingestor responde 429 ou 503 com `Retry-After`, e a biblioteca tenta de novo.
- **Exceções:**
  - envelope sem campo obrigatório: o evento é recusado com o motivo ([RN11](../regras-de-negocio.md#rn11));
  - produtor sem credencial: 401;
  - corpo fora do schema Open Finance: **nunca** é recusado.
- **Pós-condição:** o evento fica no log até a retenção, pronto para releitura.
- **Regras:** [RN10](../regras-de-negocio.md#rn10) a [RN17](../regras-de-negocio.md#rn17).
- **Observação:** o contrato está **pendente de alinhamento com o Coletor** ([contrato de entrada](../contrato-de-entrada.md)).

### <a id="uc02"></a>UC02 — Gerar e ativar a régua
- **Status:** Rascunho
- **Ator:** Operador
- **Objetivo:** passar a validar com uma versão nova das specs oficiais.
- **Fluxo principal:**
  1. O operador atualiza o commit fixado das specs.
  2. O MQD gera os schemas, com hash e avisos.
  3. A tela compara com a régua ativa: endpoints novos, removidos e alterados, e quantidade de regras.
  4. O operador ativa.
- **Fluxo alternativo — validar antes de ativar:** o operador reprocessa um período curto com a régua nova, sem ativar, e compara os IC ([UC11](#uc11)).
- **Exceções:** um aviso fora da lista aceita bloqueia a ativação ([RN04](../regras-de-negocio.md#rn04)).
- **Pós-condição:** os resultados novos gravam o novo hash; os antigos ficam como estão ([RN08](../regras-de-negocio.md#rn08)).
- **Regras:** [RN01](../regras-de-negocio.md#rn01) a [RN09](../regras-de-negocio.md#rn09).
- **Exemplo:** sai a versão 2.5.1 da API de contas. Tiago atualiza o commit, vê que `transactions` ganhou um campo obrigatório e ativa na segunda-feira.

## Validação

### <a id="uc03"></a>UC03 — Validar resposta
- **Status:** Rascunho
- **Ator:** Sistema
- **Objetivo:** dizer se uma resposta segue a régua e onde ela erra.
- **Fluxo principal:**
  1. O validador escolhe o schema pelo template e pela versão.
  2. Decide a amostragem.
  3. Valida o corpo.
  4. Aplica as regras de cabeçalho e de janela de datas.
  5. Agrupa os erros por campo e tipo.
  6. Mascara.
  7. Grava o resultado, os erros e, dentro do limite, a amostra.
- **Fluxo alternativo — não validada:** `no_schema`, `not_json`, `sampled_out`, `body_too_large` ou `validator_error`. Entra só na cobertura ([RN26](../regras-de-negocio.md#rn26)).
- **Pós-condição:** os indicadores da hora incluem a resposta.
- **Regras:** [RN20](../regras-de-negocio.md#rn20) a [RN32](../regras-de-negocio.md#rn32), [RN40](../regras-de-negocio.md#rn40) a [RN43](../regras-de-negocio.md#rn43).
- **Exemplo:** o Banco Beta devolve 37 transações com `amount` `"1500.5"`. O resultado é `invalid`, com 1 erro `pattern` em `data.transactionAmount.amount` e 37 ocorrências.

### <a id="uc04"></a>UC04 — Avaliar regras entre páginas
- **Status:** Rascunho
- **Ator:** Sistema
- **Objetivo:** achar erros que só aparecem olhando todas as páginas da consulta.
- **Fluxo principal:**
  1. Chega `paginacao.concluida`.
  2. O MQD totaliza os registros entregues e compara com `meta.totalRecords`.
  3. Procura `transactionId` repetido entre páginas.
  4. Grava os erros no `trace_id` da primeira página.
- **Exceções:** paginação abortada não chega ao MQD ([RN37](../regras-de-negocio.md#rn37)).
- **Regras:** [RN35](../regras-de-negocio.md#rn35) a [RN37](../regras-de-negocio.md#rn37).

## Indicadores e alertas

### <a id="uc05"></a>UC05 — Acompanhar a prévia do IQD
- **Status:** Rascunho
- **Ator:** Conformidade
- **Objetivo:** saber, no meio do mês, se o IQD da instituição vai ficar acima de 0,95.
- **Fluxo principal:**
  1. Abre a prévia do mês.
  2. Vê o IQD estimado e, por família, o IC, o IR, o FC, a participação no tráfego e a classificação.
  3. Abre a família que mais pesa na queda.
- **Fluxo alternativo — IR ou FC não informados:** a prévia mostra o valor 1 com aviso ([RN53](../regras-de-negocio.md#rn53)).
- **Regras:** [RN50](../regras-de-negocio.md#rn50) a [RN54](../regras-de-negocio.md#rn54), [RN73](../regras-de-negocio.md#rn73).
- **Exemplo:** no dia 12, Sílvia vê cartões com IC de 0,93, por causa de um erro em `bills` desde o dia 3, e prevê o IQF da família em 0,94.

### <a id="uc06"></a>UC06 — Acompanhar conformidade por endpoint e instituição
- **Status:** Rascunho
- **Ator:** Analista
- **Objetivo:** ver onde a qualidade piorou.
- **Fluxo principal:**
  1. Escolhe período, papel, família e origem. O período é qualquer janela de até 90 dias, com início e fim em data e hora (a de 5 minutos serve para ver só a massa de teste que acabou de chegar), ou o mês inteiro (spec 013).
  2. Vê IC, cobertura e conformidade ampliada por minuto, por hora ou por dia, e a nota de cada transmissora no período.
  3. Vê o mapa de endpoint × instituição e a lista de campos com erro.
  4. Vê os erros novos e os resolvidos.
- **Regras:** [RN50](../regras-de-negocio.md#rn50) a [RN52](../regras-de-negocio.md#rn52), [RN55](../regras-de-negocio.md#rn55) a [RN62](../regras-de-negocio.md#rn62).

### <a id="uc07"></a>UC07 — Tratar alerta
- **Status:** Rascunho
- **Ator:** Engenheiro
- **Objetivo:** corrigir a não conformidade antes do retorno oficial.
- **Fluxo principal:**
  1. Recebe o alerta com a evidência, no canal do nível: painel (informativo), chat do time (amarelo) ou ferramenta de incidentes (vermelho).
  2. Reconhece.
  3. Abre a investigação.
  4. Corrige a API.
  5. O alerta é encerrado sozinho depois de 2 janelas normais.
- **Regras:** [RN65](../regras-de-negocio.md#rn65) a [RN69](../regras-de-negocio.md#rn69).
- **Exemplo:** às 14h, um deploy faz `transactionDateTime` sair sem milissegundos. Às 14h05, Renato recebe no chat do time o alerta A2, amarelo, com cinco `x-fapi-interaction-id`, e corrige no mesmo dia.

### <a id="uc14"></a>UC14 — Acompanhar a saúde do Validador MQD e do cliente oficial
- **Status:** Rascunho
- **Ator:** Operador
- **Objetivo:** garantir que a prévia é confiável e que o FC não cai.
- **Fluxo principal:** vê o atraso da ingestão, o lag do log, os eventos descartados, a cobertura, a régua ativa e os dias com relatório do cliente oficial no mês, lidos das métricas dele (Prometheus) quando disponíveis.
- **Regras:** [RN56](../regras-de-negocio.md#rn56), [RN65](../regras-de-negocio.md#rn65) (A5), [RN73](../regras-de-negocio.md#rn73).

## Investigação

### <a id="uc08"></a>UC08 — Investigar erro
- **Status:** Rascunho
- **Ator:** Analista ou Engenheiro
- **Objetivo:** chegar da queda do indicador ao payload que causou o erro.
- **Fluxo principal:**
  1. Parte de um campo com erro, de um alerta ou de um `x-fapi-interaction-id`.
  2. Vê o esperado, o valor mascarado, o caminho real, a primeira e a última vez e as instituições afetadas. Com um período escolhido, as respostas, a primeira e a última vez, as afetadas e os exemplos contam só o período; sem ocorrência nele, o erro não aparece (spec 013).
  3. Abre a resposta, com o payload mascarado e o trecho inválido destacado.
- **Fluxo alternativo — amostra expirada ou não guardada:** mostra os erros sem o payload e avisa ([RN43](../regras-de-negocio.md#rn43), [RN44](../regras-de-negocio.md#rn44)).
- **Regras:** [RN25](../regras-de-negocio.md#rn25), [RN29](../regras-de-negocio.md#rn29), [RN42](../regras-de-negocio.md#rn42), [RN62](../regras-de-negocio.md#rn62).

### <a id="uc13"></a>UC13 — Exportar evidência
- **Status:** Rascunho
- **Ator:** Conformidade
- **Objetivo:** juntar a evidência para o relatório de desconformidade ou o plano de adequação.
- **Fluxo principal:** escolhe família e período e exporta a série do IC, os erros, a primeira evidência, a data da correção e os tickets ligados.
- **Regras:** [RN74](../regras-de-negocio.md#rn74).

## Retorno oficial

### <a id="uc09"></a>UC09 — Registrar retorno oficial
- **Status:** Rascunho
- **Ator:** Conformidade
- **Objetivo:** trazer para o MQD os tickets semanais e o IQD mensal.
- **Fluxo principal:**
  1. Envia o arquivo do retorno.
  2. O MQD guarda o arquivo como veio.
  3. Liga cada ticket ao erro interno equivalente.
  4. Recalcula o IR da prévia.
- **Exceções:** arquivo em formato desconhecido é recusado sem gravar nada.
- **Regras:** [RN70](../regras-de-negocio.md#rn70), [RN71](../regras-de-negocio.md#rn71).
- **Observação:** o formato depende de [PA02](../perguntas.md#pa02).

### <a id="uc10"></a>UC10 — Conciliar prévia e oficial
- **Status:** Rascunho
- **Ator:** Conformidade
- **Objetivo:** medir quanto a prévia acertou e calibrar a régua.
- **Fluxo principal:**
  1. Com o IQD do mês registrado, o MQD compara IC, IQF e IQD por família.
  2. Grava a diferença.
  3. Abre item de calibragem acima de 1 ponto percentual e item de investigação para ticket sem erro interno.
- **Regras:** [RN72](../regras-de-negocio.md#rn72).
- **Exemplo:** o IC oficial de contas em outubro foi 0,962 e o da prévia foi 0,968. A diferença de 0,6 ponto fica dentro da tolerância.

## Operação

### <a id="uc11"></a>UC11 — Reprocessar período
- **Status:** Rascunho
- **Ator:** Operador
- **Objetivo:** recalcular um período com outra régua.
- **Fluxo principal:**
  1. Escolhe o período, dentro da retenção do log, e a régua.
  2. Acompanha o progresso.
  3. Compara os indicadores antes e depois.
- **Exceções:** período fora da retenção do log é recusado ([RN76](../regras-de-negocio.md#rn76)).
- **Regras:** [RN76](../regras-de-negocio.md#rn76), [RN77](../regras-de-negocio.md#rn77).

### <a id="uc12"></a>UC12 — Configurar
- **Status:** Rascunho
- **Ator:** Operador
- **Objetivo:** ajustar limiares, amostragem, máscara, retenção e gatilhos.
- **Exceções:** um valor abaixo do oficial, ou a tentativa de tirar `companyCnpj` da máscara, é recusado ([RN81](../regras-de-negocio.md#rn81)).
- **Regras:** [RN28](../regras-de-negocio.md#rn28), [RN40](../regras-de-negocio.md#rn40), [RN55](../regras-de-negocio.md#rn55), [RN80](../regras-de-negocio.md#rn80), [RN81](../regras-de-negocio.md#rn81).
