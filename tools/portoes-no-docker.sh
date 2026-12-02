#!/bin/bash
# Portões do Validador MQD, iguais aos do CI: formatação, build com avisos como erro, specs, régua,
# testes com cobertura, portão de cobertura e varredura de anonimato (constituição, Fluxo e portões).
#
# Roda num contêiner Linux do SDK, que também serve para máquinas Windows em que o Controle de
# Aplicativo bloqueia as DLLs instrumentadas pelo coverlet. Os testes de integração usam o Docker do
# host pelo socket montado.
#
# A lista de termos proibidos fica fora do repositório (research R8 da spec 001):
#   MQD_TERMOS_PROIBIDOS=/caminho/termos.txt bash tools/portoes-no-docker.sh
# Sem a variável, usa ../.termos-proibidos.txt (a pasta dos repositórios).
#
# Uso, na raiz do repositório (Git Bash ou WSL):
#   bash tools/portoes-no-docker.sh
set -euo pipefail

if [ "${1:-}" != "--dentro" ]; then
  raiz="$(pwd)"
  termos="${MQD_TERMOS_PROIBIDOS:-$raiz/../.termos-proibidos.txt}"
  if [ ! -f "$termos" ]; then
    echo "FALHA lista de termos proibidos ausente em $termos (veja research R8 da spec 001)."
    exit 1
  fi

  MSYS_NO_PATHCONV=1 docker run --rm \
    --memory 4g \
    -v "$raiz:/repo:ro" \
    -v "$(cd "$(dirname "$termos")" && pwd)/$(basename "$termos"):/termos.txt:ro" \
    -v mqd-nuget:/root/.nuget/packages \
    -v /var/run/docker.sock:/var/run/docker.sock \
    -e TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal \
    -e DOTNET_NOLOGO=1 \
    -e DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    mcr.microsoft.com/dotnet/sdk:10.0 \
    bash /repo/tools/portoes-no-docker.sh --dentro
  echo "== Portões verdes"
  exit 0
fi

# Dentro do contêiner: copia o código sem bin/ e obj/ do Windows, com fim de linha LF, e roda o pipeline.
git config --global --add safe.directory '*'
mkdir -p /src
cd /repo
tar --exclude='./.git' --exclude='./.claude' --exclude='*/bin' --exclude='*/obj' --exclude='*/TestResults' -cf - . | (cd /src && tar xf -)
cd /src
# As specs oficiais em .specs ficam como vieram: o SHA-256 delas é conferido byte a byte.
find . -path ./.specs -prune -o -type f \( -name '*.cs' -o -name '*.csproj' -o -name '*.props' -o -name '*.slnx' \
  -o -name '*.json' -o -name '*.feature' -o -name '*.yaml' -o -name '*.yml' -o -name '.editorconfig' \) \
  -print0 | xargs -0 -r sed -i 's/\r$//'

ferramenta="dotnet run --project tools/Mqd.Ferramentas --no-build --"
echo "== Restaurar"
dotnet restore Mqd.slnx -v q
echo "== Formatação"
dotnet format Mqd.slnx --verify-no-changes --no-restore
echo "== Build e análise estática"
dotnet build Mqd.slnx --no-restore -warnaserror -v q
echo "== Specs e régua"
[ -d .specs ] || $ferramenta specs baixar
$ferramenta specs verificar
$ferramenta regua conferir
echo "== Testes"
dotnet test Mqd.slnx --no-build --collect:"XPlat Code Coverage"
echo "== Cobertura"
$ferramenta cobertura conferir --relatorios "tests/**/coverage.cobertura.xml" --filtro-dominio "Mqd.Dominio.*;Mqd.Regua.Conversao.*"
echo "== Anonimato"
$ferramenta anonimato varrer --termos /termos.txt --raiz /repo
