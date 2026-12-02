# Feature Specification: Indicadores e alertas

**Feature Branch**: `006-indicadores-e-alertas` (o trabalho segue na branch atual do checkout)

**Created**: 2026-12-02

**Status**: Implementada em 2026-12-02

**Input**: User description: "Indicadores e alertas: IC, cobertura, prévia do IQD, ciclo de vida dos erros, gatilhos A1 a A5 em dois ritmos, níveis informativo, amarelo e vermelho e saúde do cliente oficial por Prometheus. Usar docs/ e os .feature conformidade e alertas. Nome curto: indicadores-e-alertas"

**Origem em `docs/`**: [UC05](../../docs/01-requisitos/casos-de-uso/README.md#uc05), [UC06](../../docs/01-requisitos/casos-de-uso/README.md#uc06), [UC07](../../docs/01-requisitos/casos-de-uso/README.md#uc07), [UC14](../../docs/01-requisitos/casos-de-uso/README.md#uc14), [RN15](../../docs/01-requisitos/regras-de-negocio.md#rn15), [RN50](../../docs/01-requisitos/regras-de-negocio.md#rn50) a [RN57](../../docs/01-requisitos/regras-de-negocio.md#rn57), [RN60](../../docs/01-requisitos/regras-de-negocio.md#rn60) a [RN62](../../docs/01-requisitos/regras-de-negocio.md#rn62), [RN65](../../docs/01-requisitos/regras-de-negocio.md#rn65) a [RN69](../../docs/01-requisitos/regras-de-negocio.md#rn69), [RN73](../../docs/01-requisitos/regras-de-negocio.md#rn73), [RNF03](../../docs/01-requisitos/requisitos.md#rnf03), [ADR-004](../../docs/05-adr/ADR-004-clickhouse-e-estado.md), [sequência 04](../../docs/03-design/sequencia/04-alerta.md), o contrato [openapi/validador-mqd.yaml](../../openapi/validador-mqd.yaml), cenários de [conformidade.feature](../../docs/01-requisitos/gherkin/conformidade.feature), [alertas.feature](../../docs/01-requisitos/gherkin/alertas.feature) e o de escopo oficial de [regua.feature](../../docs/01-requisitos/gherkin/regua.feature).

## Clarifications

### Session 2026-12-02

- O usuário aprovou fazer a 005 e a 006 em seguida. As escolhas que as RNs deixam abertas estão no [research](research.md), como proposta do produto: o nome do ambiente de produção (configurável), o FC pelos dias fechados do mês, a condição de normalidade do A2 e os destinos de chat e incidentes por webhook.
- IR vem dos tickets, que são da spec 009: até lá, a prévia usa IR 1 com o aviso "IR não informado" ([RN53](../../docs/01-requisitos/regras-de-negocio.md#rn53)).
- O cenário "Reprocessar não gera alerta" ([RN77](../../docs/01-requisitos/regras-de-negocio.md#rn77)) fica para a spec 008, que cria o reprocessamento.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - IC, cobertura e conformidade ampliada (Priority: P1)

Como analista, quero o IC, a cobertura e a conformidade ampliada por hora ou dia, por papel, contraparte, família e endpoint, com o semáforo e a marca de amostra insuficiente ([UC06](../../docs/01-requisitos/casos-de-uso/README.md#uc06), [RN50](../../docs/01-requisitos/regras-de-negocio.md#rn50) a [RN52](../../docs/01-requisitos/regras-de-negocio.md#rn52), [RN55](../../docs/01-requisitos/regras-de-negocio.md#rn55), [RN56](../../docs/01-requisitos/regras-de-negocio.md#rn56)).

**Acceptance Scenarios**:

1. **Given** 1000 respostas validadas de contas no papel `SERVER`, 30 com erro de schema e 20 só com erro de cabeçalho, **Then** o IC é 0,970.
2. **Given** 1000 recebidas, 900 validadas, 100 `sampled_out` e 9 inválidas por schema, **Then** o IC é 0,990 e a cobertura, 90%.
3. **Given** uma hora com 12 validadas e nenhuma inválida, **Then** o semáforo mostra amostra insuficiente.

### User Story 2 - Prévia do IQD (Priority: P1)

Como responsável por conformidade, quero a prévia do IQD do mês, por família, com as fórmulas oficiais, só com o papel `SERVER`, `source` `trafego` no ambiente de produção e os endpoints do escopo oficial ([UC05](../../docs/01-requisitos/casos-de-uso/README.md#uc05), [RN15](../../docs/01-requisitos/regras-de-negocio.md#rn15), [RN53](../../docs/01-requisitos/regras-de-negocio.md#rn53), [RN54](../../docs/01-requisitos/regras-de-negocio.md#rn54), [RN57](../../docs/01-requisitos/regras-de-negocio.md#rn57)).

**Acceptance Scenarios**:

1. **Given** contas com IC 0,980, IR 1, FC 1 e IA 0,60, e cartões com IC 0,900, IR 0,50, FC 1 e IA 0,40, **Then** o IQF de contas é 0,985, o de cartões 0,800, o IQD 0,911 e a classificação "NÃO CONFORME".
2. **Given** nenhum ticket no mês, **Then** a prévia usa IR 1 e mostra "IR não informado".
3. **Given** 500 respostas com erro do Banco Beta no papel `CLIENT`, **Then** a prévia da instituição não muda, e o IC do Banco Beta no papel `CLIENT` cai.
4. **Given** um endpoint fora da tabela oficial, **Then** a resposta é marcada fora do escopo e não entra na prévia.

### User Story 3 - Ciclo de vida do erro (Priority: P1)

Como analista, quero ver se um erro é novo, ativo, resolvido ou reaberto, sem que a falta de tráfego o dê como resolvido ([RN60](../../docs/01-requisitos/regras-de-negocio.md#rn60) a [RN62](../../docs/01-requisitos/regras-de-negocio.md#rn62)).

**Acceptance Scenarios**:

1. **Given** um erro ativo em `bills` do Banco Gama sem resposta de `bills` nas últimas 24 horas, **Then** o erro continua ativo.
2. **Given** um erro sem ocorrência há 24 horas, com 200 respostas validadas do endpoint, **Then** ele está resolvido; **When** aparece de novo, **Then** está reaberto.

### User Story 4 - Alertas em dois ritmos (Priority: P1)

Como engenheiro, quero ser avisado no canal do nível, com a evidência pronta, de A2 e A5 em minutos e de A1, A3 e A4 em até 1 hora, com um alerta aberto por gatilho × papel × instituição × alvo, que se encerra sozinho depois de 2 janelas normais ([UC07](../../docs/01-requisitos/casos-de-uso/README.md#uc07), [RN65](../../docs/01-requisitos/regras-de-negocio.md#rn65) a [RN69](../../docs/01-requisitos/regras-de-negocio.md#rn69)).

**Acceptance Scenarios**:

1. **Given** `transactionDateTime` sem milissegundos no papel `SERVER`, **When** a avaliação de 5 minutos encontra o erro pela primeira vez, **Then** abre A2 amarelo, para o painel e o chat do time, com campo, tipo `pattern`, esperado e até 5 `x-fapi-interaction-id`.
2. **Given** `bills` com IC 0,93 na última hora e 400 validadas, **Then** abre A1 amarelo.
3. **Given** a prévia do IQF de `credit-cards-accounts` em 0,80 no mês, **Then** abre A3 vermelho, na ferramenta de incidentes, com cópia para conformidade.
4. **Given** o Banco Beta com IC 0,90 na última hora no papel `CLIENT`, **Then** abre A4 informativo, que não vai ao chat nem à ferramenta de incidentes.
5. **Given** um A1 aberto para `bills`, **When** a condição se repete, **Then** o mesmo alerta é atualizado.
6. **Given** um A1 reconhecido, **When** o IC fica acima do amarelo por 2 horas seguidas, **Then** o alerta é encerrado e fica no histórico.
7. **Given** 4 dias do mês sem relatório do cliente oficial, **Then** abre A5 vermelho, com cópia para conformidade, e a prévia marca risco de desconformidade.
8. **Given** as métricas do cliente oficial indisponíveis, **Then** a prévia mostra "FC não informado", e nenhum A5 abre por falta de reporte.

### User Story 5 - Saúde e API para o back-office (Priority: P2)

Como operador, quero a cobertura, o atraso da ingestão, o lag do log e a saúde do cliente oficial ([UC14](../../docs/01-requisitos/casos-de-uso/README.md#uc14)); e, como BFF, as rotas de indicadores, instituições, erros com estado e alertas com reconhecimento do contrato.

**Acceptance Scenarios**:

1. **Given** um alerta aberto, **When** o BFF reconhece com `If-Match` igual à versão, **Then** o alerta fica reconhecido, com o histórico de quem, quando e por quê; sem `If-Match`, 428; com versão velha, 412; já reconhecido, 409.
2. **Given** tráfego validado, **Then** `GET /api/v1/indicadores/saude` traz a cobertura da última hora, o atraso da ingestão e o lag do log.

### Edge Cases

- Janela sem resposta validada: IC, cobertura e conformidade nulos, semáforo cinza.
- Amostra insuficiente nunca fica verde e não dispara A1 nem A4.
- Família sem validada no mês fica fora do IQD; mês sem nada dá IQD nulo.
- A3 nunca fica abaixo de vermelho, mesmo configurado; o amarelo do semáforo nunca fica abaixo de 95%.
- Sem MongoDB configurado, o estado fica na memória da instância (só para uma instância e testes).
- Um destino (chat, incidentes) que falha não impede o alerta de abrir: a falha vai ao log.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: O MQD MUST calcular, por janela, recebidas, validadas, inválidas por schema, inválidas por qualquer origem e não validadas, e delas o IC, a cobertura e a conformidade ampliada ([RN50](../../docs/01-requisitos/regras-de-negocio.md#rn50) a [RN52](../../docs/01-requisitos/regras-de-negocio.md#rn52)).
- **FR-002**: O semáforo MUST seguir os limiares configuráveis de [RN55](../../docs/01-requisitos/regras-de-negocio.md#rn55), com o amarelo nunca abaixo de 95%, e a amostra insuficiente de [RN56](../../docs/01-requisitos/regras-de-negocio.md#rn56) MUST impedir o verde.
- **FR-003**: A prévia do IQD MUST usar as fórmulas de [RN53](../../docs/01-requisitos/regras-de-negocio.md#rn53) e a classificação de [RN54](../../docs/01-requisitos/regras-de-negocio.md#rn54), só com o recorte de [RN15](../../docs/01-requisitos/regras-de-negocio.md#rn15) e os endpoints do escopo oficial; IR e FC sem dado valem 1, com aviso.
- **FR-004**: O papel `CLIENT` MUST ter os mesmos indicadores por transmissora contraparte e nunca entrar na prévia ([RN57](../../docs/01-requisitos/regras-de-negocio.md#rn57)).
- **FR-005**: O avaliador MUST manter o estado de cada erro de qualidade ([RN60](../../docs/01-requisitos/regras-de-negocio.md#rn60)) pelas regras de [RN61](../../docs/01-requisitos/regras-de-negocio.md#rn61), com a primeira e a última vez e a primeira evidência ([RN62](../../docs/01-requisitos/regras-de-negocio.md#rn62)).
- **FR-006**: O avaliador MUST avaliar A2 e A5 a cada 5 minutos e A1, A3 e A4 a cada hora, ambos configuráveis ([RN65](../../docs/01-requisitos/regras-de-negocio.md#rn65)).
- **FR-007**: MUST haver no máximo um alerta aberto ou reconhecido por gatilho × papel × instituição × alvo; um disparo repetido só o atualiza ([RN66](../../docs/01-requisitos/regras-de-negocio.md#rn66)).
- **FR-008**: O alerta MUST ir de aberto a reconhecido a encerrado, encerrar sozinho depois de 2 janelas normais e guardar toda mudança no histórico ([RN67](../../docs/01-requisitos/regras-de-negocio.md#rn67)).
- **FR-009**: O alerta MUST levar a evidência de [RN68](../../docs/01-requisitos/regras-de-negocio.md#rn68) e ir aos destinos do nível de [RN69](../../docs/01-requisitos/regras-de-negocio.md#rn69).
- **FR-010**: O MQD MUST ler a saúde do cliente oficial pelo Prometheus, quando configurado, e estimar o FC ([RN73](../../docs/01-requisitos/regras-de-negocio.md#rn73)); sem as métricas, o FC fica "não informado".
- **FR-011**: A API MUST entregar `GET /api/v1/indicadores/previa-iqd`, `/indicadores/conformidade`, `/indicadores/saude`, `/instituicoes`, `/erros` com o estado, `/alertas` e `POST /alertas/{alertaId}/reconhecimento`, como no contrato.
- **FR-012**: Os cenários de conformidade.feature, alertas.feature (menos o de reprocessamento) e o de escopo oficial de regua.feature MUST rodar como testes de aceitação.

### Key Entities

- **Contagem da janela**: recebidas, validadas, inválidas por schema e por qualquer origem, não validadas.
- **Prévia do IQD**: por família, IC, IR, FC, IQF, IA e classificação, com os avisos.
- **Erro de qualidade**: chave, estado, primeira e última vez, primeira evidência.
- **Alerta**: gatilho, nível, estado, chave, evidência, destinos, janelas normais, versão.
- **Histórico**: quem mudou o quê, quando e por quê.

## Success Criteria *(mandatory)*

- **SC-001**: Todos os cenários de conformidade.feature e alertas.feature passam, menos o de reprocessamento, adiado à spec 008.
- **SC-002**: A prévia reproduz o exemplo de [conformidade.feature](../../docs/01-requisitos/gherkin/conformidade.feature) com 3 casas.
- **SC-003**: Um defeito de schema ligado no Simulador abre um A2 visível na API em até 10 minutos no ambiente local.
- **SC-004**: Nunca há dois alertas abertos com a mesma chave, mesmo com duas instâncias do avaliador.

## Assumptions

- Os indicadores são lidos de `validacoes FINAL`, agrupados na consulta. As visões materializadas por hora do [modelo de dados](../../docs/04-dados/modelo-de-dados.md) ficam para quando o teste de carga pedir ([PA07](../../docs/01-requisitos/perguntas.md#pa07)): a linha regravada pelas regras entre páginas e o evento repetido contariam em dobro numa visão por insert.
- O estado (erros, alertas e histórico) fica no MongoDB ([ADR-004](../../docs/05-adr/ADR-004-clickhouse-e-estado.md)). No ambiente do back-office, o MongoDB do Coletor, com o banco `mqd`.
- Chat do time, ferramenta de incidentes e conformidade são webhooks configuráveis, porque [PA12](../../docs/01-requisitos/perguntas.md#pa12) ainda não diz quais existem. Sem webhook, o destino fica registrado no alerta e no log.
- A configuração dos limiares é por arquivo e variável de ambiente; a configuração pela API com histórico é da spec 007.
