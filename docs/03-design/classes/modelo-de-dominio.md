# Modelo de domínio

Relacionados: [glossário](../../01-requisitos/glossario.md) · [modelo de dados](../../04-dados/modelo-de-dados.md) · [C4 — Código](../../02-arquitetura/c4/C4-codigo.md)

```mermaid
classDiagram
  class Regua {
    id
    commitDasSpecs
    versaoClienteOficial
    ativa
    ativadaEm
    avisos
  }
  class SchemaDeEndpoint {
    endpoint
    versaoApi
    versaoSpec
    schemaHash
    familia
    noEscopoOficial
    quantidadeDeRegras
  }
  class Resposta {
    traceId
    role
    source
    contraparte
    endpoint
    timestamp
    resultado
    motivoNaoValidado
    registros
  }
  class ErroNaResposta {
    origemDaRegra
    campo
    tipoOficial
    palavraChave
    ocorrencias
    valorMascarado
    esperado
  }
  class Amostra {
    payloadMascarado
    hora
  }
  class Paginacao {
    correlationId
    firstFapiInteractionId
    paginas
  }
  class ErroDeQualidade {
    role
    contraparte
    endpoint
    origemDaRegra
    campo
    tipoOficial
    estado
    primeiraVez
    ultimaVez
    primeiraEvidencia
  }
  class Alerta {
    gatilho
    estado
    evidencia
    abertoEm
    encerradoEm
  }
  class PreviaDoIqd {
    mes
    iqd
    classificacao
  }
  class IndiceDaFamilia {
    familia
    ic
    ir
    fc
    ia
    iqf
  }
  class RetornoOficial {
    tipo
    periodo
    arquivoOriginal
    registradoPor
  }
  class Ticket {
    codigo
    endpoint
    campo
    tipo
    prazo
    resolvidoEm
  }
  class Conciliacao {
    mes
    diferencaIc
    diferencaIqd
  }
  class ItemDeCalibragem {
    familia
    motivo
    situacao
  }
  class Reprocessamento {
    periodo
    reguaUsada
    situacao
    progresso
  }
  class Configuracao {
    limiares
    amostragem
    atributosMascarados
    retencao
    gatilhos
  }

  Regua "1" *-- "*" SchemaDeEndpoint
  SchemaDeEndpoint "1" --> "*" Resposta : validou
  Resposta "1" *-- "*" ErroNaResposta
  Resposta "1" --> "0..1" Amostra
  Paginacao "1" --> "*" Resposta : páginas
  Paginacao "1" --> "*" ErroNaResposta : regras entre páginas
  ErroNaResposta "*" --> "1" ErroDeQualidade : alimenta
  ErroDeQualidade "1" --> "*" Alerta : dispara
  PreviaDoIqd "1" *-- "*" IndiceDaFamilia
  RetornoOficial "1" *-- "*" Ticket
  Ticket "*" --> "0..1" ErroDeQualidade : equivale
  Conciliacao "1" --> "1" PreviaDoIqd
  Conciliacao "1" --> "1" RetornoOficial
  Conciliacao "1" --> "*" ItemDeCalibragem
  Reprocessamento "*" --> "1" Regua
```

<!-- svg: 03-design--classes--modelo-de-dominio--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/03-design--classes--modelo-de-dominio--1.svg)</sub>

**Agregados:**
- `Regua`, com os seus schemas.
- `Resposta`, com os erros e a amostra. Imutável depois de gravada, e só substituída por reprocessamento.
- `ErroDeQualidade`.
- `Alerta`.
- `RetornoOficial`, com os tickets. Imutável.
- `Conciliacao`.
- `Configuracao`, versionada, com histórico.

## Máquinas de estados

### Resultado da resposta
```mermaid
stateDiagram-v2
  [*] --> recebida
  recebida --> not_validated : no_schema, not_json, sampled_out, body_too_large, validator_error
  recebida --> valid : sem erro
  recebida --> invalid : ao menos um erro
  valid --> substituida : reprocessamento
  invalid --> substituida : reprocessamento
  not_validated --> substituida : reprocessamento
  substituida --> [*]
```

<!-- svg: 03-design--classes--modelo-de-dominio--2.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/03-design--classes--modelo-de-dominio--2.svg)</sub>
O resultado não muda depois de gravado. O reprocessamento grava um resultado novo e marca o antigo como substituído ([RN76](../../01-requisitos/regras-de-negocio.md#rn76)).

### Ciclo de vida do erro
```mermaid
stateDiagram-v2
  [*] --> novo : primeira ocorrência
  novo --> ativo : depois de 24 h
  novo --> resolvido : sem ocorrência por 24 h, com tráfego
  ativo --> resolvido : sem ocorrência por 24 h, com tráfego
  resolvido --> reaberto : nova ocorrência
  reaberto --> resolvido : sem ocorrência por 24 h, com tráfego
```

<!-- svg: 03-design--classes--modelo-de-dominio--3.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/03-design--classes--modelo-de-dominio--3.svg)</sub>
Ficar sem tráfego não muda o estado ([RN61](../../01-requisitos/regras-de-negocio.md#rn61)).

### Alerta
```mermaid
stateDiagram-v2
  [*] --> aberto : gatilho A1 a A5
  aberto --> aberto : gatilho de novo (atualiza a evidência)
  aberto --> reconhecido : pessoa reconhece
  aberto --> encerrado : 2 janelas normais
  reconhecido --> encerrado : 2 janelas normais
  encerrado --> [*]
```

<!-- svg: 03-design--classes--modelo-de-dominio--4.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/03-design--classes--modelo-de-dominio--4.svg)</sub>

### Reprocessamento
```mermaid
stateDiagram-v2
  [*] --> pedido
  pedido --> recusado : fora da retenção do log
  pedido --> em_andamento
  em_andamento --> concluido
  em_andamento --> falhou
  falhou --> em_andamento : retomar do último offset
  concluido --> [*]
  recusado --> [*]
```

<!-- svg: 03-design--classes--modelo-de-dominio--5.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/03-design--classes--modelo-de-dominio--5.svg)</sub>

### Item de calibragem
```mermaid
stateDiagram-v2
  [*] --> aberto : diferença acima da tolerância ou ticket sem erro interno
  aberto --> em_analise
  em_analise --> corrigido_na_regua : conversor ou régua ajustados
  em_analise --> aceito : diferença explicada e aceita
  corrigido_na_regua --> [*]
  aceito --> [*]
```

<!-- svg: 03-design--classes--modelo-de-dominio--6.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/03-design--classes--modelo-de-dominio--6.svg)</sub>
