# Data model: API do back-office

## ClickHouse (migrações 10 a 12)

- `busca_validacoes`: `tipo_chave` (`document_hash`, `account_hash`, `consent_id`, `fapi_interaction_id`), `chave`, `hmac_key_version`, `timestamp`, `trace_id`, `role`. `ReplacingMergeTree`, partição mensal, ordem `(tipo_chave, chave, timestamp, trace_id, role)`, TTL de 90 dias.
- `busca_validacoes_mv`: visão materializada de `validacoes` para `busca_validacoes`, uma linha por chave não vazia.
- Carga inicial de `busca_validacoes` com o que já está em `validacoes`.

## MongoDB (`historico`)

- `consulta-por-pseudonimo`: quem, perfil, correlação, `depois` com o tipo do critério, a janela e as linhas, sem o hash.
- `corpo-bruto`: quem, perfil, motivo, correlação, `depois` com o `acessoId`, a justificativa, o chamado e o `fapiInteractionId`.

## Configuração (`Mqd`)

- `AcessoAoCorpoBruto` (falso): a chave de implantação do corpo bruto ([RN46](../../docs/01-requisitos/regras-de-negocio.md#rn46)).
