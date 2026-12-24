#!/bin/sh
# Builds build/NineKingsCombatLog.dll against your installed game. Needs the .NET SDK (8+).
set -eu
root=$(cd "$(dirname "$0")/.." && pwd -P)
[ -f "$root/vendor/bepinex/BepInEx/core/BepInEx.dll" ] || sh "$root/scripts/fetch-bepinex.sh"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
dotnet=$(command -v dotnet || echo "$HOME/.dotnet/dotnet")
"$dotnet" build "$root/src/CombatLog/CombatLog.csproj" -c Release "$@"
