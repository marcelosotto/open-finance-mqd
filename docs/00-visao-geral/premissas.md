# Premissas do Projeto

Premissas valem para **toda** a documentação e para todo o desenvolvimento. Qualquer exceção precisa estar escrita e justificada.

**Situação:** rascunho, aguardando revisão.

## <a id="pr01"></a>PR01 — O Validador MQD complementa o oficial; não o substitui
A instituição continua rodando o cliente oficial do MQD e reportando ao servidor central ([F02](referencias.md#f02), [F10](referencias.md#f10)). O Validador MQD lê o mesmo tráfego, pela biblioteca de captura do Coletor, para **antecipar** o que o resultado oficial vai mostrar. Ele só valida e avisa: não envia nada ao Banco Central nem à Estrutura de Governança, e não encaminha nada ao cliente oficial. O envio oficial continua no sistema atual ([PA11](../01-requisitos/perguntas.md#pa11)).

## <a id="pr02"></a>PR02 — A régua é a do MQD oficial
O que o cliente oficial valida, e do jeito que ele valida, é a base: JSON Schema do corpo por endpoint e versão, descarte de erros de `if`, caminho sem índices, endpoint pelo template, máscara e amostras por erro ([F08](referencias.md#f08)). Todo afastamento é registrado em ADR. Sem ADR, vale o comportamento oficial.

## <a id="pr03"></a>PR03 — O que vai além do MQD fica separado
Regras que o MQD oficial não tem (cabeçalho, janela de datas, regras entre páginas) são úteis, mas não entram no indicador que antecipa o oficial. Elas têm origem própria e indicador próprio ([ADR-005](../05-adr/ADR-005-paridade-e-regras-extras.md)).

## <a id="pr04"></a>PR04 — Fora do caminho da chamada
Nada no Validador MQD pode atrasar ou derrubar uma chamada Open Finance nem a biblioteca de captura. A entrega é assíncrona e durável ([ADR-003](../05-adr/ADR-003-ingestao.md)).

## <a id="pr05"></a>PR05 — Nenhum dado pessoal sem máscara é gravado
O corpo bruto só existe no log de ingestão, com retenção curta. Tudo o que o MQD grava passa antes pela máscara ([ADR-006](../05-adr/ADR-006-mascaramento-antes-de-gravar.md)).

## <a id="pr06"></a>PR06 — Conformidade e cobertura nunca se misturam
Resposta não validada (sem schema, fora da amostra, grande demais) não conta como válida nem como inválida. Ela aparece na cobertura, para nunca esconder tráfego que não foi olhado.

## <a id="pr07"></a>PR07 — A spec oficial é a fonte da régua, fixada por commit
Os schemas do servidor central não são públicos ([F03](referencias.md#f03)). A régua interna é gerada das specs oficiais, fixadas por commit, e todo resultado grava a versão e o hash da régua usada ([ADR-002](../05-adr/ADR-002-regua-das-specs-por-commit.md)).

## <a id="pr08"></a>PR08 — Repetível e reprocessável
A mesma resposta, com a mesma régua, dá o mesmo resultado. A amostragem não usa sorteio livre. Quando a régua muda, um período pode ser reprocessado dentro da retenção do log.

## <a id="pr09"></a>PR09 — Mede e avisa; não corrige nem bloqueia
O MQD não altera dados, não bloqueia tráfego e não abre chamado nas outras instituições. Ele produz o indicador, o alerta e a evidência (campo, regra, valor mascarado e `x-fapi-interaction-id`).

## <a id="pr10"></a>PR10 — Os dois papéis, com peso diferente
A obrigação regulatória do MQD oficial recai sobre a instituição como **transmissora** ([F04](referencias.md#f04), [F10](referencias.md#f10)). O papel `SERVER` (transmissora) é o que entra na prévia do IQD da instituição. O papel `CLIENT` (receptora) vira o painel de qualidade das outras instituições e nunca se mistura com o primeiro ([PA01](../01-requisitos/perguntas.md#pa01)).
