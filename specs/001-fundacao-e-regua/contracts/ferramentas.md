# Contrato: ferramenta `Mqd.Ferramentas`

`dotnet run --project tools/Mqd.Ferramentas -- <comando> [opções]`. Saída 0 quando passa e 1 quando falha, com a causa numa linha por problema.

| Comando | O que faz | Falha quando |
|---|---|---|
| `specs baixar [--lock specs.lock.json] [--pasta .specs/<commit>]` | Baixa o tar.gz do commit travado e extrai só os contratos travados | Commit inexistente, HTTP diferente de 200 |
| `specs verificar` | Confere o SHA-256 de cada contrato | Arquivo divergente, faltando ou sobrando (nomeia o arquivo) |
| `regua gerar [--saida src/Mqd.Regua/Recursos/regua.json]` | Converte as specs e grava a régua no formato de [regua.schema.json](regua.schema.json) | Spec inválida, operação repetida |
| `regua conferir` | Gera em memória e compara com o arquivo versionado; confere avisos aceitos | Diferença de bytes, aviso novo ou aviso aceito que sumiu |
| `cobertura conferir --relatorios <glob> --filtro-dominio <lista>` | Lê os relatórios Cobertura | Domínio abaixo de 100% de linhas ou ramos, total abaixo de 80% de linhas |
| `anonimato varrer [--termos <arquivo>]` | Procura os termos proibidos, como palavra inteira, nos arquivos versionados e nas mensagens dos commits locais ainda não enviados | Termo encontrado (nomeia arquivo e linha, sem repetir o termo) ou lista ausente |

O arquivo de termos vem de `--termos` ou de `MQD_TERMOS_PROIBIDOS`, um termo por linha, fora do repositório ([research R8](../research.md#r8)).
