# Research: Ingestão e gravação

## R1. Onde deduplicar
**Decisão:** no worker, antes de validar. Um pré-passo lê só o `eventId` de cada mensagem (leitor JSON sem montar o documento), consulta o Redis em lote (`evento:{eventId}`), e o processador pula os vistos e os repetidos do próprio lote. Depois da gravação no ClickHouse, os `eventId` são marcados com validade da retenção do log + 1 dia.
**Por quê:** o [ADR-003](../../docs/05-adr/ADR-003-ingestao.md) põe a idempotência no consumidor, porque a entrega é "pelo menos uma vez". Marcar depois de gravar evita perder um evento quando o worker cai no meio do lote.
**Alternativa rejeitada:** deduplicar no ingestor. Ele responderia mais devagar ([RNF02](../../docs/01-requisitos/requisitos.md#rnf02)) e marcaria como visto um evento que o log pode não ter gravado.

## R2. Cota de amostras
**Decisão:** `INCR` em `amostra:{role}:{contraparte}:{endpoint}:{campo}:{tipo}:{hora}` com validade de 2 horas; a amostra entra quando o valor fica até o limite. A mesma técnica, com limite 50, guarda os `x-fapi-interaction-id` por erro e hora (`xfapi:…`).
**Por quê:** é atômica entre instâncias ([ADR-004](../../docs/05-adr/ADR-004-clickhouse-e-estado.md)). Uma reserva feita num lote que depois falha só deixa uma amostra a menos, o que é aceitável.
**Redis fora do ar:** idempotência segue sem deduplicar; a cota nega tudo (falha fechada), porque a amostra é dado pessoal mascarado.

## R3. Log de ingestão pelo log
**Decisão:** o ingestor grava um registro de metadados por evento no tópico `mqd.log-ingestao`, na mesma espera de confirmação dos eventos, e o worker leva os registros em lote à tabela `log_ingestao` (TTL de 30 dias).
**Por quê:** o ingestor não pode depender do ClickHouse ([ADR-003](../../docs/05-adr/ADR-003-ingestao.md), opção c rejeitada). Se o registro não é confirmado, o lote inteiro recebe 503 e é reenviado; a deduplicação cobre o reenvio.

## R4. Taxa por produtor
**Decisão:** balde de fichas por produtor, na instância, com `TimeProvider`: taxa por segundo e rajada configuráveis. O custo do lote é o número de eventos. Sem fichas para o lote inteiro, 429 com `Retry-After` em segundos inteiros (mínimo 1), e nada é aceito.
**Por quê:** o [ADR-003](../../docs/05-adr/ADR-003-ingestao.md) pede o limite no recebimento. Um balde distribuído no Redis colocaria o Redis no caminho do 202; a taxa por instância basta enquanto [PA07](../../docs/01-requisitos/perguntas.md#pa07) não traz o volume.

## R5. Produtor pela credencial
**Decisão:** `Mqd:Ingestor:Produtores` mapeia nome → token. Sem a lista, o `TokenDeServico` vale como o produtor `biblioteca-de-captura`. O nome vai ao log de ingestão.

## R6. Orquestração testável
**Decisão:** o laço do Kafka fica no `WorkerDeValidacao`; a gravação de um lote (deduplicar, validar, amostras, gravar, marcar) passa para `GravacaoDoLote`, com `IDeduplicacao`, `ICotaPorHora` e `IGravadorDeLinhas`. Os testes de aceitação usam as versões em memória, e a de integração, o Redis de verdade.
