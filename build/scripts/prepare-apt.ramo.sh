#!/usr/bin/env bash
# Prepare a signed directory for an already promoted stable release.
set -euo pipefail

package=$(realpath "${1:?path to the stable .deb}")
target=${2:?empty output directory}
fingerprint=${3:?full fingerprint of the release signing key}
metadata=${4:?GitHub release metadata JSON}
version=$(dpkg-deb -f "$package" Version)
[[ "$version" =~ ^(.+)\+ramo([1-9][0-9]*)$ ]]
tag="ramo-${BASH_REMATCH[1]}-${BASH_REMATCH[2]}"
python3 - "$metadata" "$package" "$tag" <<'VERIFY_RELEASE'
import hashlib
import json
from pathlib import Path
import sys

metadata, package, tag = sys.argv[1:]
release = json.loads(Path(metadata).read_text())
if release.get("tag_name") != tag or release.get("draft") is not False or release.get("prerelease") is not False:
    raise SystemExit("The package must belong to a promoted stable release.")
name = Path(package).name
asset = next((item for item in release.get("assets", []) if item.get("name") == name), None)
with open(package, "rb") as stream:
    digest = "sha256:" + hashlib.file_digest(stream, "sha256").hexdigest()
if not asset or asset.get("digest") != digest:
    raise SystemExit("The package digest differs from the stable release asset.")
VERIFY_RELEASE
[[ "$fingerprint" =~ ^[[:xdigit:]]{40}$ || "$fingerprint" =~ ^[[:xdigit:]]{64}$ ]]
[[ "$(dpkg-deb -f "$package" Package)" == ramo ]]
architecture=$(dpkg-deb -f "$package" Architecture)
[[ "$architecture" == amd64 || "$architecture" == arm64 ]]
mkdir -p "$target"
[[ -z "$(ls -A "$target")" ]] || { echo "Use an empty output directory." >&2; exit 1; }
target=$(realpath "$target")
umask 022

dist="dists/stable"
binary="$dist/main/binary-$architecture"
mkdir -p "$target/pool/main/r/ramo" "$target/$binary"
install -m644 "$package" "$target/pool/main/r/ramo/$(basename "$package")"
(
    cd "$target"
    dpkg-scanpackages --arch "$architecture" pool > "$binary/Packages"
    gzip -n -c "$binary/Packages" > "$binary/Packages.gz"
    apt-ftparchive \
        -o APT::FTPArchive::Release::Origin=Ramo \
        -o APT::FTPArchive::Release::Label=Ramo \
        -o APT::FTPArchive::Release::Suite=stable \
        -o APT::FTPArchive::Release::Codename=stable \
        -o APT::FTPArchive::Release::Components=main \
        -o "APT::FTPArchive::Release::Architectures=$architecture" \
        release "$dist" > "$dist/Release.tmp"
    printf 'Valid-Until: %s\n' "$(date -u -R -d '+14 days')" >> "$dist/Release.tmp"
    mv "$dist/Release.tmp" "$dist/Release"
    gpg --batch --yes --local-user "$fingerprint" --output "$dist/InRelease" --clearsign "$dist/Release"
    gpg --batch --yes --local-user "$fingerprint" --output "$dist/Release.gpg" --detach-sign "$dist/Release"
    gpg --batch --export "$fingerprint" > ramo-archive-keyring.gpg
    chmod 644 ramo-archive-keyring.gpg "$dist/InRelease" "$dist/Release.gpg"
    gpgv --keyring "$target/ramo-archive-keyring.gpg" "$dist/InRelease"
)
