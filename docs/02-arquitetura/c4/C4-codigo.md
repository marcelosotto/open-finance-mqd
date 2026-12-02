# C4 — Código

Níveis: [C1 — Contexto](C1-contexto.md) · [C2 — Contêineres](C2-conteineres.md) · [C3 — Componentes](C3-componentes.md)

O desenho alvo das classes do worker de validação e do Avaliador, que é onde estão as regras. Ainda não há código: os nomes são a proposta para as specs. As classes do domínio não dependem de broker, banco nem relógio do sistema. Tudo isso entra por interfaces ([ADR-001](../../05-adr/ADR-001-backend-dotnet-10.md)).

## Projetos

| Projeto | Conteúdo | Depende de |
|---|---|---|
| `Mqd.Dominio` | Entidades, objetos de valor, regras e cálculo dos indicadores | — |
| `Mqd.Regua` | Leitura das specs, conversão para JSON Schema, hash e equivalência de tipos de erro | `Mqd.Dominio`, leitor OpenAPI, biblioteca de JSON Schema |
| `Mqd.Validacao` | Pipeline do evento: amostragem, validação, regras, normalização, máscara | `Mqd.Dominio`, `Mqd.Regua` |
| `Mqd.Ingestor` | Endpoint `POST /ingestao/v1/{eventType}`: autenticação, envelope, limites e gravação no Kafka | `Mqd.Dominio` (contrato), cliente do broker, ClickHouse (log de ingestão) |
| `Mqd.Ingestao` | Consumidor do log, deduplicação e gravação em lote | `Mqd.Validacao`, cliente do broker, ClickHouse, Redis |
| `Mqd.Avaliacao` | Ciclo de vida, prévia do IQD e alertas | `Mqd.Dominio`, ClickHouse, banco de estado |
| `Mqd.Api` | API de leitura, configuração, retorno oficial e reprocessamento | todos |

## Núcleo de validação

```mermaid
classDiagram
  direction LR

  class EventoResposta {
    +Guid eventId
    +Role role
    +Source source
    +string environment
    +string clientOrgId
    +string serverOrgId
    +EndpointTemplate endpoint
    +string apiVersion
    +string family
    +string frequencyClass
    +string fapiInteractionId
    +string receivedFapiInteractionId
    +string correlationId
    +string query
    +DateTime timestamp
    +int page
    +ReadOnlyMemory~byte~ body
    +string Contraparte()
  }

  class IReguaAtiva {
    <<interface>>
    +SchemaDeEndpoint? Buscar(EndpointTemplate, string versaoApi)
    +IdDaRegua id
  }
  class Regua {
    +IdDaRegua id
    +string commitDasSpecs
    +IReadOnlyList~AvisoDeConversao~ avisos
    +SchemaDeEndpoint? Buscar(EndpointTemplate, string versaoApi)
  }
  class SchemaDeEndpoint {
    +EndpointTemplate endpoint
    +string versaoApi
    +string versaoSpec
    +string schemaHash
    +bool noEscopoOficial
    +JsonSchema schema
  }
  class ConversorOpenApi {
    +Regua Gerar(string commit, IEnumerable~DocumentoOpenApi~ specs)
  }
  class EquivalenciaDeTipos {
    +string TipoOficial(string palavraChave)
  }

  class IAmostrador {
    <<interface>>
    +bool DeveValidar(EventoResposta)
  }
  class AmostradorPorHash

  class ValidadorDeResposta {
    +ResultadoDaValidacao Validar(EventoResposta)
  }
  class IValidadorDeSchema {
    <<interface>>
    +bool Passa(JsonElement, SchemaDeEndpoint)
    +IReadOnlyList~FalhaBruta~ Detalhar(JsonElement, SchemaDeEndpoint)
  }
  class IRegraDaResposta {
    <<interface>>
    +OrigemDaRegra origem
    +IEnumerable~ErroDeQualidade~ Avaliar(EventoResposta, JsonElement)
  }
  class RegraInteractionId
  class RegraJanelaDeDatas

  class NormalizadorDeErros {
    +IReadOnlyList~ErroDeQualidade~ Normalizar(IEnumerable~FalhaBruta~)
  }
  class CaminhoNormalizado {
    +string valor
    +static CaminhoNormalizado De(string instancePath)
  }
  class Mascarador {
    +string MascararValor(string atributo, JsonElement valor)
    +string MascararPayload(JsonElement corpo)
  }

  class ResultadoDaValidacao {
    +Resultado resultado
    +MotivoNaoValidado? motivo
    +IReadOnlyList~ErroDeQualidade~ erros
    +int registros
    +long custoMicros
    +string schemaHash
    +string? payloadMascarado
    +bool TemErroDeSchema()
  }
  class ErroDeQualidade {
    +OrigemDaRegra origem
    +CaminhoNormalizado campo
    +string tipoOficial
    +string palavraChave
    +int ocorrencias
    +string caminhoDeExemplo
    +string valorMascarado
    +string esperado
  }

  ValidadorDeResposta --> IReguaAtiva
  ValidadorDeResposta --> IAmostrador
  ValidadorDeResposta --> IValidadorDeSchema
  ValidadorDeResposta --> "*" IRegraDaResposta
  ValidadorDeResposta --> NormalizadorDeErros
  ValidadorDeResposta --> Mascarador
  ValidadorDeResposta ..> ResultadoDaValidacao : cria
  IReguaAtiva <|.. Regua
  Regua "1" *-- "*" SchemaDeEndpoint
  ConversorOpenApi ..> Regua : gera
  NormalizadorDeErros --> EquivalenciaDeTipos
  NormalizadorDeErros ..> CaminhoNormalizado
  IAmostrador <|.. AmostradorPorHash
  IRegraDaResposta <|.. RegraInteractionId
  IRegraDaResposta <|.. RegraJanelaDeDatas
  ResultadoDaValidacao "1" *-- "*" ErroDeQualidade
```

<!-- svg: 02-arquitetura--c4--C4-codigo--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C4-codigo--1.svg)</sub>

| Classe | Regras que implementa |
|---|---|
| `ConversorOpenApi` | [RN01](../../01-requisitos/regras-de-negocio.md#rn01) a [RN05](../../01-requisitos/regras-de-negocio.md#rn05) |
| `Regua.Buscar` | [RN06](../../01-requisitos/regras-de-negocio.md#rn06), [RN07](../../01-requisitos/regras-de-negocio.md#rn07), [RN16](../../01-requisitos/regras-de-negocio.md#rn16) |
| `AmostradorPorHash` | [RN28](../../01-requisitos/regras-de-negocio.md#rn28) |
| `ValidadorDeResposta` | [RN20](../../01-requisitos/regras-de-negocio.md#rn20), [RN26](../../01-requisitos/regras-de-negocio.md#rn26), [RN27](../../01-requisitos/regras-de-negocio.md#rn27). Nunca lança: uma exceção interna vira `validator_error` |
| `NormalizadorDeErros` | [RN21](../../01-requisitos/regras-de-negocio.md#rn21), [RN22](../../01-requisitos/regras-de-negocio.md#rn22), [RN24](../../01-requisitos/regras-de-negocio.md#rn24), [RN25](../../01-requisitos/regras-de-negocio.md#rn25) |
| `RegraInteractionId`, `RegraJanelaDeDatas` | [RN30](../../01-requisitos/regras-de-negocio.md#rn30), [RN31](../../01-requisitos/regras-de-negocio.md#rn31) |
| `Mascarador` | [RN40](../../01-requisitos/regras-de-negocio.md#rn40) a [RN42](../../01-requisitos/regras-de-negocio.md#rn42) |

## Regras entre páginas

```mermaid
classDiagram
  class EventoPaginacao {
    +Guid eventId
    +string correlationId
    +string firstFapiInteractionId
    +IReadOnlyList~ResumoDePagina~ pages
  }
  class ResumoDePagina {
    +int page
    +string fapiInteractionId
    +int records
    +long? totalRecordsDeclared
    +IReadOnlyList~string~ recordIds
  }
  class IRegraEntrePaginas {
    <<interface>>
    +IEnumerable~ErroDeQualidade~ Avaliar(EventoPaginacao)
  }
  class RegraTotalRecords
  class RegraTransactionIdRepetido

  EventoPaginacao "1" *-- "*" ResumoDePagina
  IRegraEntrePaginas <|.. RegraTotalRecords
  IRegraEntrePaginas <|.. RegraTransactionIdRepetido
  IRegraEntrePaginas ..> EventoPaginacao
```

<!-- svg: 02-arquitetura--c4--C4-codigo--2.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C4-codigo--2.svg)</sub>

Implementam [RN35](../../01-requisitos/regras-de-negocio.md#rn35) a [RN37](../../01-requisitos/regras-de-negocio.md#rn37).

## Ingestão e gravação

```mermaid
classDiagram
  class ConsumidorEmLote {
    +Task ExecutarAsync(CancellationToken)
  }
  class ILogDeEventos {
    <<interface>>
    +IAsyncEnumerable~LoteDeEventos~ Ler(GrupoDeConsumo, Posicao inicio)
    +Task Confirmar(Posicao)
  }
  class IDeduplicador {
    <<interface>>
    +bool JaVisto(Guid eventId)
  }
  class ICotaDeAmostras {
    <<interface>>
    +bool Reservar(ChaveDeAmostra, DateTime hora)
  }
  class IGravadorDeResultados {
    <<interface>>
    +Task GravarAsync(IReadOnlyList~ResultadoDaValidacao~)
  }
  class GravadorClickHouse
  class LogKafka
  class IRelogio {
    <<interface>>
    +DateTime Agora
  }

  ConsumidorEmLote --> ILogDeEventos
  ConsumidorEmLote --> IDeduplicador
  ConsumidorEmLote --> ICotaDeAmostras
  ConsumidorEmLote --> IGravadorDeResultados
  ConsumidorEmLote --> IRelogio
  ILogDeEventos <|.. LogKafka
  IGravadorDeResultados <|.. GravadorClickHouse
```

<!-- svg: 02-arquitetura--c4--C4-codigo--3.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C4-codigo--3.svg)</sub>

- `Confirmar` só roda depois de `GravarAsync` dar certo. Se cair entre os dois, o lote é relido, e o deduplicador e a chave da tabela evitam duplicar ([RNF04](../../01-requisitos/requisitos.md#rnf04)).
- O reprocessamento usa o mesmo `ConsumidorEmLote`, com um grupo de consumo próprio, uma posição inicial por data e a régua escolhida no lugar de `IReguaAtiva` ([RN76](../../01-requisitos/regras-de-negocio.md#rn76)).
- `ILogDeEventos` tem uma implementação, `LogKafka` ([PA05](../../01-requisitos/perguntas.md#pa05)). A interface fica para os testes.

## Avaliação

```mermaid
classDiagram
  class CalculadoraDeIndicadores {
    +decimal IC(ContagemDaJanela)
    +decimal Cobertura(ContagemDaJanela)
    +decimal ConformidadeAmpliada(ContagemDaJanela)
  }
  class PreviaDoIqd {
    +MesCivil mes
    +IReadOnlyList~IndiceDaFamilia~ familias
    +decimal Iqd()
    +Classificacao Classificar()
  }
  class IndiceDaFamilia {
    +string familia
    +decimal ic
    +decimal? ir
    +decimal? fc
    +decimal ia
    +decimal Iqf()
  }
  class ErroRastreado {
    +ChaveDoErro chave
    +EstadoDoErro estado
    +DateTime primeiraVez
    +DateTime ultimaVez
    +string primeiraEvidencia
    +void Registrar(DateTime, string traceId)
    +void AvaliarResolucao(DateTime agora, int respostasNoIntervalo)
  }
  class Alerta {
    +Gatilho gatilho
    +ChaveDoAlerta chave
    +EstadoDoAlerta estado
    +Evidencia evidencia
    +int janelasNormais
    +void Atualizar(Evidencia)
    +void Reconhecer(string autor)
    +void RegistrarJanelaNormal()
  }
  class AvaliadorDeGatilhos {
    +IEnumerable~Alerta~ Avaliar(JanelaAgregada, IReadOnlyList~Alerta~ abertos)
  }

  PreviaDoIqd "1" *-- "*" IndiceDaFamilia
  AvaliadorDeGatilhos ..> Alerta
  AvaliadorDeGatilhos --> CalculadoraDeIndicadores
```

<!-- svg: 02-arquitetura--c4--C4-codigo--4.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C4-codigo--4.svg)</sub>

| Classe | Regras |
|---|---|
| `CalculadoraDeIndicadores` | [RN50](../../01-requisitos/regras-de-negocio.md#rn50) a [RN52](../../01-requisitos/regras-de-negocio.md#rn52), [RN56](../../01-requisitos/regras-de-negocio.md#rn56) |
| `PreviaDoIqd`, `IndiceDaFamilia` | [RN53](../../01-requisitos/regras-de-negocio.md#rn53), [RN54](../../01-requisitos/regras-de-negocio.md#rn54). `Iqf()` usa 1 para IR ou FC nulos e marca o aviso |
| `ErroRastreado` | [RN60](../../01-requisitos/regras-de-negocio.md#rn60) a [RN62](../../01-requisitos/regras-de-negocio.md#rn62) |
| `Alerta`, `AvaliadorDeGatilhos` | [RN65](../../01-requisitos/regras-de-negocio.md#rn65) a [RN68](../../01-requisitos/regras-de-negocio.md#rn68) |

As razões e os índices usam `decimal`, para que a prévia não fique diferente do oficial por arredondamento. A regra de arredondamento do oficial não foi encontrada. Até lá, a prévia mostra 3 casas e não arredonda nos passos intermediários.
