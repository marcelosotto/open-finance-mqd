# Research: Indicadores e alertas

## R1. Indicadores lidos de `validacoes FINAL`
**Decisão:** as contagens (recebidas, validadas, inválidas por schema, inválidas por qualquer origem, não validadas) saem de uma consulta agrupada sobre `validacoes FINAL`, por hora ou dia e pelo corte pedido.
**Por quê:** a linha da primeira página é regravada pelas regras entre páginas (spec 004), e o worker pode regravar um lote depois de falha. Uma visão materializada por insert contaria essas linhas em dobro. A visão `qualidade_1h` do modelo de dados fica para quando o teste de carga mostrar que a consulta não basta ([PA07](../../docs/01-requisitos/perguntas.md#pa07)).

## R2. Recorte da prévia
**Decisão:** papel `SERVER`, `source` `trafego`, `environment` igual a `Mqd:Indicadores:AmbienteDaPrevia` (padrão `producao`) e `no_escopo_oficial = 1` ([RN15](../../docs/01-requisitos/regras-de-negocio.md#rn15), [RN50](../../docs/01-requisitos/regras-de-negocio.md#rn50)). No ambiente local, o compose aponta o recorte para o ambiente que o Coletor envia.

## R3. Instituição na chave do alerta
**Decisão:** nos gatilhos do papel `SERVER` (A1, A2, A3 e A5), a instituição é a própria, e a contraparte fica vazia: o IC é do endpoint, não de cada receptora ([RN65](../../docs/01-requisitos/regras-de-negocio.md#rn65)). No A4, é a transmissora contraparte. O alvo é o endpoint (A1, A2), a família (A3), a transmissora (A4) ou a condição do A5 (`cliente-oficial`, `cobertura`, `atraso`).

## R4. Condição normal de cada gatilho
- **A1 e A4:** janela com amostra suficiente e IC no amarelo ou acima. Janela sem amostra suficiente não conta como normal nem como disparo ([RN56](../../docs/01-requisitos/regras-de-negocio.md#rn56)).
- **A2:** dispara quando um erro de schema do `SERVER` fica novo ou reaberto; fica normal quando todos os erros de schema do endpoint estão resolvidos. Assim o alerta não se encerra sozinho enquanto o erro continua.
- **A3:** IQF do mês no limiar ou acima.
- **A5:** sem dia fechado sem relatório; cobertura da última hora em 80% ou acima; atraso da ingestão em 15 minutos ou menos.

## R5. FC pelos dias fechados
**Decisão:** o FC é dias com relatório ÷ dias fechados do mês (até ontem), lidos do Prometheus do cliente oficial por duas consultas configuráveis: uma série diária de relatórios enviados (`query_range` com passo de 1 dia) e a disponibilidade. Sem Prometheus configurado ou sem resposta, "FC não informado". No dia 1, sem dia fechado, o FC é 1. Um dia fechado sem relatório abre A5 amarelo; mais de 3, vermelho com cópia para conformidade e risco na prévia; disponibilidade abaixo de 90% também marca risco ([RN73](../../docs/01-requisitos/regras-de-negocio.md#rn73)).
**Por quê:** o glossário define FC como relatórios enviados ÷ esperados, um por dia; o dia corrente ainda não fechou.

## R6. Estado no MongoDB com um aberto por chave
**Decisão:** coleções `erros_qualidade`, `alertas` e `historico` no banco `mqd`. Em `alertas`, um índice único parcial em `chaveAberta`, preenchida só enquanto o alerta está aberto ou reconhecido: um segundo avaliador que tente abrir a mesma chave recebe a violação, relê e atualiza ([RN66](../../docs/01-requisitos/regras-de-negocio.md#rn66)). A versão do alerta é o `ETag`, e toda escrita confere a versão lida.

## R7. Destinos
**Decisão:** painel é a API. Chat do time, ferramenta de incidentes e conformidade são webhooks (`Mqd:Alertas:Webhooks:{Chat,Incidentes,Conformidade}`) que recebem o alerta em JSON ao abrir e ao subir de nível. Sem URL, o destino fica registrado no alerta e no log. Conformidade recebe cópia nos vermelhos com impacto regulatório: A3 e o A5 do cliente oficial ([RN69](../../docs/01-requisitos/regras-de-negocio.md#rn69)).

## R8. Ciclo do erro
**Decisão:** o avaliador de 5 minutos lê, de `erros_validacao`, a primeira e a última vez e a primeira evidência de cada erro ([RN62](../../docs/01-requisitos/regras-de-negocio.md#rn62)) e aplica [RN61](../../docs/01-requisitos/regras-de-negocio.md#rn61) sobre o estado guardado: novo nas primeiras 24 horas; ativo depois; resolvido sem ocorrência há 24 horas e com ao menos 30 validadas do endpoint desde a última; reaberto quando aparece depois de resolvido, até se resolver de novo.
