# Quickstart: Fundação e régua

Pré-requisitos: Docker Desktop e Git Bash. Nenhum SDK .NET na máquina: tudo roda no contêiner `mcr.microsoft.com/dotnet/sdk:10.0`.

1. **Portões completos** (na raiz do repositório):
   ```bash
   bash tools/portoes-no-docker.sh
   ```
   Esperado: `== Portões verdes`. Os passos estão em [research R8](research.md#r8).
2. **Gerar a régua de novo** depois de trocar o commit em `specs.lock.json`: rodar `specs baixar`, `specs verificar` e `regua gerar` ([ferramentas](contracts/ferramentas.md)) e revisar a diferença de `src/Mqd.Regua/Recursos/regua.json` no commit.
3. **Provas da spec:**
   - mudar um `sha256` em `specs.lock.json` → `specs verificar` falha nomeando o arquivo;
   - acrescentar um aviso fictício em `config/avisos-aceitos.json` → `regua conferir` falha nomeando endpoint e campo;
   - rodar `regua gerar` duas vezes → nenhuma diferença no arquivo;
   - os cenários de `regua.feature` aparecem como aprovados no resultado de `Mqd.Testes.Aceitacao`.
