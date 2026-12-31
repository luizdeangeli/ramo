#!/usr/bin/env bash
set -euo pipefail

source_file=/usr/share/ramo/nautilus_extension.py
data_directory=${XDG_DATA_HOME:-${HOME}/.local/share}
extension_directory="$data_directory/nautilus-python/extensions"
extension_link="$extension_directory/ramo_extension.py"
linked_file=$(readlink "$extension_link" || true)

case "${1:-}" in
    --enable)
        [[ -f "$source_file" ]] || { echo "Ramo Nautilus extension file is missing" >&2; exit 1; }
        if [[ "$linked_file" == "$source_file" ]]; then exit 0; fi
        if [[ -e "$extension_link" || -L "$extension_link" ]]; then
            echo "Another extension already uses $extension_link" >&2
            exit 1
        fi
        mkdir -p "$extension_directory"
        ln -sT "$source_file" "$extension_link"
        ;;
    --disable)
        if [[ "$linked_file" == "$source_file" ]]; then
            unlink "$extension_link"
        fi
        ;;
    *)
        echo "Usage: ramo-nautilus --enable | --disable" >&2
        exit 2
        ;;
esac
