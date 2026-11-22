# language: pt
# Casos de uso: UC07, UC14 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Alertar a não conformidade
  Como engenheiro da plataforma
  Quero ser avisado com a evidência pronta
  Para corrigir antes do retorno oficial

  # RN65 (A2), RN68
  Cenário: Erro novo de schema no papel transmissora
    Dado que um deploy da Instituição A faz "transactionDateTime" sair sem milissegundos
    Quando a primeira hora com o erro é agregada
    Então deve abrir um alerta "A2"
    E o alerta deve ter o campo, o tipo "pattern", o esperado e até 5 "x-fapi-interaction-id"

  # RN65 (A1)
  Cenário: IC do endpoint abaixo do amarelo
    Dado o endpoint "bills" com IC de 0,93 na última hora e 400 respostas validadas
    Então deve abrir um alerta "A1"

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

  # RN65 (A5), RN73
  Cenário: Cliente oficial sem reporte
    Dado que o cliente oficial não enviou relatório em 4 dias do mês
    Então deve abrir um alerta "A5"
    E a prévia deve marcar risco de desconformidade

  # RN77
  Cenário: Reprocessar não gera alerta
    Quando um período é reprocessado e mostra erros novos
    Então nenhum alerta deve abrir
