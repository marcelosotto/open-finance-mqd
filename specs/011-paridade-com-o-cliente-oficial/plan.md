# Implementation Plan: Paridade com o cliente oficial

**Branch**: branch atual do checkout (a spec é `011-paridade-com-o-cliente-oficial`) | **Date**: 2026-12-03 | **Spec**: [spec.md](spec.md)

## Summary

O corpus e a leitura dos relatórios do cliente oficial em `Mqd.Regua.Paridade`; os comandos `paridade corpus` e `paridade oficial` na ferramenta; o central falso e o script que roda o cliente oficial em contêiner; o teste que compara o Validador MQD com o resultado gravado. A primeira rodada alinhou ao oficial o campo de `required` e de `additionalProperties` e o tipo errado ([research](research.md), [data model](data-model.md)).

## Technical Context

**Language/Version**: C# 14 / .NET 10; Python 3.12 no central falso (só no contêiner); o cliente oficial `v.2.3.3` (Go) só no contêiner. **Primary Dependencies**: as da spec 010, sem pacote novo. **Storage**: arquivos versionados em `tests/Paridade`. **Testing**: xunit.v3 e Reqnroll (validacao-de-schema.feature). **Project Type**: as bibliotecas e a ferramenta da spec 001.

## Constitution Check

| Princípio | Como o plano atende |
|---|---|
| I. Docs como fonte da verdade | RNF05, PR02, RN09, RN22 e RN24 atualizadas com o que o oficial faz |
| II. Regra oficial por padrão | O cliente oficial fixado é o juiz de cada caso; as três diferenças achadas viraram correção, sem desvio |
| VIII. Repetível | Corpus determinístico, `x-fapi-interaction-id` derivado do id, resultado gravado com a versão e o commit do cliente |
| X. Testes primeiro | Corpus, relatórios e tradução com teste; a paridade roda nos portões |
| XI. Simplicidade | Nenhuma dependência nova no produto; Go e Python só em contêiner, fora do CI |

**Resultado:** sem violação.

## Project Structure

```text
src/Mqd.Regua/Paridade/            CorpusDeParidade, ResultadoDoOficial, TraducaoDoOficial
src/Mqd.Dominio/Validacao/         CaminhoNormalizado.Campo (pai em required e additionalProperties, (root))
src/Mqd.Validacao/                 ValidadorDeSchema: tipo errado encerra o nó
tools/Mqd.Ferramentas/Comandos/    ComandosDaParidade (paridade corpus, paridade oficial)
tools/paridade/                    central-falso.py, rodar-cliente-oficial.sh
tests/Paridade/                    corpus.json, resultado-do-oficial.json
tests/Compartilhado/               ParidadeComOOficial
tests/Mqd.Testes.Unidade/Paridade/ CorpusEResultadoTests, ParidadeComOClienteOficialTests
```
