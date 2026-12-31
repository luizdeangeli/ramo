#!/usr/bin/env bash
# Run in a fresh Ubuntu container. The first package can be an earlier stable release.
set -euo pipefail
package=${1:?path to the new deb}
appimage=${2:?path to the AppImage}
prior=${3:-}
output=${4:-/tmp/ramo-install}
mkdir -p "$output"

apt-get update -qq
DEBIAN_FRONTEND=noninteractive apt-get install -y xvfb xauth xdotool imagemagick tesseract-ocr python3
if [[ -n "$prior" ]]; then
    DEBIAN_FRONTEND=noninteractive apt-get install -y "$prior"
fi
DEBIAN_FRONTEND=noninteractive apt-get install -y "$package"
dpkg-query -W -f='${Status} ${Version}\n' ramo
build/scripts/smoke.ramo.sh "$output/deb.png" /usr/bin/ramo

# Test the packaged opt-in helper in a disposable data directory.
user_data=$(mktemp -d)
XDG_DATA_HOME="$user_data" ramo-nautilus --enable
test -r "$user_data/nautilus-python/extensions/ramo_extension.py"
python3 -B build/scripts/check-nautilus.ramo.py /usr/share/ramo/nautilus_extension.py
XDG_DATA_HOME="$user_data" ramo-nautilus --disable
test ! -L "$user_data/nautilus-python/extensions/ramo_extension.py"

if [[ -n "$prior" ]]; then
    prior_version=$(dpkg-deb -f "$prior" Version)
    DEBIAN_FRONTEND=noninteractive apt-get install -y --allow-downgrades "$prior"
    [[ "$(dpkg-query -W -f='${Version}' ramo)" == "$prior_version" ]]
    build/scripts/smoke.ramo.sh "$output/downgrade.png" /usr/bin/ramo
fi

apt-get remove -y ramo
[[ ! -e /usr/bin/ramo ]]
[[ ! -e /usr/share/ramo/nautilus_extension.py ]]
# Containers normally lack /dev/fuse. Extract-and-run uses the packaged AppImage runtime.
APPIMAGE_EXTRACT_AND_RUN=1 build/scripts/smoke.ramo.sh "$output/appimage.png" "$appimage"
