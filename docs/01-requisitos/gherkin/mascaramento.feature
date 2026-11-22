# language: pt
# Casos de uso: UC03, UC08 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Mascarar dados pessoais antes de gravar
  Como responsável por conformidade
  Quero que nenhum dado pessoal sem máscara seja gravado
  Para cumprir a LGPD sem perder a evidência

  # RN41
  Esquema do Cenário: Regra da máscara
    Quando o atributo "<atributo>" com valor <valor> é mascarado
    Então o valor gravado deve ser <mascarado>

    Exemplos:
      | atributo    | valor            | mascarado        |
      | cpfNumber   | "12345678901"    | "1*********1"    |
      | companyCnpj | "11222333000181" | "1************1" |
      | civilName   | "Mariana Alves"  | "M***********s"  |
      | amount      | 150.25           | 0                |

  # RN42, RNF08
  Cenário: O documento nunca aparece em nenhuma saída
    Dado uma resposta inválida com "cpfNumber" igual a "12345678901"
    Quando ela é validada e gravada
    Então "12345678901" não deve aparecer em resultados, erros, amostras, logs nem alertas

  # RN40, RN81
  Cenário: companyCnpj não sai da máscara
    Quando Tiago tenta tirar "companyCnpj" da lista de máscara
    Então a mudança deve ser recusada

  # RN43
  Cenário: Amostras limitadas por erro e hora no ambiente
    Dado o limite de 5 amostras por erro
    E duas instâncias do validador
    Quando 20 respostas têm o mesmo erro na mesma hora
    Então devem existir 5 amostras desse erro nessa hora
