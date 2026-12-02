# Data Model: Validação

Tudo em memória; a gravação é da spec 003, com as colunas do [modelo de dados](../../docs/04-dados/modelo-de-dados.md).

| Entidade | Campos | Regras |
|---|---|---|
| `RespostaCapturada` | `Role` (`CLIENT`, `SERVER`), `Endpoint` (template), `ApiVersion`, `Family`, `FrequencyClass`, `FapiInteractionId`, `Body` (bytes ou nulo), `BodyBytes`, `BodySkipReason` | Campos do evento `resposta.capturada` que a validação usa ([contrato de entrada](../../docs/01-requisitos/contrato-de-entrada.md)) |
| `ResultadoDaValidacao` | `Resultado` (`valid`, `invalid`, `not_validated`), `Motivo` (`no_schema`, `not_json`, `sampled_out`, `body_too_large`, `validator_error`), `Erros`, `ReguaId`, `SchemaHash`, `VersaoSpec`, `NoEscopoOficial`, `Registros`, `CustoMicros`, `PayloadMascarado` | `Motivo` só em `not_validated`; `PayloadMascarado` só em `invalid` ([RN26](../../docs/01-requisitos/regras-de-negocio.md#rn26), [RN42](../../docs/01-requisitos/regras-de-negocio.md#rn42)) |
| `ErroDeQualidade` | `Origem` (`schema`, `header`, `business`), `Campo`, `TipoOficial`, `PalavraChave`, `Ocorrencias`, `CaminhoDeExemplo`, `ValorMascarado`, `Esperado` | Uma linha por origem × campo × tipo ([RN25](../../docs/01-requisitos/regras-de-negocio.md#rn25)) |
| `FalhaDeSchema` | `PalavraChave`, `TipoOficial`, `CaminhoDaInstancia` (ponteiro JSON), `CampoAusente`, `Valor`, `Esperado` | Saída do validador de schema, antes do agrupamento |
| `ConfiguracaoDaMascara` | atributos | Sempre com `companyCnpj` ([RN40](../../docs/01-requisitos/regras-de-negocio.md#rn40), [RN81](../../docs/01-requisitos/regras-de-negocio.md#rn81)) |
| `ConfiguracaoDaAmostragem` | percentual por papel × classe, por papel; padrão 100 | 0 a 100 ([RN28](../../docs/01-requisitos/regras-de-negocio.md#rn28)) |
| `ConfiguracaoDaValidacao` | `LimiteDoCorpoEmBytes` (2 MB), amostragem, máscara | [RN27](../../docs/01-requisitos/regras-de-negocio.md#rn27) |
| `EndpointsNaoSuportados` | endpoint × versão → contagem | [RN16](../../docs/01-requisitos/regras-de-negocio.md#rn16) |
