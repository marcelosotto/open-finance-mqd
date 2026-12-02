# Validador MQD

Módulo da plataforma de consumo de Open Finance que valida, com a mesma régua do MQD oficial (Motor de Qualidade de Dados do Open Finance Brasil), as respostas que a biblioteca de captura do Coletor mede, nos papéis `SERVER` (transmissora) e `CLIENT` (receptora). O objetivo é antecipar o Índice de Qualidade dos Dados (IQD): o resultado oficial sai semanas depois do tráfego, e aqui a não conformidade aparece em minutos, com a evidência para corrigir.

O Validador MQD **não substitui** o cliente oficial do MQD, não reporta ao servidor central e não encaminha nada ao cliente oficial: ele só valida e avisa.

## Situação

- **Documentação** aprovada: requisitos, regras, casos de uso, C4, ADRs 001 a 009 e a [constituição](.specify/memory/constitution.md) 1.0.0. Restam quatro [perguntas](docs/01-requisitos/perguntas.md) pendentes com o responsável (PA02, PA04, PA07 e PA12).
- **Spec 001, fundação e régua** ([specs/001-fundacao-e-regua](specs/001-fundacao-e-regua/spec.md)): pronta. Solução .NET 10, specs oficiais fixadas por commit em [specs.lock.json](specs.lock.json), régua gerada e embutida com 72 schemas de 15 famílias, sem avisos de conversão, e os portões.
- **Spec 002, validação** ([specs/002-validacao](specs/002-validacao/spec.md)): pronta. O projeto `Mqd.Validacao` dá `valid`, `invalid` ou `not_validated` com motivo para cada resposta, com os erros no tipo oficial, o campo normalizado, o agrupamento por campo e tipo, a amostragem determinística e a máscara antes de qualquer saída.
- **Próxima:** a fatia de ponta a ponta (003), na ordem da [sequência de specs](docs/07-gerenciamento/sequencia-de-specs.md). O Validador MQD ainda não roda no ambiente local: o compose do back-office usa um dublê da API e um ingestor falso.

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
