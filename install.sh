#!/usr/bin/env bash
set -euo pipefail

fail() {
    printf 'Ramo: %s\n' "$1" >&2
    exit 1
}

for tool in python3 dpkg dpkg-deb dpkg-query sha256sum apt-get; do
    command -v "$tool" >/dev/null || fail "O comando $tool é necessário para instalar o Ramo."
done

# O Ubuntu Desktop traz o wget, mas não o curl.
if command -v curl >/dev/null; then
    fetcher=curl
elif command -v wget >/dev/null; then
    fetcher=wget
else
    fail 'O comando curl ou o wget é necessário para instalar o Ramo.'
fi

architecture=$(dpkg --print-architecture)
[[ "$architecture" == amd64 ]] || fail "O instalador requer amd64. Arquitetura encontrada: $architecture."

apt=(apt-get)
if (( EUID != 0 )); then
    command -v sudo >/dev/null || fail 'O sudo é necessário para instalar o pacote.'
    apt=(sudo apt-get)
fi

work_dir=$(mktemp -d /tmp/ramo-install.XXXXXXXX)
trap 'rm -rf -- "$work_dir"' EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

github_repo=luizdeangeli/ramo
# download <destino> <endereço> <tempo máximo sem avanço, em segundos> [cabeçalho]
# Só HTTPS, inclusive nos redirecionamentos, e sem ler configuração pessoal.
download() {
    local output=$1 url=$2 stall=$3 header=${4:-}
    local extra=()
    if [[ "$fetcher" == curl ]]; then
        [[ -n "$header" ]] && extra=(--header "$header")
        curl --disable --fail --silent --show-error --location --max-redirs 5 \
            --proto '=https' --proto-redir '=https' --connect-timeout 15 --retry 2 \
            --speed-limit 1024 --speed-time "$stall" "${extra[@]}" --output "$output" "$url"
    else
        [[ -n "$header" ]] && extra=("--header=$header")
        wget --no-config --quiet --https-only --max-redirect=5 --connect-timeout=15 --tries=3 \
            --read-timeout="$stall" "${extra[@]}" --output-document="$output" "$url"
    fi
}

printf '%s\n' 'Consultando a versão estável do Ramo…'
download "$work_dir/release.json" "https://api.github.com/repos/$github_repo/releases/latest" 30 \
    'Accept: application/vnd.github+json' ||
    fail 'Não foi possível consultar a versão estável no GitHub.'

release=$(python3 - "$work_dir/release.json" "$architecture" <<'PY'
import json
import re
import sys

try:
    with open(sys.argv[1], encoding="utf-8") as response:
        release = json.load(response)
except (OSError, ValueError):
    sys.exit("Ramo: a resposta da API de releases do GitHub é inválida.")

if not isinstance(release, dict) or release.get("draft") is not False or release.get("prerelease") is not False:
    sys.exit("Ramo: a resposta do GitHub não identifica uma release estável.")

tag = release.get("tag_name")
match = re.fullmatch(r"ramo-([0-9]+(?:\.[0-9]+)+)-([1-9][0-9]{0,5})", tag) if isinstance(tag, str) else None
if not match:
    sys.exit("Ramo: a tag da release estável tem um formato inesperado.")

version = f"{match[1]}+ramo{match[2]}"
package = f"ramo_{version}_{sys.argv[2]}.deb"
assets = release.get("assets")
if not isinstance(assets, list):
    sys.exit("Ramo: a resposta do GitHub não contém a lista de arquivos da release.")

for asset in assets:
    if isinstance(asset, dict) and asset.get("name") == package and asset.get("state") == "uploaded":
        digest = asset.get("digest")
        if not isinstance(digest, str) or not re.fullmatch(r"sha256:[0-9a-fA-F]{64}", digest):
            sys.exit("Ramo: o arquivo da release estável está sem um SHA-256 publicado válido.")
        print(tag, version, package, digest[7:].lower())
        break
else:
    sys.exit(f"Ramo: a release {tag} não contém o arquivo {package}.")
PY
)
read -r tag version package_name sha256 <<< "$release"

installed=$(dpkg-query -W -f='${db:Status-Status} ${Version}\n' ramo 2>/dev/null || true)
read -r status installed_version <<< "$installed"
if [[ "$status" == installed ]] && dpkg --compare-versions "$installed_version" ge "$version"; then
    printf 'O Ramo %s já está instalado. A versão estável disponível é %s.\n' "$installed_version" "$version"
    exit 0
fi

package="$work_dir/$package_name"
printf 'Baixando o Ramo %s…\n' "$version"
download "$package" "https://github.com/$github_repo/releases/download/$tag/$package_name" 45 ||
    fail 'Não foi possível baixar o pacote da release estável.'

printf '%s  %s\n' "$sha256" "$package" | sha256sum --check --status ||
    fail 'O SHA-256 do pacote não confere com o publicado no GitHub.'

[[ "$(dpkg-deb -f "$package" Package)" == ramo &&
   "$(dpkg-deb -f "$package" Version)" == "$version" &&
   "$(dpkg-deb -f "$package" Architecture)" == "$architecture" ]] ||
    fail 'O conteúdo do pacote não corresponde à release estável.'

# A conta _apt precisa chegar ao arquivo verificado para que o APT possa usar seu sandbox.
chmod 711 "$work_dir"
chmod 644 "$package"
printf '%s\n' 'SHA-256 conferido. Preparando a instalação pelo APT…'
# Um repositório de terceiros fora do ar não impede a instalação: o APT usa as listas que já tem.
"${apt[@]}" update ||
    printf '%s\n' 'Aviso: o APT não conseguiu atualizar todas as listas de pacotes. A instalação continua com as que já existem.' >&2
"${apt[@]}" install "$package"
printf '%s\n' 'Ramo instalado. Abra-o pelo menu de aplicativos ou execute ramo no terminal.'
