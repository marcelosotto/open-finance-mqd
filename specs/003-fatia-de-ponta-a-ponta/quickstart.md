# Quickstart: Fatia de ponta a ponta

No `open-finance-backoffice`, com o perfil `coletor` (a imagem é montada de `../open-finance-mqd`):

```bash
SIMULADOR_PORTA=18080 docker compose --profile coletor up -d --build mqd-ingestor mqd-worker mqd-api
```

Ligar um defeito no Simulador e disparar uma coleta nova:

```bash
curl -s -X POST http://127.0.0.1:8081/admin/cenarios/regras -H 'Content-Type: application/json' \
  -d '{"nome":"mqd-creditdebittype-invalido","instituicao":"banco-alfa","endpoint":"accountsGetAccountsAccountIdTransactions","efeito":{"tipo":"defeito","defeito":"enum-invalido","campo":"creditDebitType"},"frequenciaPct":100}'
curl -s -X POST http://127.0.0.1:8081/admin/clientes/{documento}/produtos -H 'Content-Type: application/json' -d '{"banco":"banco-alfa","produto":"contas"}'
```

Ver o erro na API do Validador MQD:

```bash
curl -s -H 'Authorization: Bearer token-de-servico-local' 'http://127.0.0.1:8095/api/v1/erros'
```
