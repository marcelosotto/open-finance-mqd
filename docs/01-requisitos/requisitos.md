# Requisitos

Documentos relacionados: [Regras de negócio](regras-de-negocio.md) · [Casos de uso](casos-de-uso/README.md) · [Cenários Gherkin](gherkin/) · [Glossário](glossario.md)

## Funcionais
| ID | Descrição | Caso de uso |
|---|---|---|
| <a id="rf01"></a>RF01 | O Validador MQD recebe da biblioteca de captura as respostas `GET` 2XX e os resumos de paginação, pelo seu ingestor próprio, sem expor o broker | [UC01](casos-de-uso/README.md#uc01) |
| <a id="rf02"></a>RF02 | O operador gera a régua a partir das specs fixadas, compara com a ativa e ativa a nova | [UC02](casos-de-uso/README.md#uc02) |
| <a id="rf03"></a>RF03 | Toda resposta `GET` 2XX de endpoint conhecido é validada com a régua do MQD oficial, nos dois papéis (`SERVER` e `CLIENT`) | [UC03](casos-de-uso/README.md#uc03) |
| <a id="rf04"></a>RF04 | O Validador MQD aplica as regras de cabeçalho e de janela de datas, separadas da régua | [UC03](casos-de-uso/README.md#uc03) |
| <a id="rf05"></a>RF05 | O Validador MQD aplica as regras entre páginas ao fim de cada paginação | [UC04](casos-de-uso/README.md#uc04) |
| <a id="rf06"></a>RF06 | Os dados pessoais são mascarados antes de gravar; as amostras são limitadas por erro e hora | [UC03](casos-de-uso/README.md#uc03) |
| <a id="rf07"></a>RF07 | A conformidade mostra a prévia do IQD do mês, com IC, IR, FC e IA por família | [UC05](casos-de-uso/README.md#uc05) |
| <a id="rf08"></a>RF08 | O analista vê IC, cobertura e conformidade ampliada por hora, endpoint, instituição e campo | [UC06](casos-de-uso/README.md#uc06) |
| <a id="rf09"></a>RF09 | O Validador MQD controla o ciclo de vida dos erros (novo, ativo, resolvido, reaberto) | [UC06](casos-de-uso/README.md#uc06) |
| <a id="rf10"></a>RF10 | O Validador MQD abre, atualiza e encerra alertas com evidência, nos níveis informativo, amarelo e vermelho ([RN69](regras-de-negocio.md#rn69)) | [UC07](casos-de-uso/README.md#uc07) |
| <a id="rf11"></a>RF11 | O usuário vai da queda do indicador ao payload mascarado pelo `x-fapi-interaction-id` | [UC08](casos-de-uso/README.md#uc08) |
| <a id="rf12"></a>RF12 | A conformidade registra os tickets e o IQD oficiais e concilia com a prévia | [UC09](casos-de-uso/README.md#uc09), [UC10](casos-de-uso/README.md#uc10) |
| <a id="rf13"></a>RF13 | O operador reprocessa um período com outra régua | [UC11](casos-de-uso/README.md#uc11) |
| <a id="rf14"></a>RF14 | O operador configura limiares, amostragem, máscara, retenção e gatilhos, com histórico | [UC12](casos-de-uso/README.md#uc12) |
| <a id="rf15"></a>RF15 | A conformidade exporta a evidência de uma família e de um período | [UC13](casos-de-uso/README.md#uc13) |
| <a id="rf16"></a>RF16 | O operador acompanha a saúde do Validador MQD e do cliente oficial | [UC14](casos-de-uso/README.md#uc14) |
| <a id="rf17"></a>RF17 | O back-office consulta e configura o Validador MQD por uma API em OpenAPI 3.1, chamada só pelo BFF: busca por pseudônimo, `consentId` e `fapiInteractionId`, corpo mascarado, indicadores, erros, alertas, configuração, régua, retorno oficial e reprocessamento | [ADR-009](../05-adr/ADR-009-api-para-o-back-office.md), [contrato](../../openapi/validador-mqd.yaml) |

## Não funcionais
| ID | Descrição |
|---|---|
| <a id="rnf01"></a>RNF01 | **Vazão:** o ingestor aceita pelo menos 5.000 eventos por segundo por instância, e o worker de validação escala na horizontal por partição. A meta final depende do volume, ainda não levantado ([PA07](perguntas.md#pa07)). O teste de carga (k6) mede o teto. |
| <a id="rnf02"></a>RNF02 | **Sem impacto na chamada:** a biblioteca de captura envia em segundo plano e nunca espera a validação. O ingestor responde em até 50 ms no p99, só gravando no log. |
| <a id="rnf03"></a>RNF03 | **Latência até o indicador:** uma resposta aparece no indicador em até 5 minutos (p95). Os alertas de quebra e de prazo em risco (A2 e A5) saem em minutos, e os de tendência (A1, A3 e A4) em até 1 hora ([PA06](perguntas.md#pa06), [RN65](regras-de-negocio.md#rn65)). |
| <a id="rnf04"></a>RNF04 | **Durabilidade:** depois do 202, nenhum evento se perde. Todo descarte é contado e visível. |
| <a id="rnf05"></a>RNF05 | **Paridade:** o corpus de paridade (respostas válidas e inválidas conhecidas) dá o mesmo veredito e os mesmos campos e tipos de erro no MQD e no cliente oficial fixado ([RN09](regras-de-negocio.md#rn09)). |
| <a id="rnf06"></a>RNF06 | **Repetibilidade:** a mesma resposta com a mesma régua dá o mesmo resultado, inclusive a amostragem ([PR08](../00-visao-geral/premissas.md#pr08)). |
| <a id="rnf07"></a>RNF07 | **Reprocessamento:** um dia de tráfego é reprocessado em até 2 horas. |
| <a id="rnf08"></a>RNF08 | **Privacidade:** nenhum documento puro ou nome de cliente é gravado; o documento só existe como pseudônimo ([RN17](regras-de-negocio.md#rn17)). Um teste percorre todas as saídas, inclusive as respostas da API, menos a do corpo bruto ([RN42](regras-de-negocio.md#rn42)). |
| <a id="rnf09"></a>RNF09 | **Testes:** cobertura de 100% no domínio e de 80% no total, com os cenários Gherkin rodando no CI. |
| <a id="rnf10"></a>RNF10 | **Observabilidade:** logs, métricas e traces em OpenTelemetry, com lag do log, descartes, custo da validação e cobertura. |
| <a id="rnf11"></a>RNF11 | **Execução local:** o Validador MQD roda 100% local com docker compose (ingestor, Redpanda ou Kafka KRaft, workers, API, contêiner ClickHouse, MongoDB e Redis), com o Simulador no papel das outras instituições e chave HMAC falsa e fixa. Os testes de integração usam Testcontainers ([PA05](perguntas.md#pa05)). |
| <a id="rnf12"></a>RNF12 | **Configuração sem deploy:** vale em até 1 minuto ([RN80](regras-de-negocio.md#rn80)). |
| <a id="rnf13"></a>RNF13 | **Custo da validação:** uma página de 1.000 transações é validada em até 150 ms quando válida e em até 400 ms quando inválida (a POC mediu cerca de 100 e 250 ms). |
| <a id="rnf14"></a>RNF14 | **Busca do atendimento:** as consultas por pseudônimo, `consentId` e `fapiInteractionId`, numa janela de até 90 dias, respondem em até 1 s no p95. Medido no teste de carga ([PA07](perguntas.md#pa07)). |
