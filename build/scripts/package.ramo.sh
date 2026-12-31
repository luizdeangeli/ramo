#!/usr/bin/env bash
# Gera o pacote .deb e o AppImage deste produto, sem sudo.
#
#   build/scripts/package.ramo.sh [--no-appimage] [DIR_DE_SAIDA]     (padrão: build/dist)
#
# Variáveis opcionais:
#   DOTNET      executável do SDK do .NET 10 (padrão: .dotnet/dotnet do projeto; senão, o do PATH)
#   RUNTIME     linux-x64 (padrão) ou linux-arm64 (o AppImage só é gerado para x64)
#   REVISION    revisão do pacote (padrão: 1), resultando em <VERSION>+<id><REVISION>
#   MAINTAINER  responsável gravado no .deb
#   AOT         1 ou 0; o padrão é compilar em AOT somente se houver clang
set -euo pipefail

ROOT=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
RES="$ROOT/build/resources/ramo"
APPIMAGETOOL_URL=https://github.com/AppImage/appimagetool/releases/download/1.9.1/appimagetool-x86_64.AppImage
APPIMAGETOOL_SHA=ed4ce84f0d9caff66f50bcca6ff6f35aae54ce8135408b3fa33abfc3cb384eb0
APPIMAGERUNTIME_URL=https://github.com/AppImage/type2-runtime/releases/download/20251108/runtime-x86_64
APPIMAGERUNTIME_SHA=2fca8b443c92510f1483a883f60061ad09b46b978b2631c807cd873a47ec260d

appimage=1
if [[ "${1:-}" == --no-appimage ]]; then appimage=0; shift; fi
mkdir -p "${1:-$ROOT/build/dist}"
OUT=$(cd "${1:-$ROOT/build/dist}" && pwd)

# O nome do produto vem do csproj, o mesmo lugar que o aplicativo usa (src/Brand.cs)
NAME=$(sed -n 's:.*<Product>\(.*\)</Product>.*:\1:p' "$ROOT/src/SourceGit.csproj")
ID=$(tr 'A-Z ' 'a-z-' <<< "$NAME")
[[ "$ID" =~ ^[a-z0-9][a-z0-9.+-]+$ ]] || { echo "<Product> do src/SourceGit.csproj não serve como nome de pacote: '$NAME'" >&2; exit 1; }
REVISION=${REVISION:-1}
[[ "$REVISION" =~ ^[1-9][0-9]{0,5}$ ]] || { echo "REVISION deve ser um número: $REVISION" >&2; exit 1; }
VERSION="$(tr -d '[:space:]' < "$ROOT/VERSION")+$ID$REVISION"
MAINTAINER=${MAINTAINER:-luizdeangeli <5221774+luizdeangeli@users.noreply.github.com>}

RUNTIME=${RUNTIME:-linux-x64}
case "$RUNTIME" in
    linux-x64)   ARCH=amd64;;
    linux-arm64) ARCH=arm64; appimage=0;;
    *) echo "RUNTIME desconhecido: $RUNTIME" >&2; exit 1;;
esac

if [[ -z "${DOTNET:-}" ]]; then
    if [[ -x "$ROOT/.dotnet/dotnet" ]]; then DOTNET="$ROOT/.dotnet/dotnet"; else DOTNET=$(command -v dotnet); fi
fi
export DOTNET_ROOT=${DOTNET_ROOT:-$(dirname "$(readlink -f "$DOTNET")")}
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

if [[ -z "${AOT:-}" ]]; then
    if command -v clang > /dev/null; then AOT=1; else AOT=0; fi
fi
if [[ "$AOT" == 1 ]]; then aot_args=(); else aot_args=(-p:DisableAOT=true); fi

WORK=$(mktemp -d)
trap 'rm -rf "$WORK"' EXIT
umask 022

echo "==> $NAME $VERSION ($RUNTIME, AOT=$AOT)"
"$DOTNET" publish "$ROOT/src/SourceGit.csproj" -c Release -r "$RUNTIME" --self-contained true \
    -nr:false -p:UseSharedCompilation=false -p:DebugType=none -p:PackageRevision="$REVISION" "${aot_args[@]}" -o "$WORK/app"

rm -f "$WORK"/app/*.pdb "$WORK"/app/*.dbg "$WORK"/app/libcoreclrtraceptprovider.so # este último exigiria lttng-ust
mv "$WORK/app/SourceGit" "$WORK/app/$ID"
find "$WORK/app" -type f -exec chmod 644 {} +
chmod 755 "$WORK/app/$ID"
[[ ! -f "$WORK/app/createdump" ]] || chmod 755 "$WORK/app/createdump"

fill() { # fill MODELO DESTINO
    sed -e "s|@NAME@|$NAME|g" -e "s|@ID@|$ID|g" -e "s|@VERSION@|$VERSION|g" -e "s|@ARCH@|$ARCH|g" \
        -e "s|@MAINTAINER@|$MAINTAINER|g" -e "s|@SIZE@|${SIZE:-0}|g" -e "s|@GLIBC@|${GLIBC:-2.27}|g" "$1" > "$2"
}

# Árvore comum ao .deb e ao AppImage
TREE="$WORK/tree"
mkdir -p "$TREE/opt" "$TREE/usr/bin" "$TREE/usr/share/applications" "$TREE/usr/share/doc/$ID"
cp -r "$WORK/app" "$TREE/opt/$ID"
ln -s "../../opt/$ID/$ID" "$TREE/usr/bin/$ID"
fill "$RES/app.desktop.in" "$TREE/usr/share/applications/$ID.desktop"
for s in 16 24 32 48 64 128 256 512; do
    install -Dm644 "$RES/icon-$s.png" "$TREE/usr/share/icons/hicolor/${s}x$s/apps/$ID.png"
done
install -Dm644 "$RES/icon.svg" "$TREE/usr/share/icons/hicolor/scalable/apps/$ID.svg"
{
    echo "$NAME é derivado do SourceGit: https://github.com/sourcegit-org/sourcegit"
    echo
    cat "$ROOT/LICENSE"
} > "$TREE/usr/share/doc/$ID/copyright"
install -m644 "$ROOT/THIRD-PARTY-LICENSES.md" "$TREE/usr/share/doc/$ID/"

# .deb. Os gatilhos do sistema atualizam os caches de ícones e de .desktop: não há scripts de instalação.
DEB="$WORK/deb"
cp -a "$TREE" "$DEB"
install -Dm644 "$RES/nautilus_extension.py" "$DEB/usr/share/ramo/nautilus_extension.py"
install -Dm755 "$RES/nautilus_toggle.sh" "$DEB/usr/bin/ramo-nautilus"
mkdir "$DEB/DEBIAN"
SIZE=$(du -sk "$DEB" | cut -f1)
GLIBC=$(find "$TREE/opt" -type f \( -name '*.so' -o -name "$ID" \) -exec objdump -T {} + 2> /dev/null |
    grep -o 'GLIBC_[0-9.]*' | sed 's/GLIBC_//' | sort -Vu | tail -1 || true)
fill "$RES/control.in" "$DEB/DEBIAN/control"
files=("${ID}_${VERSION}_$ARCH.deb")
dpkg-deb -Zxz --root-owner-group --build "$DEB" "$OUT/${files[0]}"

fetch() { # fetch URL SHA256 DESTINO
    curl -4 -fsSL --retry 3 -o "$3" "$1" && echo "$2  $3" | sha256sum -c --quiet
}
build_appimage() {
    fetch "$APPIMAGETOOL_URL" "$APPIMAGETOOL_SHA" "$WORK/appimagetool" || return 1
    fetch "$APPIMAGERUNTIME_URL" "$APPIMAGERUNTIME_SHA" "$WORK/runtime" || return 1
    chmod +x "$WORK/appimagetool"
    ln -s "opt/$ID/$ID" "$TREE/AppRun"
    ln -s "usr/share/applications/$ID.desktop" "$TREE/$ID.desktop"
    cp "$RES/icon-256.png" "$TREE/$ID.png"
    (cd "$WORK" && ARCH=x86_64 ./appimagetool --appimage-extract-and-run --no-appstream \
        --runtime-file "$WORK/runtime" "$TREE" "$OUT/$NAME-$VERSION-x86_64.AppImage")
}
if [[ $appimage == 1 ]]; then
    build_appimage || { echo "ERRO: o AppImage não foi gerado. O .deb está pronto; para gerar só ele, use --no-appimage." >&2; exit 1; }
    files+=("$NAME-$VERSION-x86_64.AppImage")
fi

(cd "$OUT" && sha256sum "${files[@]}" > SHA256SUMS)

ls -lh "$OUT"
