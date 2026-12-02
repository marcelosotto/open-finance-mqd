# Constituição do Validador MQD

## Princípios Fundamentais

### I. A documentação em docs/ é a fonte da verdade
- Toda especificação, plano e tarefa MUST partir de `docs/` e citar os IDs de origem: RN, UC, RF,
  RNF, ADR, PR e PA.
- O código MUST NOT criar regra. Comportamento novo entra primeiro em `docs/`.

### II. Regra oficial por padrão
- A régua e o cálculo MUST seguir o MQD e o IQD oficiais. Desvio MUST ter ADR, e a RN marca a
  origem `Desvio` ([PR02](../../docs/00-visao-geral/premissas.md#pr02)).
- Os conflitos seguem a ordem das [fontes](../../docs/00-visao-geral/referencias.md#ordem-das-fontes).
  Quando a POC diverge da regra oficial, vale a oficial
  ([confronto com a POC](../../docs/01-requisitos/confronto-com-a-poc.md)).

### III. Complementa, não substitui
- O Validador MQD só valida e avisa. Ele MUST NOT reportar ao servidor central nem encaminhar nada
  ao cliente oficial ([PR01](../../docs/00-visao-geral/premissas.md#pr01)).

### IV. Extras separados
- Regras além do MQD oficial (origens `header` e `business`) MUST NOT entrar no IC.
  Elas aparecem só na conformidade ampliada
  ([PR03](../../docs/00-visao-geral/premissas.md#pr03), [ADR-005](../../docs/05-adr/ADR-005-paridade-e-regras-extras.md)).

### V. Fora do caminho da chamada
- A validação MUST NOT atrasar nem mudar a chamada medida. O ingestor só autentica, confere o
  envelope e grava no log; o corpo nunca é recusado pelo conteúdo
  ([PR04](../../docs/00-visao-geral/premissas.md#pr04), [RN11](../../docs/01-requisitos/regras-de-negocio.md#rn11)).
- Depois do 202, nenhum evento se perde. Todo descarte MUST ser contado e visível
  ([RNF04](../../docs/01-requisitos/requisitos.md#rnf04)).

### VI. Nenhum dado pessoal sem máscara gravado
- A máscara oficial MUST valer antes de qualquer gravação, para o valor de exemplo e para o
  payload. O corpo bruto só existe no log, com retenção curta e acesso restrito
  ([PR05](../../docs/00-visao-geral/premissas.md#pr05), [ADR-006](../../docs/05-adr/ADR-006-mascaramento-antes-de-gravar.md)).
- Pseudônimos e corpo bruto pela API ficam atrás de chave de implantação até o jurídico aprovar
  ([PA04](../../docs/01-requisitos/perguntas.md#pa04)).

### VII. Cobertura separada da conformidade
- Resposta `not_validated` MUST NOT entrar no IC; ela conta só na cobertura
  ([PR06](../../docs/00-visao-geral/premissas.md#pr06)).

### VIII. Repetível e reprocessável
- Relógio e régua MUST entrar por injeção, e a amostragem MUST ser determinística: a mesma
  resposta com a mesma régua dá o mesmo resultado
  ([PR08](../../docs/00-visao-geral/premissas.md#pr08), [ADR-008](../../docs/05-adr/ADR-008-amostragem-deterministica.md)).
- Todo resultado grava o commit das specs e o `schema_hash` da régua
  ([RN05](../../docs/01-requisitos/regras-de-negocio.md#rn05)).

### IX. Anonimato
- Nenhum nome, marca, sistema ou dado que identifique a instituição dona da plataforma, em
  documentação, exemplos, dados de teste, código ou commits. Ela é sempre "a instituição" ou
  "Instituição A", e as outras instituições têm nomes fictícios.

### X. Testes primeiro (INEGOCIÁVEL)
- Cenários Gherkin aprovados MUST existir antes da implementação e rodar no CI
  ([ADR-007](../../docs/05-adr/ADR-007-gherkin-reqnroll.md)).
- Cobertura MUST ser de 100% no domínio e de 80% no total
  ([RNF09](../../docs/01-requisitos/requisitos.md#rnf09)).
- O corpus de paridade com o cliente oficial fixado MUST rodar no CI
  ([RNF05](../../docs/01-requisitos/requisitos.md#rnf05)).

### XI. Simplicidade
- Nenhuma dependência nova sem necessidade demonstrada. Trocar um item da stack exige ADR.

### XII. Roda 100% local
- O Validador MQD inteiro MUST subir com `docker compose`, com o Simulador no papel das outras
  instituições e a chave HMAC falsa e fixa. Os testes de integração MUST usar Testcontainers, e
  nenhum teste é pulado em silêncio por falta de infraestrutura
  ([RNF11](../../docs/01-requisitos/requisitos.md#rnf11)).

### XIII. Nomes oficiais
- Os campos do contrato MUST usar os nomes do reporte oficial do PCM; o que não tem nome oficial
  fica em inglês. Na API, os campos que vêm do contrato mantêm o nome dele, e os demais ficam em
  português ([ADR-009](../../docs/05-adr/ADR-009-api-para-o-back-office.md)).
- No texto, "Validador MQD" é o módulo e "MQD oficial" é o do Open Finance Brasil; no código, `Mqd`.

## Restrições de tecnologia

- .NET 10 ([ADR-001](../../docs/05-adr/ADR-001-backend-dotnet-10.md)). JSON Schema 2020-12 com
  conversão própria de OpenAPI 3.0 ([RN02](../../docs/01-requisitos/regras-de-negocio.md#rn02)).
- Régua gerada das specs oficiais públicas, fixadas pelo mesmo commit do Simulador e do Coletor
  ([ADR-002](../../docs/05-adr/ADR-002-regua-das-specs-por-commit.md)).
- Ingestor próprio por HTTP com JSON gzip em lote, Kafka com releitura (Redpanda ou Kafka KRaft no
  local) e consumidor .NET em lote ([ADR-003](../../docs/05-adr/ADR-003-ingestao.md)).
- ClickHouse para resultados (BYOC em produção, contêiner no local), MongoDB para estado e Redis
  para idempotência e cota de amostras ([ADR-004](../../docs/05-adr/ADR-004-clickhouse-e-estado.md)).
- O domínio não depende de broker, banco nem relógio do sistema: tudo entra por interfaces.

## Fluxo de desenvolvimento e portões

- Cada spec segue a [sequência de specs](../../docs/07-gerenciamento/sequencia-de-specs.md):
  specify, clarify, plan, tasks, analyze e implement.
- Todo plano MUST passar pelo Constitution Check antes das tarefas.
- Portões: formatação, análise estática com avisos como erro, testes, cobertura, paridade com o
  cliente oficial, teste da régua e varredura de privacidade e de anonimato. Os testes .NET rodam
  num contêiner do SDK, com Testcontainers.
- Antes de todo commit, MUST ser conferido o princípio IX em todos os arquivos alterados e na
  mensagem.

## Governança

- Esta constituição prevalece sobre qualquer outra prática do repositório.
- Emendas MUST ser registradas aqui com versão SemVer: MAJOR para remover ou redefinir princípio,
  MINOR para princípio ou seção nova, PATCH para redação.
- O staff de engenharia aprova o técnico e as ADRs; conformidade e jurídico aprovam o regulatório e
  o tratamento de dado pessoal.

**Version**: 1.0.0 | **Ratified**: 2026-12-01 | **Last Amended**: 2026-12-01

**Emendas**
- 1.0.0 (2026-12-01): primeira versão, a partir do insumo da constituição, ratificada pelo staff de
  engenharia junto com as ADRs 001 a 009.
