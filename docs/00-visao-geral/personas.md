# Personas

Usadas em: [cenários Gherkin](../01-requisitos/gherkin/) · [casos de uso](../01-requisitos/casos-de-uso/README.md)

Servem para simular os casos de uso e escrever os cenários. Todos os nomes de pessoas e de instituições são fictícios.

## Quem usa o MQD

### Paula — analista de qualidade de dados
Acompanha a conformidade todos os dias. Quer saber qual endpoint piorou, em qual campo e desde quando, sem abrir log. Leva a evidência ao time responsável pela correção.

### Renato — engenheiro da plataforma Open Finance
Mantém as APIs que a instituição expõe como transmissora e o Coletor. Recebe o alerta quando uma resposta da própria instituição sai fora da régua depois de um deploy e precisa do `x-fapi-interaction-id` e do campo para corrigir.

### Sílvia — responsável por conformidade regulatória
Responde pelo resultado oficial do MQD. Quer ver a prévia do período antes do retorno oficial e, quando o retorno chega, comparar os dois.

### Tiago — operador da plataforma
Troca a versão da régua, ajusta limiares e amostragem e reprocessa um período quando a régua muda.

## Sistemas

| Sistema | Papel para o MQD |
|---|---|
| **Coletor** | Produtor. Captura o tráfego Open Finance da instituição, nos dois papéis, e entrega ao MQD as respostas e o resumo das paginações ([contrato de entrada](../01-requisitos/contrato-de-entrada.md)). |
| **PCM** | Módulo irmão. Calcula as métricas de desempenho e disponibilidade a partir do mesmo tráfego. Não valida conteúdo. |
| **Simulador** | Em homologação, faz o papel das outras instituições e injeta defeitos de dados de propósito. É a fonte de dado ruim para os testes de ponta a ponta. |
| **Cliente oficial do MQD** | Componente oficial do Open Finance Brasil que a instituição roda e que reporta ao servidor central ([referências](referencias.md)). O Validador MQD não o substitui ([PR01](premissas.md#pr01)). |

## Instituições usadas nos exemplos

| Nome | Uso |
|---|---|
| **Instituição A** | A instituição dona da plataforma. Aparece como receptora (quando consome dados) e como transmissora (quando entrega). |
| **Banco Alfa** | Transmissora que entrega dados quase sempre conformes. |
| **Banco Beta** | Transmissora com erros de formato recorrentes (valores com uma casa decimal, data-hora sem milissegundos). |
| **Banco Gama** | Transmissora que passa a errar depois de um deploy (regressão). |
