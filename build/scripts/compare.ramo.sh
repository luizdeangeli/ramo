#!/usr/bin/env bash
# Compare two profile runs, or the first and last captures of one run.
set -euo pipefail
output=${1:?usage: compare.ramo.sh OUTPUT [REFERENCE]}
reference=${2:-$output}
prefix=
if [[ $# == 1 ]]; then prefix=first-; fi

# Git timestamps are fixed in the fixture. Ignore the history date column
# because the formatting of dates can still depend on the desktop.
mask() {
    local args=()
    if [[ $1 == history ]]; then
        args=(-fill black -draw 'rectangle 860,190 1030,408')
    fi
    convert "$2" "${args[@]}" "$3"
}

compare_page() {
    local page=$1 base=$2 current=$3 diff=$4 result=0
    mask "$page" "$base" "$work/base.png"
    mask "$page" "$current" "$work/current.png"
    compare -metric AE -fuzz 3% "$work/base.png" "$work/current.png" "$diff" 2>"$work/count" || result=$?
    if (( result > 1 )); then cat "$work/count" >&2; exit "$result"; fi
    echo "$page: $(cat "$work/count")" >> "$output/pixels.txt"
    return "$result"
}

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
: > "$output/pixels.txt"
failed=0
for page in history status; do
    compare_page "$page" "$reference/$prefix$page.png" "$output/$page.png" "$output/diff-$page.png" || failed=1
done

# Negative control: a missing toolbar must always be visible in the diff.
convert "$output/history.png" -fill magenta -draw 'rectangle 0,78 1279,130' "$work/changed.png"
if compare_page history "$output/history.png" "$work/changed.png" "$output/control.png"; then
    echo 'Visual comparison missed the control change' >&2
    exit 1
fi
cat "$output/pixels.txt"
exit "$failed"
