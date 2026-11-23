# Riscos

| ID | Risco | Efeito | Resposta |
|---|---|---|---|
| R01 | A régua interna difere da régua central, que não é pública | A prévia erra para mais ou para menos | Conciliação mensal com meta de 1 ponto, itens de calibragem e corpus de paridade ([ADR-002](../05-adr/ADR-002-regua-das-specs-por-commit.md)) |
| R02 | A norma muda (Manual de Monitoramento v3.0 citado, mas não verificado) | Regra de IQD ou de reporte desatualizada | Conferir [F13](../00-visao-geral/referencias.md#f13) antes de aprovar; revisar as RNs a cada versão do manual e do cliente oficial ([RN09](../01-requisitos/regras-de-negocio.md#rn09)) |
| R03 | Interpretação errada de uma regra oficial | Prévia ou alerta falsos | Revisão humana antes de aprovar cada UC; dúvidas em [perguntas](../01-requisitos/perguntas.md) |
| R04 | O middleware da biblioteca de captura não chega a todas as APIs que respondem (`SERVER`) | Prévia do IQD incompleta, sem parte das famílias | Cobertura por família no painel; o middleware entra em cada API antes de a família entrar na prévia ([contrato de entrada](../01-requisitos/contrato-de-entrada.md)) |
| R05 | Dado pessoal vaza pelo MQD | Incidente de LGPD | Máscara antes de gravar, log com retenção curta, teste de varredura ([ADR-006](../05-adr/ADR-006-mascaramento-antes-de-gravar.md)) |
| R06 | O volume supera o custo de validar 100% | Atraso no indicador ou custo alto | Escala por partição; amostragem determinística configurável ([ADR-008](../05-adr/ADR-008-amostragem-deterministica.md)) |
| R07 | Excesso de alertas | O time passa a ignorar | Cobertura mínima, um alerta por chave, encerramento automático, A4 só no painel |
| R08 | O retorno oficial chega em formato que muda | O importador quebra | Arquivo original guardado; importador por versão de formato ([PA02](../01-requisitos/perguntas.md#pa02)) |
| R09 | O Validador MQD é confundido com o reporte oficial | Alguém deixa de cuidar do cliente oficial | [PR01](../00-visao-geral/premissas.md#pr01); saúde do cliente oficial e FC no painel ([RN73](../01-requisitos/regras-de-negocio.md#rn73)) |
| R10 | Cluster Kafka compartilhado pela plataforma | Um módulo lê o corpo bruto de outro, ou esgota o cluster e atrasa os demais | Tópicos por módulo, ACL só para o ingestor e os consumidores do MQD, retenção e cota por módulo, lag como alerta ([ADR-003](../05-adr/ADR-003-ingestao.md), [PA05](../01-requisitos/perguntas.md#pa05)) |
| R11 | Divergência de bibliotecas de JSON Schema (.NET × Go) | Veredito diferente em casos de borda | Corpus de paridade no CI ([RNF05](../01-requisitos/requisitos.md#rnf05)) |
| R12 | O descarte oficial de erros por texto (`"if"` na descrição) pega mais do que os condicionais | O IC interno fica abaixo do oficial | Reproduzir o mesmo critério e medir no corpus ([RN21](../01-requisitos/regras-de-negocio.md#rn21)) |
| R13 | Acesso de operação do fornecedor do ClickHouse (BYOC) | O fornecedor alcança dados mascarados de resultados e amostras | Dados, discos e rede na conta da instituição; fornecedor só no plano de controle; revisão do jurídico junto com a retenção ([ADR-004](../05-adr/ADR-004-clickhouse-e-estado.md), [PA04](../01-requisitos/perguntas.md#pa04)) |
| R14 | Busca por pseudônimo ou corpo bruto usados fora da finalidade | Exposição de dado do cliente | Só o BFF chama; corpo bruto só para `engenharia`, com justificativa, desligado até o jurídico; toda busca e todo acesso no histórico ([RN46](../01-requisitos/regras-de-negocio.md#rn46), [RN84](../01-requisitos/regras-de-negocio.md#rn84), [ADR-009](../05-adr/ADR-009-api-para-o-back-office.md)) |
