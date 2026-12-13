#!/usr/bin/env bash
# Build and copy the plugin into the local lab server (hoster_policy -> <server>/AppData).
set -euo pipefail
cd "$(dirname "$0")/src"
dotnet build -c Release -nologo -v q
LAB="$HOME/scpsl-lab/server/AppData/SCP Secret Laboratory/LabAPI"
mkdir -p "$LAB/plugins/global" "$LAB/dependencies/global"
cp bin/Release/ScpSlEmotes.dll "$LAB/plugins/global/"
cp "$HOME/.nuget/packages/lib.harmony/2.4.2/lib/net48/0Harmony.dll" "$LAB/dependencies/global/"
echo "deployed to $LAB"
