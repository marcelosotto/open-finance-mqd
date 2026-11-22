# language: pt
# Casos de uso: UC02 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Gerar e ativar a régua
  Como operador
  Quero validar com a versão fixada das specs oficiais
  Para que a régua siga o que o MQD oficial cobra

  # RN01
  Cenário: Toda operação GET de sucesso gera schema
    Dado o commit fixado das specs oficiais
    Quando a régua é gerada
    Então todo endpoint GET com resposta 2xx deve ter um schema
    E cada schema deve ter "schema_hash" e versão da spec

  # RN01
  Cenário: O exemplo oficial de cada endpoint é válido
    Dado a régua gerada
    Quando o exemplo de resposta de cada endpoint é validado
    Então todos devem ser "valid", exceto os da lista de exceções conhecidas

  # RN04
  Cenário: Aviso novo bloqueia a ativação
    Dado que a régua nova traz um pattern que não compila e não está na lista aceita
    Quando Tiago tenta ativar a régua
    Então a ativação deve ser recusada com o endpoint e o campo do aviso

  # RN05
  Cenário: O hash é estável
    Dado o mesmo commit das specs
    Quando a régua é gerada duas vezes
    Então os hashes devem ser iguais

  # RN06
  Cenário: Versões que convivem usam a mais recente
    Dado que o commit traz as versões "2.4.2" e "2.5.1" da API de contas
    Quando chega uma resposta de "/open-banking/accounts/v2/accounts"
    Então ela deve ser validada com a versão "2.5.1"

  # RN08
  Cenário: Ativar não reescreve o passado
    Dado resultados de ontem com a régua "a1b2c3d4"
    Quando Tiago ativa a régua "e5f6a7b8"
    Então os resultados de ontem devem continuar com "a1b2c3d4"
    E os novos resultados devem gravar "e5f6a7b8"

  # RN07
  Cenário: Endpoint fora da tabela oficial
    Dado um endpoint que não está na tabela de endpoints validados pelo MQD
    Quando uma resposta dele é validada
    Então o resultado deve ser marcado "fora_do_escopo_oficial"
    E não deve entrar na prévia do IQD
