#!/usr/bin/env bash
# Confere se o smoke.ramo.sh reprova um aplicativo que abre, mas não consegue ler o repositório.
#
#   build/scripts/smoke-check.ramo.sh PASTA_DAS_IMAGENS COMANDO [ARGUMENTOS...]
#
# Usa os mesmos programas do smoke.ramo.sh.
set -euo pipefail

[[ $# -ge 2 ]] || { sed -n '2,/^set/{/^#/p}' "$0" >&2; exit 2; }
SMOKE="$(dirname "$(realpath "${BASH_SOURCE[0]}")")/smoke.ramo.sh"
IMAGES=$1
shift
REAL_GIT=$(command -v git)
WORK=$(mktemp -d)
trap 'rm -rf "$WORK"' EXIT

# Um git que falha em um só comando, o que mostra um erro, ou que diz que não há commits, o que deixa o histórico vazio.
for broken in log stash empty; do
    command=$broken
    failure='echo "fatal: falha simulada" >&2; exit 128'
    [[ $broken != empty ]] || { command=log; failure="exit 0"; }
    mkdir "$WORK/$broken"
    cat > "$WORK/$broken/git" << EOF
#!/usr/bin/env bash
[[ " \$* " != *" $command "* ]] || { $failure; }
exec "$REAL_GIT" "\$@"
EOF
    chmod +x "$WORK/$broken/git"
done

check() {
    if PATH="$WORK/$1:$PATH" "$SMOKE" "$IMAGES/reprovado-$1.png" "${@:3}" > "$WORK/$1.txt" 2>&1; then
        echo "ERRO: o teste de abertura aprovou um aplicativo com o git defeituoso ($1)" >&2
        return 1
    fi
    grep -F "ERRO: $2" "$WORK/$1.txt" || { cat "$WORK/$1.txt" >&2; return 1; }
}

check empty "a janela não mostra: 'Commit 1' 'Commit 2' 'Commit 3'" "$@" &
empty=$!
check log "a janela mostra um erro" "$@" &
history=$!
check stash "a janela mostra um erro" "$@" &
notice=$!
failed=0
wait "$empty" || failed=1
wait "$history" || failed=1
wait "$notice" || failed=1
exit "$failed"
