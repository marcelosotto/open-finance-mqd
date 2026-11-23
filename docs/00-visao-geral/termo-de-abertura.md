# Termo de Abertura do Projeto

## Problema
A instituição roda o cliente oficial do MQD, que valida as respostas das APIs Open Finance e envia os resultados ao servidor central. Mas o resultado volta tarde:
- os tickets de qualidade saem **por semana**;
- o Índice de Qualidade dos Dados (IQD) é calculado **a partir do dia 15 de cada mês, sobre o mês anterior** ([F01](referencias.md#f01)).

Um campo fora do padrão que entra num deploy no dia 2 só aparece como não conformidade semanas depois. Até lá, todas as respostas do mês já contaram contra o índice. O índice mínimo é de 95% ([F10](referencias.md#f10)). Abaixo dele, a instituição precisa entregar relatório de desconformidade e, se o problema se repetir, um plano de adequação assinado pelo diretor.

O cliente oficial guarda só contagens e algumas amostras locais. Ele não mostra a evolução por hora, o campo que piorou depois de um deploy, nem a primeira evidência de um erro novo.

## Objetivo
Validar internamente, **com a mesma régua do MQD oficial**, o tráfego que a biblioteca de captura do Coletor mede em produção, e mostrar a prévia do indicador oficial em minutos. Assim a instituição detecta e corrige a não conformidade **antes** do retorno oficial.

## Stakeholders
| Papel | Descrição |
|---|---|
| Analista de qualidade de dados | Acompanha a conformidade e investiga erros (Paula) |
| Engenharia da plataforma Open Finance | Corrige as APIs da instituição e mantém o Coletor (Renato) |
| Conformidade regulatória | Responde pelo IQD e pelos relatórios de desconformidade (Sílvia) |
| Operação da plataforma | Mantém a régua, os limiares e o reprocessamento (Tiago) |
| Coletor (sistema) | A biblioteca de captura produz as respostas e os resumos de paginação e envia ao ingestor do Validador MQD |
| PCM (sistema) | Módulo irmão, de métricas de desempenho, que lê o mesmo tráfego |
| Revisores | Negócio, conformidade e arquitetura, que aprovam as regras |

## Escopo inicial
- **Régua** gerada das specs oficiais fixadas por commit, com a mesma conversão e as mesmas regras do cliente oficial
- **Validação** do corpo de cada resposta 2xx, nos papéis transmissora e receptora
- **Regras além do MQD**, separadas: `x-fapi-interaction-id`, janela de datas e regras entre páginas
- **Máscara** de dados pessoais antes de gravar e **amostras** limitadas por erro
- **Prévia do IQD**: o IC por família e por endpoint, a cobertura e a estimativa do índice no mês
- **Ciclo de vida do erro**: novo, ativo, resolvido e reaberto, com a primeira evidência
- **Alertas** de não conformidade, com evidência pronta
- **Conciliação** com o retorno oficial (tickets e IQD) e calibragem da régua
- **Reprocessamento** de um período quando a régua muda
- API de leitura para o menu MQD do back-office comum da plataforma

## Fora de escopo (a definir)
- **Reportar ao servidor central.** Quem reporta é o cliente oficial ([PR01](premissas.md#pr01)).
- **Métricas de desempenho, disponibilidade e pareamento de chamadas.** São do PCM.
- **Capturar o tráfego.** É do Coletor.
- **Corrigir o dado ou abrir chamado em outra instituição** ([PR09](premissas.md#pr09)).
- Regras de negócio além de datas e paginação, como coerência entre saldo e extrato ([adiados](../01-requisitos/regras-de-negocio.md#adiados)).
- Dados abertos, Pix e iniciação de pagamento: fora da tabela de endpoints do MQD ([F12](referencias.md#f12)).

## Premissas e restrições
Ver [Premissas do projeto](premissas.md). As regras oficiais citadas foram lidas nas [referências](referencias.md), mas a interpretação ainda precisa de revisão humana. As [perguntas em aberto](../01-requisitos/perguntas.md) podem mudar o desenho.
