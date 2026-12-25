#!/usr/bin/env bash
# Abre um pacote pronto em uma tela virtual, com um repositório descartável, e falha se a janela não aparecer.
#
#   build/scripts/smoke.ramo.sh IMAGEM.png COMANDO [ARGUMENTOS...]
#
#   build/scripts/smoke.ramo.sh deb.png ramo
#   build/scripts/smoke.ramo.sh appimage.png build/dist/Ramo-*.AppImage
#
# Usa git, xvfb, xauth, xdotool e imagemagick. As preferências ficam em uma pasta temporária: as do usuário não são lidas.
set -euo pipefail

[[ $# -ge 2 ]] || { sed -n '2,/^set/{/^#/p}' "$0" >&2; exit 2; }
if [[ -z "${SMOKE_DISPLAY:-}" ]]; then
    SMOKE_DISPLAY=1 exec xvfb-run -a -s "-screen 0 1280x800x24" "${BASH_SOURCE[0]}" "$@"
fi

ROOT=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
NAME=$(sed -n 's:.*<Product>\(.*\)</Product>.*:\1:p' "$ROOT/src/SourceGit.csproj")
IMAGE=$(realpath -m "$1")
mkdir -p "$(dirname "$IMAGE")"
shift
[[ "$1" != */* ]] || set -- "$(realpath "$1")" "${@:2}"

WORK=$(mktemp -d)
pid=
finish() {
    if [[ -n "$pid" ]]; then
        kill -TERM -- "-$pid" 2> /dev/null || true
        for _ in {1..20}; do kill -0 -- "-$pid" 2> /dev/null || break; sleep 0.2; done
        kill -KILL -- "-$pid" 2> /dev/null || true
    fi
    rm -rf "$WORK"
}
trap finish EXIT

fail() {
    echo "ERRO: $1" >&2
    import -window root "$IMAGE" 2> /dev/null || true
    [[ ! -f "$WORK/output" ]] || cat "$WORK/output" >&2
    find "$WORK/home" -path '*/crashes/*' -type f -exec cat {} + >&2
    exit 1
}

export HOME="$WORK/home" LANG=C.UTF-8 GIT_CONFIG_NOSYSTEM=1
unset XDG_CONFIG_HOME XDG_CACHE_HOME XDG_DATA_HOME XDG_STATE_HOME WAYLAND_DISPLAY
repo="$WORK/repositorio-de-teste"
mkdir -p "$HOME" "$repo"
git -C "$repo" init -q -b main
git -C "$repo" config user.name Teste
git -C "$repo" config user.email teste@example.com
for i in 1 2 3; do
    echo "$i" > "$repo/arquivo.txt"
    git -C "$repo" add arquivo.txt
    git -C "$repo" -c commit.gpgsign=false commit -q -m "Commit $i"
done

setsid "$@" "$repo" > "$WORK/output" 2>&1 &
pid=$!
alive() { kill -0 "$pid" 2> /dev/null; }

# O título só traz o nome do repositório depois que ele foi aberto com o Git.
window=
for _ in {1..120}; do
    alive || fail "o aplicativo fechou antes de mostrar a janela"
    window=$(xdotool search --onlyvisible --name "^repositorio-de-teste - $NAME\$" 2> /dev/null | head -1 || true)
    [[ -z "$window" ]] || break
    sleep 0.5
done
[[ -n "$window" ]] || fail "a janela não apareceu em 60 segundos"

# Dá tempo de carregar o histórico e de um erro tardio aparecer.
sleep 5
alive || fail "o aplicativo fechou logo depois de abrir"
[[ -z "$(find "$HOME" -path '*/crashes/*' -type f)" ]] || fail "o aplicativo registrou um erro"
import -window "$window" "$IMAGE" || fail "a janela sumiu"

# Uma janela em branco tem uma ou poucas cores.
colors=$(identify -format %k "$IMAGE")
[[ "$colors" -ge 50 ]] || fail "a janela está em branco ($colors cores)"
echo "OK: $(xdotool getwindowname "$window") ($(identify -format %wx%h "$IMAGE"), $colors cores)"
