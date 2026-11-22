# ADR-003: Ingestão por endpoint próprio e log durável com releitura

**Status:** Proposto (rascunho; pendente de conferência com o contexto de conformidade e de alinhamento com Coletor e PCM)
**Data:** 2026-11-22

Relacionados: [contrato de entrada](../01-requisitos/contrato-de-entrada.md) · [perguntas](../01-requisitos/perguntas.md)

## Contexto

O MQD recebe do Coletor o corpo completo de cada resposta 2xx e o resumo de cada paginação. O volume pode ser alto (pico de coleta em lote, carga), e o corpo pode ter centenas de KB: uma página de 1.000 transações tinha 478 KB na POC. Validar custa CPU: na POC, cerca de 100 ms por página válida e 250 ms por página inválida. Por isso a validação não pode ficar no caminho de quem envia.

Na POC, o canal era uma fila em memória, no mesmo processo do coletor. Quando a fila enchia, o dado era descartado. Isso não serve para a plataforma: o dado se perde no restart, não há como reprocessar, e o MQD fica preso ao processo do Coletor.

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
- **Idempotência:** a chave do envio (`trace_id` + página) deduplica no consumidor, porque a entrega é "pelo menos uma vez".

## Critérios

| Critério | Por que importa aqui |
|---|---|
| Vazão | Picos de coleta em lote; corpos grandes |
| Latência até o painel | Depende de [PA06](../01-requisitos/perguntas.md#pa06). Minutos bastam para detectar antes do retorno oficial |
| Durabilidade | Com o envio aceito, o dado não pode se perder |
| Releitura e reprocessamento | Quando a régua muda (spec nova ou correção do conversor), é preciso revalidar o período |
| Backpressure | O validador mais lento não pode derrubar o endpoint nem o Coletor |
| Custo de operação | Componentes que a empresa já opera pesam menos ([PA05](../01-requisitos/perguntas.md#pa05)) |
| Isolamento dos produtores | O produtor não conhece a infraestrutura |
| Escrita no ClickHouse | Lotes grandes, sem um insert por mensagem |
| Mais de um consumidor | O mesmo fluxo do Coletor alimenta o MQD e o PCM |

## Alternativas

### (a) Endpoint + RabbitMQ + agregador de lotes + ClickHouse (hipótese do usuário)

- **Filas clássicas ou de quórum.** A mensagem some depois da confirmação, então **não há releitura**. Reprocessar exigiria guardar o corpo bruto em outro lugar. Fila longa com corpos de centenas de KB pesa em memória e disco no broker. Para atender MQD e PCM, é preciso uma fila por consumidor (fanout), com o dado duplicado.
- **RabbitMQ Streams.** Funciona como log: retenção por tempo ou tamanho, leitura a partir de um offset, vários consumidores independentes, vazão alta. Atende releitura e fanout.
- **A favor:** é simples se a empresa já opera RabbitMQ; o agregador de lotes é trivial.
- **Contra:** sem Streams, falha no critério mais importante (releitura). Com Streams, o ecossistema de conectores e de ferramentas de operação de log é menor que o do Kafka.

### (b) Endpoint + Kafka ou Redpanda + consumidor em lote

- Log particionado (por instituição e endpoint), com retenção configurável. Releitura por offset, um grupo de consumidores por módulo (MQD e PCM leem o mesmo tópico), backpressure natural (o consumidor só fica para trás e o lag é medido).
- **Consumidor em .NET**, não o Kafka engine do ClickHouse. A validação (JSON Schema, regras, máscara) é código da aplicação e precisa acontecer antes da gravação. O Kafka engine serviria apenas para dado já validado, o que não ganha nada aqui.
- **A favor:** atende todos os critérios funcionais; é o padrão de mercado para esse formato.
- **Contra:** mais um componente pesado, se a empresa não o opera. O limite de mensagem padrão é de cerca de 1 MB, então corpos grandes exigem ajuste ou o padrão claim check (corpo em object storage e referência no evento).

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

**Endpoint de ingestão próprio + log durável com releitura + consumidor .NET em lote + ClickHouse.** É a opção (b), e a variante **RabbitMQ Streams** da opção (a) é equivalente para este caso.

- **A propriedade que decide é o log com releitura,** não o produto. A régua do MQD muda a cada versão de spec, e uma correção do conversor exige revalidar os últimos dias. Fila que apaga na confirmação não permite isso.
- **Produto:** se a empresa já opera RabbitMQ e não opera Kafka, usar **RabbitMQ Streams**. A hipótese do usuário fica de pé, só trocando a fila pelo stream. Se já opera Kafka (ou Redpanda), usar Kafka. Não implantar os dois. A escolha final depende de [PA05](../01-requisitos/perguntas.md#pa05).
- **Retenção do log:** curta, de 7 dias como proposta, porque ali o corpo está **sem máscara**. Ela define a janela de reprocessamento. Reprocessar além disso fica fora até existir decisão de guardar o bruto ([PA04](../01-requisitos/perguntas.md#pa04)). Se for decidido guardar, a opção (d) entra como arquivo de longo prazo, não como caminho principal.
- **Corpos grandes:** acima do limite de mensagem, usar claim check: o corpo vai para object storage com a mesma retenção, e o evento leva a referência.
- **Rejeitadas:**
  - Filas clássicas: sem releitura.
  - (c): ClickHouse como fila, sem backpressure, e corpo bruto no banco analítico.
  - (d) como caminho principal: latência.

```mermaid
flowchart LR
  col["Coletor e outros produtores"] -->|"HTTP ou gRPC · contrato versionado"| ep["Endpoint de ingestão<br/><small>autentica · valida o envelope · 202 após gravar</small>"]
  ep --> log[("Log durável com releitura<br/><small>Kafka ou RabbitMQ Streams · retenção curta</small>")]
  log -->|"grupo mqd"| val["Validador MQD em lote<br/><small>régua · regras · máscara</small>"]
  log -->|"grupo pcm"| pcm["PCM"]
  val -->|"lotes grandes"| ch[("ClickHouse")]
```

## Consequências

- O Coletor não conhece o broker. Trocar o broker não muda o contrato.
- Reprocessar é reler o log a partir de um offset (ou de uma data) com a régua nova e gravar com o `schema_hash` novo. Os agregados precisam aceitar duas réguas no mesmo período.
- O corpo sem máscara existe no log durante a retenção. Acesso ao log restrito ao endpoint e aos consumidores.
- O lag do consumidor vira métrica de saúde e alerta.
- **A alinhar:** quem é dono do endpoint e do log, a plataforma ou cada módulo. A proposta é um endpoint único da plataforma, compartilhado por MQD e PCM, alimentado pelo Coletor.
