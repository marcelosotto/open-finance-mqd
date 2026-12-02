# ADR-003: Ingestão por endpoint próprio e log durável com releitura

**Status:** Aceito em 01/12/2026 pelo staff de engenharia. Revisado em 22/11/2026: um ingestor por módulo. Revisado em 23/11/2026: Kafka confirmado, num cluster compartilhado pela plataforma com tópicos por módulo ([PA05](../01-requisitos/perguntas.md#pa05)). A retenção segue pendente do jurídico ([PA04](../01-requisitos/perguntas.md#pa04)).
**Data:** 2026-11-22

Relacionados: [contrato de entrada](../01-requisitos/contrato-de-entrada.md) · [perguntas](../01-requisitos/perguntas.md)

## Contexto

O Validador MQD recebe da biblioteca de captura o corpo completo de cada resposta `GET` 2XX e o resumo de cada paginação, nos dois papéis ([contrato de entrada](../01-requisitos/contrato-de-entrada.md)). O volume pode ser alto (pico de coleta em lote, carga), e o corpo pode ter centenas de KB: uma página de 1.000 transações tinha 478 KB na POC. Validar custa CPU: na POC, cerca de 100 ms por página válida e 250 ms por página inválida. Por isso a validação não pode ficar no caminho de quem envia. O ambiente é produção, com dado real ([PA04](../01-requisitos/perguntas.md#pa04)).

Na POC, o canal era uma fila em memória, no mesmo processo do coletor. Quando a fila enchia, o dado era descartado. Isso não serve para a plataforma: o dado se perde no restart, não há como reprocessar, e o Validador MQD fica preso ao processo de quem coleta.

O usuário levantou uma hipótese: um endpoint que aceite muito volume e enfileire no RabbitMQ, e um processo que junte lotes grandes, valide e grave no ClickHouse. A mesma hipótese descarta expor o broker diretamente a outros sistemas. Este ADR avalia a hipótese ao lado das alternativas.

## O que todas as opções têm em comum

- **O contrato é o endpoint, não o broker.** Quem produz chama um endpoint HTTP ou gRPC versionado, com autenticação. Nenhum produtor fala direto com Kafka, RabbitMQ ou ClickHouse. Assim, o broker pode ser trocado sem mudar os produtores, e a autenticação, o limite e a auditoria ficam num lugar só.
- **Validação síncrona, no recebimento,** só do que torna o envio inaceitável:
  - autenticação de quem envia;
  - envelope conforme a versão do contrato: campos obrigatórios (template, versão da API, papel, instituição, `x-fapi-interaction-id`, hora, chave de idempotência) e tipos;
  - tamanho máximo;
  - limite de taxa por produtor.

  Envio recusado recebe 4xx. Envio aceito recebe **202** só depois da gravação durável.
- **Validação assíncrona, depois,** de tudo o que é regra de qualidade:
  - JSON Schema da spec (régua do MQD);
  - regras de cabeçalho e de negócio;
  - regras entre páginas;
  - mascaramento e gravação.

  **Um corpo fora do schema é exatamente o dado que o MQD existe para medir:** ele nunca é recusado no recebimento.
- **Gravação em lotes grandes no ClickHouse:** poucos inserts por segundo, com milhares de linhas cada.
- **Idempotência:** o `eventId` (UUID v5) deduplica no consumidor, porque a entrega é "pelo menos uma vez".

## Critérios

| Critério | Por que importa aqui |
|---|---|
| Vazão | Picos de coleta em lote; corpos grandes |
| Latência até o painel | Minutos para quebra e prazo em risco; até 1 hora para tendência ([PA06](../01-requisitos/perguntas.md#pa06)) |
| Durabilidade | Com o envio aceito, o dado não pode se perder |
| Releitura e reprocessamento | Quando a régua muda (spec nova ou correção do conversor), é preciso revalidar o período |
| Backpressure | O validador mais lento não pode derrubar o endpoint nem a biblioteca de captura |
| Custo de operação | Componentes que a instituição já opera pesam menos. O Kafka já é operado ([PA05](../01-requisitos/perguntas.md#pa05)) |
| Isolamento dos produtores | O produtor não conhece a infraestrutura |
| Escrita no ClickHouse | Lotes grandes, sem um insert por mensagem |
| Mais de um consumidor | Dentro do Validador MQD: worker de validação e reprocessamento leem o mesmo log |
| Execução local | A plataforma inteira roda 100% local com docker compose, e os testes usam Testcontainers ([RNF11](../01-requisitos/requisitos.md#rnf11)) |

## Alternativas

### (a) Endpoint + RabbitMQ + agregador de lotes + ClickHouse (hipótese do usuário)

- **Filas clássicas ou de quórum.** A mensagem some depois da confirmação, então **não há releitura**. Reprocessar exigiria guardar o corpo bruto em outro lugar. Fila longa com corpos de centenas de KB pesa em memória e disco no broker. Para ter mais de um consumidor (validação e reprocessamento), é preciso uma fila por consumidor (fanout), com o dado duplicado.
- **RabbitMQ Streams.** Funciona como log: retenção por tempo ou tamanho, leitura a partir de um offset, vários consumidores independentes, vazão alta. Atende releitura e fanout.
- **A favor:** é simples se a empresa já opera RabbitMQ; o agregador de lotes é trivial.
- **Contra:** sem Streams, falha no critério mais importante (releitura). Com Streams, o ecossistema de conectores e de ferramentas de operação de log é menor que o do Kafka.

### (b) Endpoint + Kafka ou Redpanda + consumidor em lote

- Log particionado (por instituição e endpoint), com retenção configurável. Releitura por offset, um grupo de consumidores por finalidade (validação e reprocessamento), backpressure natural (o consumidor só fica para trás e o lag é medido).
- **Consumidor em .NET**, não o Kafka engine do ClickHouse. A validação (JSON Schema, regras, máscara) é código da aplicação e precisa acontecer antes da gravação. O Kafka engine serviria apenas para dado já validado, o que não ganha nada aqui.
- **A favor:** atende todos os critérios funcionais; é o padrão de mercado para esse formato.
- **Contra:** mais um componente pesado, se a empresa não o opera. No ambiente local, Kafka em modo KRaft (ou Redpanda) sobe com docker compose e com Testcontainers. O limite de mensagem padrão é de cerca de 1 MB, então corpos grandes exigem ajuste ou o padrão claim check (corpo em object storage e referência no evento).

### (c) Endpoint gravando direto no ClickHouse (`async_insert` ou tabela Buffer), validação depois

- O endpoint grava o corpo bruto numa tabela de entrada. Um processo lê o que não foi validado, valida e grava os resultados.
- **A favor:** um componente a menos. A releitura é só uma consulta à tabela bruta.
- **Contra:**
  - O ClickHouse vira fila, sem backpressure nem controle de consumo: o "o que falta validar" precisa ser feito à mão.
  - O corpo bruto, com dado pessoal sem máscara, fica no banco analítico, perto dos analistas ([PA04](../01-requisitos/perguntas.md#pa04)).
  - `async_insert` sem `wait_for_async_insert` pode perder dado confirmado. Com a espera, a latência do endpoint passa a depender do banco.
  - Uma indisponibilidade do ClickHouse vira indisponibilidade da ingestão.

### (d) Gravação em object storage (S3 e Parquet ou JSON compactado) + carga em lote

- O endpoint agrupa e grava arquivos. Um job lê, valida e carrega no ClickHouse.
- **A favor:** o mais barato para guardar bruto por muito tempo, com releitura de qualquer período.
- **Contra:** latência de minutos a horas e orquestração de jobs. Arquivos pequenos são um problema em volume baixo, e arquivos grandes atrasam a detecção.

## Comparação

| Critério | (a) filas | (a) Streams | (b) Kafka | (c) ClickHouse direto | (d) object storage |
|---|---|---|---|---|---|
| Vazão | Média | Alta | Alta | Alta | Alta |
| Latência | Segundos | Segundos | Segundos | Segundos | Minutos a horas |
| Durabilidade | Boa (quórum) | Boa | Boa | Depende de `wait_for_async_insert` | Boa |
| Releitura | ❌ | ✅ na retenção | ✅ na retenção | ✅ | ✅ sem limite prático |
| Backpressure | Boa | Boa | Boa | ❌ | Boa |
| Mais de um consumidor | Fanout, com dado duplicado | ✅ | ✅ | Consulta | Leitura de arquivo |
| Dado bruto exposto | Baixo | Baixo | Baixo | **Alto** | Médio, com controle de acesso |
| Custo de operação | Baixo, se já existir | Baixo a médio | Médio a alto | Baixo | Baixo |

## Decisão (recomendada)

**Ingestor próprio do Validador MQD + Kafka como log com releitura + consumidor .NET em lote + ClickHouse.** É a opção (b). A variante **RabbitMQ Streams** da opção (a) deixou de ser alternativa: a instituição já opera Kafka ([PA05](../01-requisitos/perguntas.md#pa05)).

- **Um ingestor por módulo.** O Validador MQD tem o seu ingestor, os seus tópicos no Kafka, o seu worker de validação e o seu banco no ClickHouse. A biblioteca de captura envia direto a ele. O Validador PCM tem os seus e recebe da mesma biblioteca só os metadados, nunca o corpo. Não há API de ingestão compartilhada.
  - **A favor:** o corpo da resposta, que tem dado pessoal, só existe no Validador MQD. Cada módulo escala, falha e evolui sozinho. O dono de cada ingestor é claro.
  - **Contra:** a biblioteca envia duas vezes (corpo e metadados ao Validador MQD, só metadados ao Validador PCM), e o contrato precisa ser o mesmo nos dois ingestores. A biblioteca já mede uma vez e envia em segundo plano, então o custo fica fora da chamada.
- **Protocolo:** HTTP com JSON gzip em lotes de até 5.000 eventos ou 5 MB. gRPC fica como evolução, se o teste de carga (k6) pedir.
- **A propriedade que decide é o log com releitura,** não o produto. A régua do Validador MQD muda a cada versão de spec, e uma correção do conversor exige revalidar os últimos dias. Fila que apaga na confirmação não permite isso.
- **Produto:** Kafka, que a instituição já opera ([PA05](../01-requisitos/perguntas.md#pa05)). O Kafka fica sempre atrás do ingestor: nenhum produtor fala com ele.
- **Cluster compartilhado:** um cluster Kafka da plataforma, com tópicos separados por módulo (MQD, PCM e Coletor). Cada módulo tem ACL e retenção próprias. Só o ingestor e os consumidores do Validador MQD acessam os tópicos do MQD, que levam o corpo bruto.
- **Releitura:** a plataforma permite releitura de até 30 dias. Nos tópicos do MQD com o corpo bruto, a retenção proposta é menor, de 7 dias, até a decisão do jurídico (abaixo).
- **Ambiente local e testes:** Redpanda ou Kafka em modo KRaft, com docker compose e Testcontainers.
- **Retenção (proposta, pendente do jurídico, [PA04](../01-requisitos/perguntas.md#pa04)):**
  - Tópico com o corpo bruto: 7 dias, com acesso restrito ao ingestor e aos consumidores. É a janela de reprocessamento.
  - Log de ingestão, só com metadados (lote, produtor, `eventId`, aceito ou recusado e motivo): 30 dias.
  - Se for decidido guardar o bruto por mais tempo, a opção (d) entra como arquivo de longo prazo, não como caminho principal.
- **Corpos grandes:** a biblioteca envia sempre o corpo. Acima do limite de mensagem do log, o ingestor usa claim check: o corpo vai para object storage com a mesma retenção, e o evento no log leva `bodyRef`. Acima do teto absoluto da biblioteca, o evento chega sem corpo e com `bodySkipReason`.
- **Rejeitadas:**
  - API de ingestão única da plataforma: o corpo transitaria por um serviço comum aos módulos, e o dono ficaria em aberto.
  - Filas clássicas: sem releitura.
  - (c): ClickHouse como fila, sem backpressure, e corpo bruto no banco analítico.
  - (d) como caminho principal: latência.

```mermaid
flowchart LR
  lib["Biblioteca de captura<br/><small>CLIENT e SERVER · filtra GET 2XX com corpo</small>"] -->|"HTTP · JSON gzip em lote"| ep["Ingestor do Validador MQD<br/><small>autentica · valida o envelope · 202 após gravar</small>"]
  lib -.->|"só metadados"| pcm["Ingestor do Validador PCM"]
  ep --> log[("Kafka<br/><small>corpo bruto · 7 dias</small>")]
  log -->|"grupo mqd-validacao"| val["Worker de validação<br/><small>régua · regras · máscara</small>"]
  log -.->|"releitura do offset"| rep["Reprocessamento"]
  val -->|"lotes grandes"| ch[("ClickHouse")]
  rep --> ch
```

<!-- svg: 05-adr--ADR-003-ingestao--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../diagramas/05-adr--ADR-003-ingestao--1.svg)</sub>

## Consequências

- A biblioteca de captura não conhece o broker. Trocar o broker não muda o contrato.
- O contrato de envio do Coletor (desde 0.2.0, hoje 0.5.0) já troca a API única pelos dois ingestores ([diferenças fechadas](../01-requisitos/contrato-de-entrada.md#diferencas-coletor)).
- Reprocessar é reler o tópico a partir de um offset (ou de uma data) com a régua nova e gravar com o `schema_hash` novo. Os agregados precisam aceitar duas réguas no mesmo período.
- O corpo sem máscara existe no tópico durante a retenção. O acesso ao tópico fica restrito ao ingestor e aos consumidores.
- O lag do consumidor vira métrica de saúde e alerta.
- O docker compose do Validador MQD sobe ingestor, Redpanda ou Kafka KRaft, worker, ClickHouse, MongoDB e Redis, e usa o Simulador como fonte de tráfego.
- O cluster compartilhado exige ACL e cota por módulo: um módulo não pode ler os tópicos do outro nem esgotar o cluster ([R10](../07-gerenciamento/riscos.md)).
