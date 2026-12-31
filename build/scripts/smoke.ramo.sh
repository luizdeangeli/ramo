#!/usr/bin/env bash
# Abre um pacote pronto em uma tela virtual, com um repositório descartável, e falha se a janela não aparecer ou não
# mostrar o branch e os commits dele.
#
#   build/scripts/smoke.ramo.sh IMAGEM.png COMANDO [ARGUMENTOS...]
#
#   build/scripts/smoke.ramo.sh deb.png ramo
#   build/scripts/smoke.ramo.sh appimage.png build/dist/Ramo-*.AppImage
#
# Usa git, xvfb, xauth, xdotool, imagemagick e tesseract-ocr. As preferências ficam em uma pasta temporária: as do usuário não são lidas.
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

# A trava que só permite uma janela por usuário fica em XDG_RUNTIME_DIR: sem uma pasta própria, outro Ramo aberto fecharia este.
export HOME="$WORK/home" XDG_RUNTIME_DIR="$WORK/runtime" LANG=C.UTF-8 GIT_CONFIG_NOSYSTEM=1
mkdir -m 700 "$XDG_RUNTIME_DIR"
unset XDG_CONFIG_HOME XDG_CACHE_HOME XDG_DATA_HOME XDG_STATE_HOME WAYLAND_DISPLAY
repo_name='repositório de teste "com aspas"'
repo="$WORK/$repo_name"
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
    while IFS= read -r candidate; do
        if [[ "$(xdotool getwindowname "$candidate" 2> /dev/null)" == "$repo_name - $NAME" ]]; then
            window=$candidate
            break
        fi
    done < <(xdotool search --onlyvisible --name " - $NAME\$" 2> /dev/null || true)
    [[ -z "$window" ]] || break
    sleep 0.5
done
[[ -n "$window" ]] || fail "a janela não apareceu em 60 segundos"

# Lê o que está escrito na janela, um trecho por linha. Com várias threads, execuções simultâneas travam umas às outras.
read_window() {
    import -window "$window" "$IMAGE" || fail "a janela sumiu"
    convert "$IMAGE" -colorspace Gray -resize 300% "$WORK/leitura.png"
    text=$(OMP_THREAD_LIMIT=1 timeout 60 tesseract "$WORK/leitura.png" - --psm 11 2> /dev/null) || fail "não foi possível ler a janela"
}

# Dá tempo de um erro tardio aparecer. Uma máquina lenta pode demorar mais para mostrar o histórico.
for _ in {1..5}; do
    sleep 5
    alive || fail "o aplicativo fechou logo depois de abrir"
    read_window

    # O botão de limpar os avisos só existe quando há algum.
    ! grep -qwE 'ERROR|CLEAR NOTIFICATIONS' <<< "$text" || fail "a janela mostra um erro"

    missing=
    for expected in "Commit 1" "Commit 2" "Commit 3" main; do
        grep -qwF "$expected" <<< "$text" || missing="$missing '$expected'"
    done
    [[ -n "$missing" ]] || break
done

[[ -z "$missing" ]] || fail "a janela não mostra:$missing"
alive || fail "o aplicativo fechou logo depois de abrir"
[[ -z "$(find "$HOME" -path '*/crashes/*' -type f)" ]] || fail "o aplicativo registrou um erro"

# Uma janela em branco tem uma ou poucas cores.
colors=$(identify -format %k "$IMAGE")
[[ "$colors" -ge 50 ]] || fail "a janela está em branco ($colors cores)"
echo "OK: $(xdotool getwindowname "$window") ($(identify -format %wx%h "$IMAGE"), $colors cores)"
