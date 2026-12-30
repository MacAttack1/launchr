#!/usr/bin/env bash
# Makes the release zip and its notes: deploy/package.sh 0.2.0
set -euo pipefail
cd "$(dirname "$0")/.."
version=${1:?version}
built=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
[ "$version" = "$built" ] || { echo "The tag says $version, Directory.Build.props says $built." >&2; exit 1; }
out=artifacts/release
rm -rf "$out"; mkdir -p "$out"
awk -v v="$version" '/^## /{on=($2==v);next} on' CHANGELOG.md | sed '/./,$!d' > "$out/notes.md"
[ -s "$out/notes.md" ] || { echo "CHANGELOG.md has no part for $version." >&2; exit 1; }
[ -n "${SKIP_PUBLISH:-}" ] || deploy/publish.sh
root=$out/LAUNCHR-$version
mkdir -p "$root/docs"
cp -r artifacts/app "$root/app"
cp deploy/Build-LaunchrIso.ps1 deploy/autounattend.template.xml deploy/install.cmd deploy/SetupComplete.cmd README.md CHANGELOG.md LICENSES.md "$root/"
cp -r docs/. "$root/docs/"
(cd "$out" && zip -qr "LAUNCHR-$version.zip" "LAUNCHR-$version")
# Devices with Nightglass 0.6.0 or older look for a file with the old name. It holds only what an update needs.
(cd "$out" && mkdir "Nightglass-$version" && mv "LAUNCHR-$version/app" "Nightglass-$version/app" && zip -qr "Nightglass-$version.zip" "Nightglass-$version" && rm -r "Nightglass-$version" "LAUNCHR-$version")
ls -l "$out"
