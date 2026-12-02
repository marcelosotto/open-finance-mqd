# Research: Fundação e régua

## <a id="r1"></a>R1 — O que as specs fixadas trazem

- **Decisão:** a régua cobre as 15 specs do travamento do Coletor e do Simulador (consents 3.3.1, resources 3.1.0, customers 2.3.0, accounts 2.5.1, credit-cards-accounts 2.4.0, loans 2.6.0, financings 2.4.0, unarranged-accounts-overdraft 2.5.0, invoice-financings 2.4.0, bank-fixed-incomes 1.1.0, credit-fixed-incomes 1.1.0, variable-incomes 1.3.0, treasure-titles 1.1.0, funds 1.1.0, exchanges 1.1.0), no commit `7bdb9c1a6c4c265d7aabcdbc662f94c61718135e` de `marcelosotto/open-finance-specs`.
- **Levantamento** (leitura das specs, 01/12/2026): todas em OpenAPI 3.0.0; 72 operações `GET` com resposta 2xx, todas `application/json`; 1.010 `$ref`, 892 `pattern` (63 distintos), 51 `additionalProperties`, 161 `enum`. Nenhum `nullable`, `allOf`, `oneOf`, `anyOf`, `discriminator`, `readOnly` nem `if`. Formatos: `double` (174), `url` (119), `date` (100), `date-time` (72), `int32` (59), `uuid` (30), `integer` (6), `email` (1).
- **Consequência:** a conversão de `nullable` e das composições fica coberta por testes com trechos sintéticos, porque o commit atual não as usa. O descarte de erros de `if` ([RN21](../../docs/01-requisitos/regras-de-negocio.md#rn21)) não tem efeito neste commit.

## <a id="r2"></a>R2 — Leitura das specs e conversão

- **Decisão:** ler com Microsoft.OpenApi 3.11 (o mesmo leitor do Coletor), resolver as respostas por `$ref` e reserializar o documento como OpenAPI 3.0 em JSON. A conversão para JSON Schema é feita sobre essa árvore JSON (`JsonNode`), com código próprio: `#/components/schemas/X` vira `#/$defs/X`, só com os `$defs` alcançados a partir da resposta; `nullable: true` vira `type: [t, "null"]`; mantém as palavras-chave de [RN02](../../docs/01-requisitos/regras-de-negocio.md#rn02); `format` só para `date` e `date-time` ([RN03](../../docs/01-requisitos/regras-de-negocio.md#rn03)); `$schema` 2020-12.
- **Por quê:** a conversão é regra de negócio e precisa ser testada nó a nó; o leitor só tira o YAML do caminho. O Coletor já confia nesse leitor.
- **Alternativas:** YamlDotNet direto (dependência nova, [princípio XI](../../.specify/memory/constitution.md)); conversor pronto de OpenAPI para JSON Schema (comportamento fora do nosso controle e diferente do oficial).
- **Ciclos:** como as referências viram `$defs` e não são expandidas, um ciclo não causa laço; a coleta dos `$defs` alcançados guarda os visitados.

## <a id="r3"></a>R3 — Patterns que não compilam

- **Decisão:** um `pattern` vira aviso quando o motor de expressões regulares do .NET (o mesmo que o JsonSchema.Net usa na validação) não o compila. O aviso leva API, endpoint, caminho do campo e o motivo, e a palavra-chave sai do schema. `config/avisos-aceitos.json` lista os avisos esperados; o teste da régua falha com aviso novo ou com aviso aceito que não aparece mais ([RN04](../../docs/01-requisitos/regras-de-negocio.md#rn04)).
- **Levantamento:** os 63 patterns distintos compilam em Python; espera-se a lista vazia no .NET, o que o teste confirma.
- **Alternativa:** compilar com RE2, como o cliente oficial em Go. Fica para a spec 011, onde a paridade mede a diferença.

## <a id="r4"></a>R4 — Hash estável e identificador da régua

- **Decisão:** `schema_hash` = 8 primeiros hexadecimais (minúsculos) do SHA-256 dos bytes UTF-8 do JSON Schema em forma canônica: chaves em ordem ordinal, sem espaços, números como no original ([RN05](../../docs/01-requisitos/regras-de-negocio.md#rn05)). O `reguaId` segue a mesma conta sobre a lista ordenada de `endpoint|versaoApi|schemaHash`.
- **Por quê:** a ordem das chaves do YAML não pode mudar o hash, e dois engenheiros precisam chegar ao mesmo valor.

## <a id="r5"></a>R5 — Onde a régua fica

- **Decisão:** `regua gerar` escreve `src/Mqd.Regua/Recursos/regua.json`, versionado e embutido como recurso, como o `catalogo.json` do Coletor. `regua conferir` gera de novo a partir de `.specs/` e falha se o arquivo versionado mudar. A troca do commit aparece como diferença revisável no próprio arquivo ([UC02](../../docs/01-requisitos/casos-de-uso/README.md#uc02)).
- **Alternativa:** embutir os YAML e converter na subida. Esconde a régua da revisão e põe o leitor OpenAPI no processo do worker.

## <a id="r6"></a>R6 — Exemplo oficial de cada endpoint

- **Achado:** as specs do commit não trazem exemplo de resposta inteira; trazem `example` em 1.149 campos.
- **Decisão:** o teste monta um exemplo por endpoint a partir do schema convertido: objeto com todos os campos (obrigatórios e opcionais), array com um item, `enum` com o primeiro valor e `example` do campo quando houver. Sem `example`, o campo recebe um valor gerado que obedece a tipo, tamanho e formato; se não houver valor seguro (por exemplo, `pattern` sem `example`), o endpoint vai para `config/excecoes-de-exemplo.json` com o motivo. O exemplo montado é validado com JsonSchema.Net. Exceção que passa a ser válida também quebra o teste.
- **Por quê:** é o mais perto possível do "exemplo oficial" do cenário e nasce o corpus inicial de corpos válidos que a spec 002 vai mutar.

## <a id="r7"></a>R7 — Escopo oficial e tipos de erro

- **Escopo:** `config/escopo-oficial.json`, com a fonte ([F12](../../docs/00-visao-geral/referencias.md#f12)) e a data. Até a conferência humana da tabela, o recorte é por família, como em [RN07](../../docs/01-requisitos/regras-de-negocio.md#rn07): as 15 specs do travamento estão nas famílias do escopo, então os 72 endpoints ficam no escopo. Um endpoint pode ser marcado fora do escopo pela lista do arquivo.
- **Tipos de erro** ([F16](../../docs/00-visao-geral/referencias.md#f16), `gojsonschema`): `required`→`required`, `type`→`invalid_type`, `enum`→`enum`, `pattern`→`pattern`, `format`→`format`, `minLength`→`string_gte`, `maxLength`→`string_lte`, `minimum`→`number_gte`, `maximum`→`number_lte`, `minItems`→`array_min_items`, `maxItems`→`array_max_items`, `additionalProperties`→`additional_property_not_allowed`, `allOf`→`number_all_of`, `anyOf`→`number_any_of`, `oneOf`→`number_one_of`. `properties`, `items`, `$ref` e `$defs` são estruturais e não geram erro próprio. O teste garante que toda palavra-chave mantida pela conversão está na tabela ou na lista das estruturais.

## <a id="r8"></a>R8 — Portões e varredura de anonimato

- **Decisão:** `tools/portoes-no-docker.sh`, cópia do `cobertura-no-docker.sh` do Coletor: contêiner `sdk:10.0` com o socket do Docker e `TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal`; restaurar, formatação, build com avisos como erro, specs baixar e verificar, `regua conferir`, testes com cobertura, `cobertura conferir` (100% de linhas e ramos no domínio, 80% de linhas no total) e `anonimato varrer`.
- **Domínio para a cobertura:** `Mqd.Dominio.*` e `Mqd.Regua.Conversao.*`.
- **Anonimato:** a lista de termos proibidos não pode ficar no repositório, porque contém o que ela proíbe. A ferramenta lê a lista de um arquivo fora do repositório, indicado por `MQD_TERMOS_PROIBIDOS` (no ambiente local, `C:\Projetos\Repos\.termos-proibidos.txt`, montado no contêiner). Ela compara palavras inteiras, sem diferenciar maiúsculas, nos arquivos versionados e nas mensagens dos commits ainda não enviados. Sem a lista, o portão falha, em vez de passar em silêncio.
