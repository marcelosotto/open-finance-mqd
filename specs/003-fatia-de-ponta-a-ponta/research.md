# Research: Fatia de ponta a ponta

## <a id="r1"></a>R1 — O contrato que o Coletor já fala

- **Decisão:** o ingestor fala o contrato de envio 0.5.0 do Coletor sem mudança nenhuma. `POST {Url}/ingestao/v1/{eventType}`, com um array JSON e `Content-Encoding: gzip`; `Authorization: Bearer` quando o destino tem credencial; resposta `202` com `{"rejected":[{"index":n,"reason":"..."}]}` ou `{"rejected":null}`.
- **Levantamento** (leitura do `open-finance-coletor`, 02/12/2026):
  - a biblioteca classifica a resposta assim: 202 sem recusas é aceito inteiro; 202 ou 400 com recusas é aceite parcial; 400 descarta o lote; 401 pausa o destino; 413 divide o lote; 429, 503 e 5xx repetem com `Retry-After`; **qualquer outro status, inclusive 200, é repetido**;
  - `body` vem como JSON embutido, nunca como texto; acima de 4 MB, o evento vem sem `body` e com `bodySkipReason`;
  - `family` chega com o nome do catálogo do Coletor (`Contas`), e não com o oficial (`accounts`) que o contrato de entrada, a régua e o BFF usam. O worker grava a família da régua quando há schema e a do evento quando não há; a divergência fica para o Coletor alinhar.
- **Consequência:** o ingestor só responde 202 no aceite, e o compose passa a dar a credencial ao destino do MQD.

## <a id="r2"></a>R2 — Conferência do envelope

- **Decisão:** conferência escrita no domínio (`ConferenciaDoEnvelope`), com os campos e tipos do contrato 0.5.0, e não os JSON Schemas do Coletor. Os motivos saem com o texto dos cenários (`role ausente`, `status fora de 2XX`, `método fora de GET`, `campo fora do contrato`).
- **Por quê:** o schema do Coletor aceita `POST` e 4XX (é o mesmo envelope do PCM) e não diz os motivos que os cenários pedem; e a versão aceita é a MAJOR 0 com MINOR a partir de 5, para uma MINOR nova com campo opcional desconhecido passar ([RN11](../../docs/01-requisitos/regras-de-negocio.md#rn11)).
- **Documento em claro:** um campo `cpf`, `cnpj`, `cpfNumber`, `cnpjNumber`, `documentNumber`, `document`, `documento`, `accountNumber` ou `conta` no envelope recusa o evento ([RN17](../../docs/01-requisitos/regras-de-negocio.md#rn17)), sem repetir o nome no motivo.

## <a id="r3"></a>R3 — Um projeto de serviço, três papéis

- **Decisão:** um projeto `Mqd.Servico` (ingestor, worker, armazenamento e API, em pastas) e um `Mqd.Host` que só monta o processo. A imagem é uma só, e o papel vem de `Mqd__Papeis` (`ingestor`, `worker`, `api`), como os papéis do Coletor.
- **Desvio do C4:** a tabela de projetos do [C4](../../docs/02-arquitetura/c4/C4-codigo.md) propõe `Mqd.Ingestor`, `Mqd.Ingestao` e `Mqd.Api`. Nesta fatia, os três dividem o cliente do ClickHouse e as opções; separar em projetos quando a spec 005 trouxer Redis e o log de ingestão. As regras puras continuam no domínio, sob o portão de 100%.
- **Alternativa:** três projetos e uma biblioteca de infraestrutura agora. Rejeitada pelo [princípio XI](../../.specify/memory/constitution.md).

## <a id="r4"></a>R4 — Kafka e ClickHouse

- **Bibliotecas:** Confluent.Kafka 2.12 e o ClickHouse pela interface HTTP, como no Coletor; Testcontainers.Redpanda e Testcontainers.ClickHouse 4.16 nos testes.
- **Produtor:** `acks=all`, idempotente, `message.timeout.ms` de 10 s; uma mensagem por evento, com a chave papel × contraparte × endpoint e o evento como chegou. Mensagem grande demais vira recusa daquele evento (`corpo grande demais para o log`), até o claim check da spec 005. Os tópicos nascem com `max.message.bytes` de 5 MB e retenção de 7 dias ([RN44](../../docs/01-requisitos/regras-de-negocio.md#rn44)).
- **Worker:** grupo `mqd-validacao`, sem commit automático; até 500 mensagens ou 1 s por lote, um insert por tabela e só então o commit. Se a gravação falha, volta cada partição ao início do lote e tenta de novo em 5 s.
- **Tabelas:** `ReplacingMergeTree(validado_em)`, ordenadas para deduplicar por `trace_id` dentro de papel, contraparte e endpoint, com partição mensal pela hora da resposta e TTL de 90 dias. A leitura usa `FINAL`. A ordenação do [modelo de dados](../../docs/04-dados/modelo-de-dados.md) por `validado_em` troca por `trace_id`, porque, sem o Redis da spec 005, é a tabela que deduplica a entrega repetida.
- **Migrações:** lista versionada no código, aplicada pelo worker na subida e registrada em `migracoes`; nunca um `CREATE ... IF NOT EXISTS` no lugar da versão.
- **Local:** o Redpanda e o ClickHouse do perfil `coletor` do compose do back-office, com os tópicos `mqd.*` e o banco `mqd`, com o usuário do Coletor (só no local).

## <a id="r5"></a>R5 — O que o back-office chama hoje

- **Levantamento** (leitura do `open-finance-backoffice` e do `open-finance-portal`, 02/12/2026):
  - o BFF chama do MQD só `POST /api/v1/validacoes/consultas`, na busca do Atendimento, com `limite` 500, um critério (documento, conta, consentimento ou protocolo), `de`/`ate` e, se receber 409, de novo com cada `role`;
  - lê de cada item `timestamp`, `role`, `family`, `clientOrgId`, `serverOrgId` e `resultado`; o item `invalid` vira o fato de qualidade do produto na busca;
  - qualquer erro, 404 ou 501 vira "sem informação", sem quebrar a tela;
  - o card "Qualidade (MQD)" da tela inicial está fixo como "sem informação" no BFF, e o portal não tem telas de MQD.
- **Decisão:** a consulta entra nesta spec; sem `role`, devolve os dois papéis em 200, o que o BFF aceita. As demais rotas do contrato respondem 501 até as specs delas. O card da tela inicial é trabalho do back-office.

## <a id="r6"></a>R6 — O defeito do Simulador

- **Levantamento** (leitura do `open-finance-simulator`): o defeito de dado é uma regra de cenário com `efeito.tipo = "defeito"`, criada em `POST /admin/cenarios/regras` (porta 8081), por banco e endpoint (`operationId`). `enum-invalido` com `campo: "creditDebitType"` troca o valor do 1º item de `data[]` por `VALOR_FORA_DA_LISTA`. Vale também na coleta do Coletor, que passa pelo proxy do Simulador.
- **Disparo da coleta:** os fluxos já coletados só vencem em dias; um produto novo num cliente com consentimento (`POST /admin/clientes/{documento}/produtos`) entra na lista que o Coletor confere a cada 2 minutos.
