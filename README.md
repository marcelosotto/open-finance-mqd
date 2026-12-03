# Validador MQD

Módulo da plataforma de consumo de Open Finance que valida, com a mesma régua do MQD oficial (Motor de Qualidade de Dados do Open Finance Brasil), as respostas que a biblioteca de captura do Coletor mede, nos papéis `SERVER` (transmissora) e `CLIENT` (receptora). O objetivo é antecipar o Índice de Qualidade dos Dados (IQD): o resultado oficial sai semanas depois do tráfego, e aqui a não conformidade aparece em minutos, com a evidência para corrigir.

O Validador MQD **não substitui** o cliente oficial do MQD, não reporta ao servidor central e não encaminha nada ao cliente oficial: ele só valida e avisa.

## Situação

- **Documentação** aprovada: requisitos, regras, casos de uso, C4, ADRs 001 a 009 e a [constituição](.specify/memory/constitution.md) 1.0.0. Restam quatro [perguntas](docs/01-requisitos/perguntas.md) pendentes com o responsável (PA02, PA04, PA07 e PA12).
- **Spec 001, fundação e régua** ([specs/001-fundacao-e-regua](specs/001-fundacao-e-regua/spec.md)): pronta. Solução .NET 10, specs oficiais fixadas por commit em [specs.lock.json](specs.lock.json), régua gerada e embutida com 72 schemas de 15 famílias, sem avisos de conversão, e os portões.
- **Spec 002, validação** ([specs/002-validacao](specs/002-validacao/spec.md)): pronta. O projeto `Mqd.Validacao` dá `valid`, `invalid` ou `not_validated` com motivo para cada resposta, com os erros no tipo oficial, o campo normalizado, o agrupamento por campo e tipo, a amostragem determinística e a máscara antes de qualquer saída.
- **Spec 003, fatia de ponta a ponta** ([specs/003-fatia-de-ponta-a-ponta](specs/003-fatia-de-ponta-a-ponta/spec.md)): pronta. Uma imagem com três papéis: o **ingestor** recebe os lotes do Coletor (`POST /ingestao/v1/{eventType}`, contrato de envio 0.5.0) e grava no Redpanda; o **worker** valida e grava `validacoes` e `erros_validacao` no ClickHouse; a **API** responde a busca do Atendimento (`POST /api/v1/validacoes/consultas`), o detalhe por `fapiInteractionId` e os erros de qualidade (`GET /api/v1/erros`). No compose do back-office, perfil `coletor`, ela entra no lugar do ingestor falso e do dublê.
- **Spec 004, regras além do MQD** ([specs/004-regras-alem-do-mqd](specs/004-regras-alem-do-mqd/spec.md)): pronta. `x-fapi-interaction-id` ausente ou diferente (origem `header`), registro fora da janela de datas pedida e, ao fim da paginação, `meta.totalRecords` diferente do entregue e `transactionId` repetido entre páginas (origem `business`), sem entrar no IC.
- **Spec 005, ingestão e gravação** ([specs/005-ingestao-e-gravacao](specs/005-ingestao-e-gravacao/spec.md)): pronta. Evento repetido descartado e contado pelo `eventId` no Redis, amostras mascaradas e `x-fapi-interaction-id` por erro e hora dentro da cota do ambiente, log de ingestão só com metadados, taxa por produtor com 429 e o compose deste repositório.
- **Spec 006, indicadores e alertas** ([specs/006-indicadores-e-alertas](specs/006-indicadores-e-alertas/spec.md)): pronta. IC, cobertura e conformidade ampliada com semáforo, prévia do IQD com as fórmulas oficiais, ciclo de vida do erro e o papel **avaliador**, que abre A2 e A5 a cada 5 minutos e A1, A3 e A4 a cada hora, um por chave, com o estado no MongoDB. A API entrega prévia, conformidade, saúde, instituições, erros com estado e alertas com reconhecimento.
- **Spec 007, investigação e configuração** ([specs/007-investigacao-e-configuracao](specs/007-investigacao-e-configuracao/spec.md)): pronta. O detalhe do erro com as instituições afetadas e até 50 `x-fapi-interaction-id` por hora, o corpo mascarado (da amostra ou lido do log, sem gravar) com o valor inválido destacado, o aviso de amostra expirada e a exportação da evidência da família (`GET /api/v1/evidencias`). A configuração (semáforo, gatilhos, níveis, amostragem, máscara e limites) muda pela API com `ETag`, `If-Match` e histórico, e vale em até 1 minuto em todos os papéis; a régua do catálogo é ativada sem reescrever o passado.
- **Spec 008, reprocessamento** ([specs/008-reprocessamento](specs/008-reprocessamento/spec.md)): pronta. `POST /api/v1/reprocessamentos` aceita um período dentro da retenção do corpo no log e uma régua do catálogo; o worker relê o período nos tópicos do MQD, valida com a régua pedida, guarda os resultados antigos em `resultados_substituidos` e grava os novos com o id do reprocessamento, sem amostras e sem alerta. `GET /api/v1/reprocessamentos/{id}` mostra o progresso e o IC por endpoint antes e depois.
- **Spec 009, retorno oficial e conciliação** ([specs/009-retorno-oficial-e-conciliacao](specs/009-retorno-oficial-e-conciliacao/spec.md)): pronta, com o formato provisório de PA02 (CSV, research R1). `POST /api/v1/retornos-oficiais` guarda o arquivo de tickets ou de IQD como veio, imutável e único por SHA-256; cada ticket liga aos erros internos do papel `SERVER` com o mesmo endpoint, campo e tipo, e o IR dos tickets entra na prévia. O IQD do mês roda a conciliação (`/api/v1/conciliacoes/{mes}`), com item de calibragem acima de 1 ponto no IC e item de investigação para ticket sem erro interno.
- **Spec 010, API do back-office** ([specs/010-api-do-back-office](specs/010-api-do-back-office/spec.md)): pronta. Toda rota de `/api/v1` exige o token, `X-Usuario` e `X-Perfil` (o `X-Correlation-Id` ausente é gerado); a busca do atendimento passa pela tabela `busca_validacoes`, e a busca por pseudônimo fica no histórico sem o hash; o corpo bruto, com a chave de implantação ligada, é só da engenharia, com justificativa e registro antes da leitura do log. O contrato sai em `/swagger/validador-mqd.yaml`, com o Swagger UI em `/swagger`.
- **Spec 011, paridade com o cliente oficial** ([specs/011-paridade-com-o-cliente-oficial](specs/011-paridade-com-o-cliente-oficial/spec.md)): pronta. O corpus de `tests/Paridade` (72 endpoints, 8.397 casos com mutações cegas) dá no Validador MQD o mesmo veredito, campo e tipo que o cliente oficial `v.2.3.3`, e o teste roda nos portões sem Go. Para regenerar o esperado, com Docker e Git: `bash tools/paridade/rodar-cliente-oficial.sh`. A primeira rodada alinhou ao oficial o campo de `required` e de campo a mais (o objeto pai) e o tipo errado (só `invalid_type`).
- **Spec 012, zoom da instituição** ([specs/012-zoom-da-instituicao](specs/012-zoom-da-instituicao/spec.md)): pronta. Para investigar a nota de um banco, a conformidade agrupa por família ou endpoint e traz os limiares, os erros recortam o mês e vêm do que mais tirou da nota para o que menos tirou, e os alertas filtram pela contraparte.
- **Spec 013, período das consultas** ([specs/013-periodo-das-consultas](specs/013-periodo-das-consultas/spec.md)): pronta. As instituições aceitam `de` e `ate` no lugar do mês, o detalhe do erro conta só o período pedido e a série da conformidade sai também por minuto, para o seletor de período do back-office.
- **Spec 014, instituição própria** ([specs/014-instituicao-propria](specs/014-instituicao-propria/spec.md)): pronta. Com `Mqd__Indicadores__InstituicaoPropria`, as respostas `CLIENT` da própria instituição (quando a coleta busca os dados dela) saem das outras instituições, do A4 e da lista de erros (RN58); a qualidade dela fica na prévia do IQD, pelo `SERVER`.
- **Todas as specs da [sequência](docs/07-gerenciamento/sequencia-de-specs.md) estão implementadas.**

## Como rodar no ambiente local

Sozinho, com o compose deste repositório (ingestor em `127.0.0.1:18090`, API em `127.0.0.1:18095`; o worker roda também o avaliador):

```bash
docker compose up -d --build
curl -s -H 'Authorization: Bearer token-de-servico-local' http://127.0.0.1:18095/api/v1/erros
```

Com tráfego do Simulador e do Coletor, no `open-finance-backoffice`, que monta a imagem a partir deste repositório:

```bash
SIMULADOR_PORTA=18080 docker compose --profile coletor up -d --build mqd-ingestor mqd-worker mqd-api
curl -s -H 'Authorization: Bearer token-de-servico-local' http://127.0.0.1:8095/api/v1/erros
```

Como ligar um defeito no Simulador e vê-lo no MQD: [quickstart da spec 003](specs/003-fatia-de-ponta-a-ponta/quickstart.md).

## Como rodar os portões

Os mesmos do CI: formatação, build com avisos como erro, specs, régua, testes com cobertura (100% no domínio, 80% no total), portão de cobertura e varredura de anonimato. Rodam num contêiner do SDK, porque o Windows pode bloquear as DLLs instrumentadas:

```bash
bash tools/portoes-no-docker.sh
```

A lista de termos proibidos fica fora do repositório, em `../.termos-proibidos.txt` ou no caminho de `MQD_TERMOS_PROIBIDOS`.

## Módulos da plataforma

| Módulo | Papel |
|---|---|
| Simulador | Faz o papel das outras instituições em homologação e injeta defeitos |
| Coletor | A biblioteca de captura mede o tráfego e envia ao ingestor de cada validador: corpo e metadados ao Validador MQD, só metadados ao Validador PCM |
| **Validador MQD** | Qualidade do conteúdo das respostas (este repositório) |
| Validador PCM | Métricas de desempenho e disponibilidade |
| Back-office | Login único, com os menus MQD, PCM e Coletor |

## Documentação

| Pasta | Conteúdo |
|---|---|
| [00-visao-geral](docs/00-visao-geral/) | [Termo de abertura](docs/00-visao-geral/termo-de-abertura.md), [personas](docs/00-visao-geral/personas.md), [premissas](docs/00-visao-geral/premissas.md) e [referências](docs/00-visao-geral/referencias.md) |
| [01-requisitos](docs/01-requisitos/) | [Requisitos](docs/01-requisitos/requisitos.md), [regras de negócio](docs/01-requisitos/regras-de-negocio.md), [glossário](docs/01-requisitos/glossario.md), [casos de uso](docs/01-requisitos/casos-de-uso/README.md), [Gherkin](docs/01-requisitos/gherkin/), [contrato de entrada](docs/01-requisitos/contrato-de-entrada.md), [confronto com a POC](docs/01-requisitos/confronto-com-a-poc.md) e [perguntas](docs/01-requisitos/perguntas.md) |
| [02-arquitetura](docs/02-arquitetura/c4/) | C4: [C1](docs/02-arquitetura/c4/C1-contexto.md), [C2](docs/02-arquitetura/c4/C2-conteineres.md), [C3](docs/02-arquitetura/c4/C3-componentes.md) e [C4](docs/02-arquitetura/c4/C4-codigo.md) |
| [03-design](docs/03-design/) | [Modelo de domínio](docs/03-design/classes/modelo-de-dominio.md) e [diagramas de sequência](docs/03-design/sequencia/README.md) |
| [04-dados](docs/04-dados/modelo-de-dados.md) | MER e modelo de dados |
| [05-adr](docs/05-adr/README.md) | Decisões de arquitetura |
| [openapi](openapi/validador-mqd.yaml) | Contrato OpenAPI 3.1 da API do Validador MQD para o back-office ([ADR-009](docs/05-adr/ADR-009-api-para-o-back-office.md)) |
| [06-testes](docs/06-testes/estrategia-de-testes.md) | Estratégia de testes |
| [07-gerenciamento](docs/07-gerenciamento/README.md) | Riscos, sequência de specs e insumo da constituição |

As specs do Spec Kit vão para `specs/NNN-*`, na ordem da [sequência de specs](docs/07-gerenciamento/sequencia-de-specs.md).
