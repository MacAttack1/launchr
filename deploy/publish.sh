#!/usr/bin/env bash
# Builds every program for 64-bit Windows into one folder. Runs on Linux, macOS or Windows (Git Bash).
set -euo pipefail
cd "$(dirname "$0")/.."
export AVALONIA_TELEMETRY_OPTOUT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
out=artifacts/app
rm -rf artifacts/app
for project in Session Service Setup SignIn Launcher; do
  dotnet publish "src/Nightglass.$project" -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -p:DebugType=none -o "$out" --nologo -v quiet
done
cp LICENSES.md src/Nightglass.SignIn/licenses/WebView2.txt "$out/"
mkdir -p "$out/plugins"
du -sh "$out"
