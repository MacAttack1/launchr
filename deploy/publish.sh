#!/usr/bin/env bash
# Builds every program for 64-bit Windows into one folder. Runs on Linux, macOS or Windows (Git Bash).
set -euo pipefail
cd "$(dirname "$0")/.."
export AVALONIA_TELEMETRY_OPTOUT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
out=artifacts/app
rm -rf artifacts/app
for project in Session Service Sensors Setup SignIn Launcher; do
  dotnet publish "src/Nightglass.$project" -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -p:DebugType=none -o "$out" --nologo -v quiet
done
# Intel's PresentMon measures frame times for the performance overlay. The hash keeps out anything but this exact file.
monitor=artifacts/tools/PresentMon-2.6.1.exe
monitor_hash=809c339627136cb618b1c702a330045614d90bed42a9a4c74f0d817d8142845a
if ! echo "$monitor_hash  $monitor" | sha256sum -c --status 2>/dev/null; then
  mkdir -p artifacts/tools
  curl -fsSL --retry 3 -o "$monitor" https://github.com/GameTechDev/PresentMon/releases/download/v2.6.1/PresentMon-2.6.1-x64.exe
  echo "$monitor_hash  $monitor" | sha256sum -c --quiet
fi
cp "$monitor" "$out/PresentMon.exe"
cp LICENSES.md src/Nightglass.SignIn/licenses/WebView2.txt src/Nightglass.Service/licenses/PresentMon.txt "$out/"
mkdir -p "$out/plugins"
du -sh "$out"
