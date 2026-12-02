# Quickstart: Validação

```csharp
var validador = new ValidadorDeResposta(FormatoDaRegua.Embutida(), ConfiguracaoDaValidacao.Padrao, TimeProvider.System);
var resultado = validador.Validar(resposta); // nunca lança exceção
```

Portões, na raiz do repositório:

```bash
bash tools/portoes-no-docker.sh
```
