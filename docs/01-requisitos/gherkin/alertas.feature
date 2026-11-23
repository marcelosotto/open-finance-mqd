# language: pt
# Casos de uso: UC07, UC14 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Alertar a não conformidade
  Como engenheiro da plataforma
  Quero ser avisado com a evidência pronta, no canal certo
  Para corrigir antes do retorno oficial

  # RN65 (A2), RN68, RN69
  Cenário: Erro novo de schema no papel SERVER sai em minutos
    Dado que um deploy da Instituição A faz "transactionDateTime" sair sem milissegundos
    Quando a avaliação de 5 minutos encontra o erro pela primeira vez
    Então deve abrir um alerta "A2" de nível "amarelo"
    E o alerta deve ir para o painel e para o chat do time
    E o alerta deve ter o campo, o tipo "pattern", o esperado e até 5 "x-fapi-interaction-id"

  # RN65 (A1), RN69
  Cenário: IC do endpoint abaixo do amarelo na última hora
    Dado o endpoint "bills" com IC de 0,93 na última hora e 400 respostas validadas
    Então deve abrir um alerta "A1" de nível "amarelo"

  # RN65 (A3), RN69
  Cenário: Prévia do IQF abaixo do limiar oficial
    Dado que a prévia do IQF da família "credit-cards-accounts" está em 0,80 no acumulado do mês
    Então deve abrir um alerta "A3" de nível "vermelho"
    E o alerta deve ir para a ferramenta de incidentes, com cópia para conformidade

  # RN65 (A4), RN69
  Cenário: Qualidade de outra instituição só no painel
    Dado que o Banco Beta tem IC de 0,90 na última hora no papel "CLIENT"
    Então deve abrir um alerta "A4" de nível "informativo"
    E o alerta não deve ir para o chat nem para a ferramenta de incidentes

  # RN66
  Cenário: Um alerta aberto por vez
    Dado um alerta "A1" aberto para "bills"
    Quando a condição se repete na hora seguinte
    Então o mesmo alerta deve ser atualizado
    E nenhum alerta novo deve abrir

  # RN67
  Cenário: Encerramento automático
    Dado um alerta "A1" reconhecido
    Quando o IC fica acima do amarelo por 2 horas seguidas
    Então o alerta deve ser encerrado e ficar no histórico

  # RN65 (A5), RN69, RN73
  Cenário: Cliente oficial sem reporte além do tolerado
    Dado que as métricas do cliente oficial mostram 4 dias do mês sem relatório enviado
    Então deve abrir um alerta "A5" de nível "vermelho", com cópia para conformidade
    E a prévia deve marcar risco de desconformidade

  # RN53, RN73
  Cenário: Sem métricas do cliente oficial
    Dado que as métricas do cliente oficial não estão disponíveis
    Então a prévia deve mostrar "FC não informado"
    E nenhum alerta "A5" deve abrir por falta de reporte

  # RN77
  Cenário: Reprocessar não gera alerta
    Quando um período é reprocessado e mostra erros novos
    Então nenhum alerta deve abrir
