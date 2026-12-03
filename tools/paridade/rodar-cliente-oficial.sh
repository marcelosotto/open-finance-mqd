#!/bin/bash
# Regenera o corpus de paridade e o resultado do cliente oficial fixado (spec 011, research R1 a R3).
#
# Roda tudo em contêiner, sem Go nem .NET na máquina e sem o servidor central de verdade:
#   1. baixa a tag do cliente oficial do GitHub da OFB e compila a imagem com o dockerfile dele;
#   2. sobe o central falso (tools/paridade/central-falso.py) com a régua embutida;
#   3. sobe o cliente oficial apontado para o central falso;
#   4. num contêiner do SDK, gera o corpus (paridade corpus) e envia cada caso ao cliente (paridade oficial);
#   5. grava tests/Paridade/corpus.json e tests/Paridade/resultado-do-oficial.json.
#
# Só é preciso rodar de novo quando a régua, o gerador do corpus ou a versão fixada do cliente (RN09) mudam.
# O CI não roda este script: o teste de paridade compara o Validador MQD com o resultado gravado.
#
# Uso, na raiz do repositório (Git Bash ou WSL), com as specs em .specs/<commit>:
#   bash tools/paridade/rodar-cliente-oficial.sh [v.2.3.3]
set -euo pipefail

versao="${1:-v.2.3.3}"
# No Git Bash, o Docker só enxerga caminhos do Windows (C:/...); no Linux, o caminho fica como está.
docker_caminho() { if command -v cygpath >/dev/null 2>&1; then cygpath -m "$1"; else echo "$1"; fi; }
raiz="$(docker_caminho "$(pwd)")"
temporaria="$(mktemp -d)"
tmp_docker="$(docker_caminho "$temporaria")"
rede="paridade-mqd"
trap 'docker rm -f paridade-central paridade-oficial >/dev/null 2>&1 || true; docker network rm "$rede" >/dev/null 2>&1 || true; rm -rf "$temporaria"' EXIT

echo "== Cliente oficial $versao"
git clone -q --depth 1 --branch "$versao" https://github.com/OpenBanking-Brasil/mqd-client.git "$temporaria/mqd-client" 2>/dev/null
commit="$(git -C "$temporaria/mqd-client" rev-parse HEAD)"
docker build -q -f "$temporaria/mqd-client/infra/dockerfile/dockerfile-minimal" -t "mqd-client-oficial:$versao" "$temporaria/mqd-client" >/dev/null
echo "   commit $commit"

echo "== Central falso e cliente oficial"
mkdir -p "$temporaria/relatorios" "$temporaria/saida"
chmod 777 "$temporaria/relatorios" "$temporaria/saida"
docker network create "$rede" >/dev/null
MSYS_NO_PATHCONV=1 docker run -d --name paridade-central --network "$rede" \
  -v "$raiz/tools/paridade/central-falso.py:/app/central.py:ro" \
  -v "$raiz/src/Mqd.Regua/Recursos:/regua:ro" \
  -v "$tmp_docker/relatorios:/saida" \
  python:3.12-alpine python -u /app/central.py >/dev/null
sleep 2
MSYS_NO_PATHCONV=1 docker run -d --name paridade-oficial --network "$rede" \
  -e SERVER_ORG_ID=11111111-1111-4111-8111-111111111111 -e APPLICATION_MODE=TRANSMITTER \
  -e PROXY_URL=http://paridade-central:8082 -e REPORT_EXECUTION_WINDOW=1 \
  "mqd-client-oficial:$versao" >/dev/null
sleep 5
docker logs paridade-oficial 2>&1 | grep -q "Configuration was updated" || { docker logs paridade-oficial; echo "FALHA o cliente oficial não carregou a configuração"; exit 1; }

echo "== Corpus e envio ao cliente oficial"
MSYS_NO_PATHCONV=1 docker run --rm --network "$rede" \
  -v "$raiz:/repo:ro" \
  -v "$tmp_docker/relatorios:/relatorios:ro" \
  -v "$tmp_docker/saida:/saida" \
  -v mqd-nuget:/root/.nuget/packages \
  -e DOTNET_NOLOGO=1 -e DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  mcr.microsoft.com/dotnet/sdk:10.0 bash -c "
    set -euo pipefail
    mkdir -p /src && cd /repo
    tar --exclude='./.git' --exclude='./.claude' --exclude='*/bin' --exclude='*/obj' --exclude='*/TestResults' -cf - . | (cd /src && tar xf -)
    cd /src
    ferramenta='dotnet run --project tools/Mqd.Ferramentas -v q --'
    \$ferramenta paridade corpus --saida /saida/corpus.json
    \$ferramenta paridade oficial --url http://paridade-oficial:8080 --relatorios /relatorios \
      --corpus /saida/corpus.json --saida /saida/resultado-do-oficial.json --cliente '$versao' --commit-do-cliente '$commit'
  "

mkdir -p tests/Paridade
cp "$temporaria/saida/corpus.json" "$temporaria/saida/resultado-do-oficial.json" tests/Paridade/
echo "== tests/Paridade atualizado; rode os portões e revise a diferença"
