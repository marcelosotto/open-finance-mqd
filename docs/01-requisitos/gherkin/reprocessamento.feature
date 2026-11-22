# language: pt
# Casos de uso: UC11, UC12 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Reprocessar e configurar
  Como operador
  Quero recalcular um período com outra régua
  Para corrigir os indicadores quando a régua muda

  # RN76
  Cenário: Reprocessar com a régua nova
    Dado resultados de 10/11 com a régua "a1b2c3d4"
    Quando Tiago reprocessa 10/11 com a régua "e5f6a7b8"
    Então os resultados novos devem gravar "e5f6a7b8"
    E os antigos devem ficar marcados como substituídos
    E o IC de 10/11 deve usar "e5f6a7b8"

  # RN76
  Cenário: Fora da retenção do log
    Dado a retenção do log de 7 dias
    Quando Tiago pede para reprocessar um dia de 20 dias atrás
    Então o pedido deve ser recusado

  # RN80
  Cenário: Configuração vale sem reiniciar e fica no histórico
    Quando Tiago muda o limite do verde de 99% para 98%
    Então o novo valor deve valer em até 1 minuto
    E o histórico deve ter o autor, o antes e o depois

  # RN81
  Cenário: Limiar abaixo do oficial é recusado
    Quando Tiago tenta pôr o amarelo em 90%
    Então a mudança deve ser recusada
