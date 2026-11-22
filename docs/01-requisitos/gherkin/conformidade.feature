# language: pt
# Casos de uso: UC05, UC06 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Prévia do IQD e conformidade
  Como responsável por conformidade
  Quero saber antes do retorno oficial se o índice vai ficar acima de 0,95
  Para corrigir a tempo

  # RN50
  Cenário: IC conta só erros de schema no papel transmissora
    Dado que a Instituição A, como transmissora, entregou 1000 respostas validadas de contas no mês
    E 30 delas têm erro de schema
    E outras 20 têm só erro de cabeçalho
    Então o IC de contas deve ser 0,970

  # RN51
  Cenário: Não validadas ficam fora do IC
    Dado 1000 respostas recebidas, 900 validadas e 100 "sampled_out"
    E 9 inválidas por schema
    Então o IC deve ser 0,990
    E a cobertura deve ser 90%

  # RN53, RN54
  Cenário: Prévia do IQD com as fórmulas oficiais
    Dado as famílias do mês:
      | familia | IC    | IR   | FC   | IA   |
      | contas  | 0,980 | 1,00 | 1,00 | 0,60 |
      | cartoes | 0,900 | 0,50 | 1,00 | 0,40 |
    Então o IQF de contas deve ser 0,985
    E o IQF de cartões deve ser 0,800
    E o IQD previsto deve ser 0,911
    E a classificação prevista deve ser "NÃO CONFORME"

  # RN53
  Cenário: IR não informado
    Dado que nenhum ticket do mês foi registrado
    Então a prévia deve usar IR igual a 1
    E mostrar o aviso "IR não informado"

  # RN56
  Cenário: Amostra insuficiente não fica verde
    Dado uma hora com 12 respostas validadas e nenhuma inválida
    Então o semáforo deve mostrar "amostra insuficiente"

  # RN57
  Cenário: Papel receptora não entra na prévia
    Dado que o "Banco Beta" entregou à Instituição A 500 respostas com erro
    Então a prévia do IQD da Instituição A não deve mudar
    E o IC do "Banco Beta" no papel receptora deve cair

  # RN61
  Cenário: Ficar sem tráfego não resolve o erro
    Dado um erro ativo em "bills" do "Banco Gama"
    E nenhuma resposta de "bills" do "Banco Gama" nas últimas 24 horas
    Então o erro deve continuar ativo

  # RN61
  Cenário: Erro resolvido e reaberto
    Dado um erro sem ocorrência há 24 horas, com 200 respostas validadas do endpoint
    Então o erro deve estar "resolvido"
    Quando o erro aparece de novo
    Então o erro deve estar "reaberto"
