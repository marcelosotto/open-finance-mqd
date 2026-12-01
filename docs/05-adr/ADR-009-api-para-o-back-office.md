# ADR-009: API do Validador MQD para o back-office

**Status:** Aceito em 01/12/2026 pelo staff de engenharia. A gravação de pseudônimos e o acesso ao corpo bruto dependem do jurídico ([PA04](../01-requisitos/perguntas.md#pa04)).
**Data:** 2026-11-23

Relacionados: [contrato OpenAPI](../../openapi/validador-mqd.yaml) · [C2](../02-arquitetura/c4/C2-conteineres.md) · [C3](../02-arquitetura/c4/C3-componentes.md#api-do-validador-mqd) · [modelo de dados](../04-dados/modelo-de-dados.md)

## Contexto
As telas do Validador MQD ficam no back-office comum da plataforma, dentro do portal interno da instituição ([PA09](../01-requisitos/perguntas.md#pa09)). Um BFF único fica na frente das APIs de cada módulo, com três perfis: atendimento, configuracao e engenharia. O back-office pediu ao Validador MQD uma lista de APIs: os pedidos T-01 a T-11, que valem para todos os módulos, e M-01 a M-15, só do MQD. A lista está no repositório `open-finance-backoffice`, em `docs/01-requisitos/apis-necessarias-dos-modulos.md`, e o contrato do BFF está em `openapi/bff.yaml`. As rotas pedidas são proposta, e o módulo decide o caminho final.

Dois pedidos mudam regras do Validador MQD:
- **M-01:** gravar `documentHash`, `accountHash`, `hmacKeyVersion` e `consentId` em `validacoes`. Hoje a [RN17](../01-requisitos/regras-de-negocio.md#rn17) diz que o pseudônimo não é gravado.
- **M-06:** devolver o corpo sem máscara. Hoje só o ingestor e os consumidores leem o corpo bruto ([RN44](../01-requisitos/regras-de-negocio.md#rn44), [ADR-006](ADR-006-mascaramento-antes-de-gravar.md)).

## Decisão
- **Um contrato OpenAPI 3.1** em [`openapi/validador-mqd.yaml`](../../openapi/validador-mqd.yaml), versionado neste repositório, com Swagger UI publicada pelo próprio módulo em `/swagger`.
- **Só o BFF chama** a API, por token de serviço ou mTLS interno; no ambiente local, um token de teste fixo. A API confia no perfil que o BFF manda e não repete a matriz de permissões. A exceção é o corpo bruto, que exige `X-Perfil: engenharia` ([RN82](../01-requisitos/regras-de-negocio.md#rn82), [RN46](../01-requisitos/regras-de-negocio.md#rn46)).
- **Auditoria nas duas pontas:** o histórico do módulo grava `X-Correlation-Id`, `X-Usuario`, `X-Perfil` e, nas escritas, `X-Motivo`, `X-Aprovador` e `X-Proposta-Id`, com o antes e o depois ([RN82](../01-requisitos/regras-de-negocio.md#rn82)).
- **Concorrência otimista:** `ETag` em todo item de configuração, régua e alerta. Toda escrita exige `If-Match`: versão mudou, 412; sem o cabeçalho, 428 ([RN83](../01-requisitos/regras-de-negocio.md#rn83)).
- **Formato:** erros em `problem+json`, paginação por cursor e tempo em UTC. Os campos que vêm do contrato de entrada mantêm o nome dele; os demais ficam em português.
- **Pseudônimo gravado (aceito, pendente do jurídico).** `validacoes` passa a guardar `document_hash`, `account_hash`, `hmac_key_version` e `consent_id` ([RN17](../01-requisitos/regras-de-negocio.md#rn17), [RN18](../01-requisitos/regras-de-negocio.md#rn18)):
  - a gravação fica atrás de uma chave de implantação, desligada em produção até o jurídico aprovar e ligada no ambiente local, com a chave falsa;
  - a retenção é a de `validacoes`, 90 dias;
  - a busca usa uma tabela própria ordenada pela chave da busca, e não só um índice bloom filter, para caber em 1 s no p95 ([RNF14](../01-requisitos/requisitos.md#rnf14)).
- **Posição no log (aceito).** `validacoes` guarda tópico, partição e offset, ou o `bodyRef` do claim check, para achar o corpo enquanto ele existe.
- **Corpo mascarado sob demanda (aceito).** A API devolve a amostra, se existir, ou lê o corpo do log e mascara em memória, sem gravar. Depois da retenção, 410 ([RN45](../01-requisitos/regras-de-negocio.md#rn45)).
- **Corpo bruto (aceito, desligado).** A rota existe, mas responde 403 até o jurídico aprovar, por chave de implantação e não pela configuração do back-office. Ligada, ela grava o acesso no histórico antes de ler o log ([RN46](../01-requisitos/regras-de-negocio.md#rn46)).
- **Leitura do Kafka pela API.** A API do Validador MQD já lê os tópicos do MQD para o reprocessamento. Agora ela também lê um offset pontual para o corpo, com a mesma ACL ([ADR-003](ADR-003-ingestao.md)).

## Resposta a cada pedido
| Pedido | Situação | O que muda em relação ao pedido |
|---|---|---|
| T-01 OpenAPI 3.1 e Swagger UI | ✅ Aceito | — |
| T-02 Só o BFF, por token de serviço ou mTLS | ✅ Aceito | O mecanismo final depende do time de infraestrutura ([PA12](../01-requisitos/perguntas.md#pa12)) |
| T-03 Cabeçalhos no histórico | ✅ Aceito | `X-Motivo` é obrigatório nas escritas; `X-Aprovador` e `X-Proposta-Id` são opcionais, porque nem toda escrita passa por aprovação |
| T-04 `ETag` e `If-Match` | ✅ Aceito | Também no reconhecimento de alerta e na ativação de régua |
| T-05 `problem+json` | ✅ Aceito | — |
| T-06 Cursor | ✅ Aceito | — |
| T-07 UTC, `de` incluso e `ate` excluso | ✅ Aceito | — |
| T-08 Pseudônimo só no corpo de `POST`, sem log | ✅ Aceito | A consulta fica no histórico com quem buscou, o tipo de critério e quantas linhas voltaram, sem o hash ([RN84](../01-requisitos/regras-de-negocio.md#rn84)) |
| T-09 1 s no p95 em 90 dias | ✅ Aceito como meta | Medido no teste de carga; o volume ainda é desconhecido ([PA07](../01-requisitos/perguntas.md#pa07)) |
| T-10 `/saude/vivo` e `/saude/pronto` | ✅ Aceito | `pronto` confere ClickHouse, MongoDB e Kafka |
| T-11 Nomes oficiais | ✅ Aceito | O MQD não tem `processTimespan`, `timeToFirstByte`, `additionalInfo` nem `errorCodes`, que são de `chamada.capturada` |
| M-01 Gravar pseudônimos e `consentId` | ✅ Aceito, pendente do jurídico | Gravação atrás de chave de implantação; busca por tabela ordenada pela chave, não só por bloom filter. O `accountHash` chega desde o contrato de envio 0.5.0 do Coletor, só na família Contas. O critério só responde 422 (`criterio-indisponivel`) com a gravação de pseudônimos desligada |
| M-02 Posição no log | ✅ Aceito | Inclui o `bodyRef` quando há claim check |
| M-03 `POST /api/v1/validacoes/consultas` | ✅ Aceito | Na resposta, `family`, `apiVersion`, `clientOrgId` e `serverOrgId` no lugar de `familia`, `versaoApi` e `contraparte` (T-11). Inclui `consentId` |
| M-04 `GET /api/v1/validacoes/{fapiInteractionId}` | ✅ Aceito | `role` opcional; se o mesmo id existir nos dois papéis, 409 sem ele |
| M-05 `GET /api/v1/respostas/{fapiInteractionId}/corpo` | ✅ Aceito | — |
| M-06 `POST /api/v1/respostas/{fapiInteractionId}/corpo-bruto` | ✅ Aceito, desligado | `usuario` sai do corpo e vem de `X-Usuario`. Exige `X-Perfil: engenharia` |
| M-07 a M-11 | ✅ Aceito | Filtro `familia` vira `family` |
| M-12 Configuração | ✅ Aceito | Seção nova `retencao`, só leitura: `PUT` responde 405, porque a retenção muda por implantação depois do jurídico |
| M-13 Réguas | ✅ Aceito | — |
| M-14 Endpoints não suportados e saúde | ✅ Aceito, com rota mudada | `GET /api/v1/saude` virou `GET /api/v1/indicadores/saude`, para não confundir com as sondas de T-10 |
| M-15 Retornos oficiais e reprocessamentos | ✅ Aceito | O reprocessamento leva o motivo em `X-Motivo`, não no corpo |

Nenhum pedido foi recusado.

## Alternativas consideradas
- **Não gravar o pseudônimo e buscar no Kafka:** a busca ficaria limitada a 7 dias e seria lenta, e o atendimento precisa de 90 dias.
- **Só um índice bloom filter em `validacoes`:** ajuda a pular blocos, mas a tabela é ordenada por papel, contraparte e endpoint. Em 90 dias de tráfego, o p95 de 1 s fica em risco.
- **Gravar o corpo mascarado de toda resposta, para o M-05:** contraria a regra de não guardar o payload de resposta válida e aumenta muito o armazenamento.
- **Ligar o corpo bruto pela configuração do back-office:** quem usa o acesso não pode ser quem o liga. Por isso a chave é de implantação.

## Consequências
- O pseudônimo do cliente passa a existir no ClickHouse por 90 dias, quando a chave for ligada. É dado pessoal pseudonimizado, e o jurídico precisa aprovar ([PA04](../01-requisitos/perguntas.md#pa04), [R14](../07-gerenciamento/riscos.md)).
- A API do Validador MQD lê os tópicos do MQD, que têm o corpo bruto. A ACL do Kafka precisa incluir a API ([R10](../07-gerenciamento/riscos.md)).
- O teste de varredura de dado pessoal ([RNF08](../01-requisitos/requisitos.md#rnf08)) passa a cobrir as respostas da API, menos a do corpo bruto.
- Uma mudança de rota ou de campo sobe a versão do contrato. O BFF precisa acompanhar as mudanças da tabela acima.
