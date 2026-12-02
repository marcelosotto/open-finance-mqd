# Glossário

Relacionados: [regras de negócio](regras-de-negocio.md) · [modelo de domínio](../03-design/classes/modelo-de-dominio.md)

| Termo | Definição |
|---|---|
| **Validador MQD** | O módulo da plataforma descrito neste repositório (`mqd` no código). Quando o texto diz só "MQD" falando do módulo, é o Validador MQD. |
| **MQD oficial** | O Motor de Qualidade de Dados do Open Finance Brasil: cliente oficial, servidor central, tickets e IQD. |
| **Cliente oficial do MQD** | Software oficial (`mqd-client`) que a instituição roda, valida as respostas e reporta ao servidor central ([F05](../00-visao-geral/referencias.md#f05)). |
| **Servidor central** | Lado da Estrutura de Governança que recebe os relatórios, distribui a configuração e os schemas e gera tickets e IQD. |
| **IQD** | Índice de Qualidade dos Dados: somatório, pela participação no tráfego, dos IQF das famílias. Conforme quando for maior ou igual a 0,95 ([F01](../00-visao-geral/referencias.md#f01)). |
| **IQF** | Índice de qualidade de uma família de API: `(IR × 0,25 + IC × 0,75) × FC`. |
| **IC** | Índice de conformidade: requisições sem erro ÷ total de requisições. |
| **IR** | Índice de resolução: tickets resolvidos no prazo ÷ total de tickets. |
| **FC** | Fator de completude: relatórios enviados ÷ relatórios esperados. |
| **IA** | Participação da família de API no tráfego. |
| **Prévia** | O IQD e os seus componentes, estimados pelo Validador MQD antes do resultado oficial. |
| **Ticket** | Apontamento semanal de qualidade emitido pelo servidor central para a instituição. |
| **Régua** | Conjunto de JSON Schemas gerados das specs oficiais de um commit, com um schema por endpoint × versão. |
| **`schema_hash`** | Identificador curto de um schema da régua; liga cada resultado à régua usada. |
| **Papel (`role`)** | `SERVER`: a instituição como transmissora, entregando os dados. `CLIENT`: a instituição como receptora, consumindo dados de outra. São os valores oficiais do reporte do PCM. |
| **Contraparte** | A outra instituição da chamada. |
| **Origem do tráfego (`source`)** | `trafego`, `coleta` ou `carga`. Só o `SERVER` com `trafego` em produção entra na prévia. |
| **Biblioteca de captura** | Parte do Coletor que mede nos sistemas que chamam e nas APIs que respondem, e envia ao ingestor de cada validador. |
| **Ingestor** | Endpoint próprio do Validador MQD que recebe os lotes e grava no Kafka. |
| **BFF** | Porta única do back-office para as APIs dos módulos. É o único cliente da API do Validador MQD. |
| **Chave de implantação** | Ajuste que só muda com uma nova implantação, fora da configuração do back-office. Liga a gravação de pseudônimos e o acesso ao corpo bruto. |
| **Pseudônimo do cliente** | HMAC do documento (`documentHash`), feito pela biblioteca com a chave da plataforma; a versão da chave vai em `hmacKeyVersion`. |
| **Origem da regra** | `schema` (régua do MQD), `header` (cabeçalho) ou `business` (negócio e paginação). |
| **Tipo de erro** | Nome oficial do erro, igual ao do cliente oficial (`required`, `pattern`, `invalid_type`...). |
| **Palavra-chave** | A palavra-chave do JSON Schema que reprovou. Fica ao lado do tipo de erro. |
| **Caminho normalizado** | Caminho do campo sem índices de array: `data.transactionAmount.amount`. |
| **Ocorrências** | Quantas vezes a mesma regra falhou no mesmo campo dentro de uma resposta. |
| **Resposta validada** | Resposta com resultado `valid` ou `invalid`. |
| **Não validada** | `not_validated`, com o motivo. Conta só na cobertura. |
| **Cobertura** | Respostas validadas ÷ respostas recebidas. |
| **Conformidade ampliada** | Respostas sem erro de nenhuma origem ÷ respostas validadas. |
| **Amostra** | Payload mascarado de uma resposta inválida, guardado para a investigação. |
| **Erro de qualidade** | Papel × contraparte × endpoint × origem × campo × tipo de erro, com ciclo de vida. |
| **Alerta** | Aviso de não conformidade com evidência, nos níveis informativo, amarelo e vermelho e nos estados aberto, reconhecido e encerrado. |
| **Retorno oficial** | Tickets e IQD recebidos da Estrutura de Governança. |
| **Conciliação** | Comparação entre a prévia e o retorno oficial. |
| **Reprocessar** | Reler o log de um período e validar de novo com outra régua. |
| **Evento** | Mensagem do contrato de entrada: `resposta.capturada` ou `paginacao.concluida`, com `eventId` UUID. |
| **`x-fapi-interaction-id`** | Identificador da chamada. É a evidência levada à outra instituição e a chave da investigação (`trace_id`). |
