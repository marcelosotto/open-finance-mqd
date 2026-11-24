# C3 — Componentes

Níveis: [C1 — Contexto](C1-contexto.md) · [C2 — Contêineres](C2-conteineres.md) · [C4 — Código](C4-codigo.md)

## Ingestor

Recebe os lotes da biblioteca de captura e grava no Kafka ([ADR-003](../../05-adr/ADR-003-ingestao.md)). Não valida o conteúdo do corpo.

```mermaid
flowchart LR
  lib["Biblioteca de captura"]
  subgraph ing["Ingestor"]
    i1["Autenticação<br/><small>mTLS ou token de serviço</small>"]
    i2["Limites<br/><small>5.000 eventos ou 5 MB · taxa por produtor</small>"]
    i3["Validador de envelope<br/><small>campos, tipos, GET 2XX, versão do contrato</small>"]
    i4["Publicador<br/><small>202 só depois de gravar</small>"]
    i1-->i2-->i3-->i4
  end
  lib -->|"POST /ingestao/v1/{eventType}"| i1
  i4 --> log[("Kafka")]
  i3 -.->|"aceitos e recusados"| ch[("ClickHouse<br/>log de ingestão")]
```

<!-- svg: 02-arquitetura--c4--C3-componentes--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C3-componentes--1.svg)</sub>

| Componente | Responsabilidade | Regras |
|---|---|---|
| Autenticação | Identifica o produtor; sem credencial, 401 | [RN11](../../01-requisitos/regras-de-negocio.md#rn11) |
| Limites | Tamanho do lote e taxa por produtor; 413 e 429 com `Retry-After` | [RN11](../../01-requisitos/regras-de-negocio.md#rn11) |
| Validador de envelope | Campos obrigatórios e tipos do [contrato](../../01-requisitos/contrato-de-entrada.md), `GET` 2XX e versão MAJOR aceita. Recusa por posição, sem derrubar o lote | [RN11](../../01-requisitos/regras-de-negocio.md#rn11), [RN12](../../01-requisitos/regras-de-negocio.md#rn12), [RN17](../../01-requisitos/regras-de-negocio.md#rn17) |
| Publicador | Grava no Kafka, com partição por `serverOrgId` e `endpoint`, e só então responde 202. Com o Kafka fora do ar, 503 | [RNF04](../../01-requisitos/requisitos.md#rnf04) |

## Worker de validação

Mostra o caminho de um evento, do log até o ClickHouse.

```mermaid
flowchart LR
  log[("Log")]

  subgraph pipeline["Pipeline do evento"]
    p1["Consumidor em lote<br/><small>lê N eventos ou T segundos</small>"]
    p2["Deduplicador<br/><small>eventId</small>"]
    p3["Seletor de régua<br/><small>template × versão</small>"]
    p4["Amostrador<br/><small>hash do interaction id</small>"]
    p5["Validador de schema<br/><small>duas passadas</small>"]
    p6["Regras da resposta<br/><small>cabeçalho, janela de datas</small>"]
    p7["Normalizador de erros<br/><small>caminho, tipo oficial, agrupamento</small>"]
    p8["Mascarador"]
    p9["Limitador de amostras"]
    p10["Gravador em lote<br/><small>confirma o offset depois</small>"]
    p1-->p2-->p3-->p4-->p5-->p6-->p7-->p8-->p9-->p10
  end
  log --> p1

  pag["Regras entre páginas"]
  reg["Catálogo de réguas"]
  cfg["Configuração"]
  red[("Redis")]
  ch[("ClickHouse")]

  p1 -.->|"paginacao.concluida"| pag --> p8
  p2-.->red
  p3-.->reg
  p4-.->cfg
  p8-.->cfg
  p9-.->red
  p10-.->ch
```

<!-- svg: 02-arquitetura--c4--C3-componentes--2.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C3-componentes--2.svg)</sub>

| Componente | Responsabilidade | Regras |
|---|---|---|
| Consumidor em lote | Lê do log por partição e confirma o offset só depois da gravação | [RNF04](../../01-requisitos/requisitos.md#rnf04) |
| Deduplicador | Descarta o `eventId` já processado | [RN13](../../01-requisitos/regras-de-negocio.md#rn13) |
| Catálogo de réguas | Gera e carrega os schemas, com hash, avisos e equivalência de tipos de erro | [RN01](../../01-requisitos/regras-de-negocio.md#rn01) a [RN09](../../01-requisitos/regras-de-negocio.md#rn09) |
| Seletor de régua | Escolhe o schema pela régua ativa ou pela régua pedida no reprocessamento | [RN06](../../01-requisitos/regras-de-negocio.md#rn06), [RN76](../../01-requisitos/regras-de-negocio.md#rn76) |
| Amostrador | Decide se valida, de forma determinística | [RN28](../../01-requisitos/regras-de-negocio.md#rn28) |
| Validador de schema | Primeira passada de sim ou não; lista detalhada só quando reprova; nunca lança | [RN20](../../01-requisitos/regras-de-negocio.md#rn20), [RN26](../../01-requisitos/regras-de-negocio.md#rn26) |
| Regras da resposta | `x-fapi-interaction-id` e janela de datas | [RN30](../../01-requisitos/regras-de-negocio.md#rn30), [RN31](../../01-requisitos/regras-de-negocio.md#rn31) |
| Regras entre páginas | `totalRecords` e `transactionId` repetido | [RN35](../../01-requisitos/regras-de-negocio.md#rn35) a [RN37](../../01-requisitos/regras-de-negocio.md#rn37) |
| Normalizador de erros | Descarta `if`, normaliza o caminho, traduz para o tipo oficial e agrupa | [RN21](../../01-requisitos/regras-de-negocio.md#rn21) a [RN25](../../01-requisitos/regras-de-negocio.md#rn25) |
| Mascarador | Mascara o valor de exemplo e o payload | [RN40](../../01-requisitos/regras-de-negocio.md#rn40) a [RN42](../../01-requisitos/regras-de-negocio.md#rn42) |
| Limitador de amostras | Cota por erro e hora, no ambiente | [RN43](../../01-requisitos/regras-de-negocio.md#rn43) |
| Gravador em lote | Insere em lotes grandes nas três tabelas | [ADR-004](../../05-adr/ADR-004-clickhouse-e-estado.md) |

Cada etapa é uma porta testável sozinha. Uma falha numa resposta vira `validator_error` e não para o lote.

## Avaliador

```mermaid
flowchart LR
  ch[("ClickHouse<br/>agregados")]
  est[("Banco de estado")]
  ciclo["Ciclo de vida dos erros"]
  ind["Indicadores e prévia do IQD"]
  gat["Gatilhos de alerta"]
  not["Notificador"]
  saude["Saúde do cliente oficial"]
  canal["Painel, chat do time e<br/>ferramenta de incidentes"]

  ch --> ciclo --> est
  ch --> ind --> gat
  saude --> ind
  ciclo --> gat --> est
  gat --> not --> canal
```

<!-- svg: 02-arquitetura--c4--C3-componentes--3.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C3-componentes--3.svg)</sub>

| Componente | Responsabilidade | Regras |
|---|---|---|
| Ciclo de vida dos erros | Novo, ativo, resolvido (com tráfego) e reaberto | [RN60](../../01-requisitos/regras-de-negocio.md#rn60) a [RN62](../../01-requisitos/regras-de-negocio.md#rn62) |
| Indicadores e prévia | IC, cobertura, conformidade ampliada, IQF e IQD | [RN50](../../01-requisitos/regras-de-negocio.md#rn50) a [RN57](../../01-requisitos/regras-de-negocio.md#rn57) |
| Saúde do cliente oficial | Lê as métricas do cliente oficial (Prometheus), quando disponíveis: dias com relatório e disponibilidade, para estimar o FC. Sem métricas, o FC fica "não informado" | [RN73](../../01-requisitos/regras-de-negocio.md#rn73) |
| Gatilhos de alerta | A2 e A5 a cada 5 minutos; A1, A3 e A4 a cada hora. Deduplicação e encerramento automático | [RN65](../../01-requisitos/regras-de-negocio.md#rn65) a [RN68](../../01-requisitos/regras-de-negocio.md#rn68) |
| Notificador | Envia pelo nível: informativo só no painel; amarelo também no chat do time; vermelho também na ferramenta de incidentes, com cópia para conformidade quando há impacto regulatório | [RN69](../../01-requisitos/regras-de-negocio.md#rn69) |

## API do Validador MQD

Atende ao menu MQD do back-office comum da plataforma, só pelo BFF ([PA09](../../01-requisitos/perguntas.md#pa09), [ADR-009](../../05-adr/ADR-009-api-para-o-back-office.md)). O contrato está em [`openapi/validador-mqd.yaml`](../../../openapi/validador-mqd.yaml).

| Módulo | Responsabilidade | Regras |
|---|---|---|
| Acesso e histórico | Token de serviço ou mTLS, cabeçalhos do BFF, `ETag` e `If-Match`, `problem+json` | [RN82](../../01-requisitos/regras-de-negocio.md#rn82), [RN83](../../01-requisitos/regras-de-negocio.md#rn83) |
| Busca | Por pseudônimo, `consentId` ou `fapiInteractionId`, na tabela `busca_validacoes` | [RN84](../../01-requisitos/regras-de-negocio.md#rn84), [RNF14](../../01-requisitos/requisitos.md#rnf14) |
| Corpo | Mascarado em memória a partir da amostra ou do log; bruto desligado por chave de implantação | [RN45](../../01-requisitos/regras-de-negocio.md#rn45), [RN46](../../01-requisitos/regras-de-negocio.md#rn46) |
| Leitura | Visão geral, instituições, endpoints, campos, novos e resolvidos, respostas por `trace_id` e régua em uso. Lê os agregados; as tabelas cruas, só no detalhe | [RF08](../../01-requisitos/requisitos.md#rf08), [RF11](../../01-requisitos/requisitos.md#rf11) |
| Prévia | IQD do mês por família | [RF07](../../01-requisitos/requisitos.md#rf07) |
| Régua | Gerar, comparar e ativar | [RF02](../../01-requisitos/requisitos.md#rf02) |
| Configuração | Limiares, amostragem, máscara, retenção e gatilhos, com histórico | [RN80](../../01-requisitos/regras-de-negocio.md#rn80), [RN81](../../01-requisitos/regras-de-negocio.md#rn81) |
| Retorno oficial | Carga de tickets e IQD e conciliação | [RN70](../../01-requisitos/regras-de-negocio.md#rn70) a [RN72](../../01-requisitos/regras-de-negocio.md#rn72) |
| Reprocessamento | Pede, acompanha e compara | [RN76](../../01-requisitos/regras-de-negocio.md#rn76) |
| Evidência | Exporta | [RN74](../../01-requisitos/regras-de-negocio.md#rn74) |
