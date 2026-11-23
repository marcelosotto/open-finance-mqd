# language: pt
# Decisão: ADR-009 — ../../05-adr/ADR-009-api-para-o-back-office.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: API do Validador MQD para o back-office
  Como BFF do back-office
  Quero consultar e configurar o Validador MQD
  Sem expor dado pessoal e com cada mudança no histórico

  # RN82
  Cenário: Só o BFF chama a API
    Dado um pedido sem token de serviço
    Quando ele chega em "GET /api/v1/alertas"
    Então a resposta deve ser 401 em "application/problem+json"

  # RN82
  Cenário: A escrita guarda quem pediu, o motivo e o aprovador
    Dado o BFF com "X-Usuario" igual a "ana", "X-Motivo" igual a "ajuste do semáforo" e "X-Aprovador" igual a "bruno"
    Quando ele troca a seção "semaforo" com o "If-Match" atual
    Então o histórico deve ter "ana", "bruno", "ajuste do semáforo", o antes e o depois

  # RN83
  Cenário: Escrita sem If-Match
    Quando o BFF troca a seção "amostragem" sem "If-Match"
    Então a resposta deve ser 428

  # RN83
  Cenário: Escrita sobre uma versão que já mudou
    Dado que a seção "gatilhos" mudou depois que o BFF a leu
    Quando o BFF troca a seção com o "If-Match" antigo
    Então a resposta deve ser 412
    E a seção não deve mudar

  # RN81
  Cenário: Limiar abaixo do oficial
    Quando o BFF troca a seção "semaforo" com o amarelo em 94%
    Então a resposta deve ser 422 com o erro no campo do amarelo

  # RN44
  Cenário: A retenção não muda pelo back-office
    Quando o BFF troca a seção "retencao"
    Então a resposta deve ser 405

  # RN84
  Cenário: Busca por pseudônimo sem o hash no log
    Dado uma validação com "documentHash" conhecido, gravada há 10 dias
    Quando o BFF busca por esse "documentHash" no corpo de "POST /api/v1/validacoes/consultas"
    Então a validação deve voltar
    E o log da aplicação não deve conter o hash
    E o histórico deve registrar a busca com o tipo de critério, sem o hash

  # RN17
  Cenário: Gravação de pseudônimos desligada
    Dado a gravação de pseudônimos desligada na implantação
    Quando o BFF busca por "documentHash" ou por "accountHash"
    Então a resposta deve ser 422 com o tipo "criterio-indisponivel"

  # RN18
  Cenário: Busca por conta encontra só Contas
    Dado validações de "accounts" e de "credit-cards-accounts" do mesmo cliente
    Quando o BFF busca pelo "accountHash" da conta
    Então devem voltar só as validações de "accounts"

  # RN11
  Cenário: Campo opcional desconhecido numa versão MINOR
    Dado um evento com "schemaVersion" de uma versão MINOR mais nova e um campo opcional desconhecido
    Quando ele chega ao ingestor
    Então o evento deve ser aceito
    E o campo deve ser ignorado

  # RN45
  Cenário: Corpo mascarado lido do log
    Dado uma resposta válida de 3 dias atrás, sem amostra gravada
    Quando o BFF pede "GET /api/v1/respostas/{fapiInteractionId}/corpo"
    Então o corpo deve voltar com "cpfNumber" mascarado
    E a resposta deve ter "Cache-Control: no-store"
    E nada deve ser gravado

  # RN45
  Cenário: Corpo depois da retenção do log
    Dado uma resposta de 8 dias atrás
    Quando o BFF pede o corpo mascarado
    Então a resposta deve ser 410

  # RN46
  Cenário: Corpo bruto desligado
    Dado o acesso ao corpo bruto desligado na implantação
    Quando o BFF pede o corpo bruto com justificativa
    Então a resposta deve ser 403 com o tipo "corpo-bruto-desligado"

  # RN46
  Cenário: Corpo bruto só para a engenharia
    Dado o acesso ao corpo bruto ligado
    Quando o BFF pede o corpo bruto com "X-Perfil" igual a "atendimento"
    Então a resposta deve ser 403

  # RN46
  Cenário: Corpo bruto registrado antes da leitura
    Dado o acesso ao corpo bruto ligado
    Quando o BFF pede o corpo bruto com "X-Perfil" igual a "engenharia" e uma justificativa
    Então o histórico deve ter o acesso, com o "acessoId" e a justificativa, antes da leitura do log
    E o corpo deve voltar sem máscara
