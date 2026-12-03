# Research: Paridade com o cliente oficial

## R1. Cliente oficial sem o servidor central
**Decisão:** o cliente `v.2.3.3` é compilado com o dockerfile do próprio repositório (`infra/dockerfile/dockerfile-minimal`) e roda contra um servidor central falso (`tools/paridade/central-falso.py`), numa rede Docker isolada.
**Por quê:** a leitura do código fixado mostra que o cliente só fala HTTP simples com o proxy (`PROXY_URL`), que é quem guarda os certificados ICP-Brasil. O token é lido sem conferir a assinatura, só a expiração. O central falso responde `POST /token` com um JWT sem assinatura, `GET /settings/configurationSettings.json` com a configuração central e `GET /settings/dados/<api>/<versão>/response/endpoints.json` com os schemas da régua embutida, e grava cada `POST /report`. As taxas de validação ficam em 101% e a vazão vazia: toda resposta é validada.
**Alternativas:** o servidor central de verdade (precisa de credencial e certificado, e mistura teste com produção); `RESULT_ENABLED` com os arquivos locais (só grava a cada 3 horas e guarda no máximo 10 amostras por erro).

## R2. Corpus com mutações cegas
**Decisão:** uma base por endpoint da régua, montada dos `example` das specs travadas pelo `MontadorDeExemplo` da spec 001, e mutações que não olham o schema: em objetos, remover cada campo e acrescentar `campoExtraDaParidade`; em listas, vazia, objeto no lugar e mutação do primeiro item; em textos, o número 10, vazio, `§` e mais 5.000 caracteres (`alongar`); em números, o texto, 1,5, -1 e 10¹²; em booleanos, o texto. Hoje são 72 bases e 8.397 casos.
**Por quê:** o gerador não decide o veredito; quem decide é o cliente oficial. Assim o corpus acha diferenças que ninguém previu, como as de R6. O `alongar` e os ponteiros mantêm o arquivo pequeno e revisável, um caso por linha.

## R3. Resultado do oficial pelos relatórios
**Decisão:** `paridade oficial` envia cada caso a `POST /ValidateResponse` com um `x-fapi-interaction-id` derivado do id do caso e lê os relatórios que o cliente manda ao central falso a cada minuto. Cada id de uma `XFapiList` marca o caso como inválido, com o `Field` e o `ErrorType` (a descrição). Os relatórios precisam somar exatamente as respostas do corpus, senão nada é gravado.
**Por quê:** é a mesma saída que vai ao central de verdade, com o veredito por resposta. O resultado é gravado sem tradução, para a tradução poder mudar sem rodar o oficial de novo.

## R4. Tradução da descrição para o tipo
**Decisão:** `TraducaoDoOficial` traduz a descrição pelos modelos de texto do gojsonschema v1.2.0 no idioma padrão (`... is required` → `required`, `Invalid type. Expected: ...` → `invalid_type`, `... must be one of the following: ...` → `enum` e os demais). Uma descrição fora dos modelos vira `desconhecido: <descrição>` e aparece como divergência.
**Por quê:** o relatório não traz a palavra-chave nem o tipo, só o texto. A lista de modelos é a do `locales.go` da versão travada no `go.mod` do cliente ([F16](../../docs/00-visao-geral/referencias.md#f16)).

## R5. CI sem Go
**Decisão:** o CI não baixa nem roda o cliente oficial. O teste de paridade (`ParidadeComOClienteOficialTests`) lê o corpus e o resultado gravados e compara com o `ValidadorDeSchema`. Confere também que os dois são da régua embutida e que o corpus é o que o gerador monta das specs. `tools/paridade/rodar-cliente-oficial.sh` regenera tudo numa máquina de desenvolvimento, só com Docker e Git.
**Por quê:** Go não entra no ambiente da empresa ([ADR-001](../../docs/05-adr/ADR-001-backend-dotnet-10.md)). O esperado só muda quando a régua, o gerador ou a versão fixada mudam ([RN09](../../docs/01-requisitos/regras-de-negocio.md#rn09)).

## R6. O que a primeira rodada mudou no Validador
**Decisão:** a primeira comparação deu 1.572 casos divergentes, em três grupos, e em todos o MQD passou a seguir o oficial:

| Grupo | Casos | Oficial | MQD antes | Correção |
|---|---|---|---|---|
| Campo obrigatório ausente | 1.313 | `required` no pai: `data`, `links` ou `(root)` | `data.brandName` | `CaminhoNormalizado.Campo`: o pai; o campo ausente fica no caminho de exemplo ([RN22](../../docs/01-requisitos/regras-de-negocio.md#rn22)) |
| Tipo errado num campo com `enum` | 195 | Só `invalid_type` | `invalid_type` e `enum` | O tipo errado encerra o nó no `ValidadorDeSchema` ([RN24](../../docs/01-requisitos/regras-de-negocio.md#rn24)) |
| Campo a mais | 64 | `additional_property_not_allowed` no pai | No campo a mais | Como `required` |

**Por quê:** a RN22 dizia que o oficial acrescenta o campo ausente ao caminho; o `Field()` do gojsonschema v1.2.0 devolve o contexto, que é o pai. O campo igual ao oficial importa para ligar os tickets ao erro interno (spec 009). Dentro de uma resposta, dois campos ausentes no mesmo objeto viram uma linha `data|required` com duas ocorrências (RN25); o oficial os separa pela descrição, mas o campo e o tipo são os mesmos.
