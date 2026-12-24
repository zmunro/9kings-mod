#!/bin/sh
# Installs BepInEx 5.4.23.6 (if not already there), the combat logger and its launcher into the
# 9 Kings game folder. Run from the repo after scripts/build.sh:
#     sh scripts/install.sh ["/path/to/9 Kings"]
# Then set the Steam launch option it prints. Undo with scripts/uninstall.sh.
set -eu
root=$(cd "$(dirname "$0")/.." && pwd -P)
game="${1:-$HOME/Library/Application Support/Steam/steamapps/common/9 Kings}"
dll="$root/build/NineKingsCombatLog.dll"
bep="$root/vendor/bepinex"

[ -d "$game/9Kings.app" ] || { echo "9Kings.app not found in: $game" >&2; exit 1; }
[ -f "$dll" ] || { echo "Build first: sh scripts/build.sh" >&2; exit 1; }
[ -f "$bep/libdoorstop.dylib" ] || { echo "Run sh scripts/fetch-bepinex.sh first" >&2; exit 1; }
if pgrep -f "9Kings.app/Contents/MacOS/9Kings" >/dev/null 2>&1; then
  echo "9 Kings is running. Quit it first." >&2; exit 1
fi
game=$(cd "$game" && pwd -P)
echo "Installing into: $game"

if [ -d "$game/BepInEx/core" ] && [ ! -f "$game/BepInEx/.combatlog-installed-bepinex" ]; then
  echo "An existing BepInEx was found; leaving it as is and adding only the plugin."
else
  mkdir -p "$game/BepInEx"
  rm -rf "$game/BepInEx/core"
  cp -R "$bep/BepInEx/core" "$game/BepInEx/core"
  cp "$bep/libdoorstop.dylib" "$bep/.doorstop_version" "$game/"
  : > "$game/BepInEx/.combatlog-installed-bepinex"
fi

mkdir -p "$game/BepInEx/plugins/NineKingsCombatLog"
cp "$dll" "$game/BepInEx/plugins/NineKingsCombatLog/"
cp "$root/mac/combatlog-run.sh" "$game/"
rm -rf "$game/CombatLog.app"
cp -R "$root/mac/CombatLog.app" "$game/"
chmod 755 "$game/combatlog-run.sh" "$game/CombatLog.app/Contents/MacOS/launch"
xattr -dr com.apple.quarantine "$game/BepInEx" "$game/libdoorstop.dylib" "$game/combatlog-run.sh" "$game/CombatLog.app" 2>/dev/null || true

opt="\"$game/CombatLog.app\" %command%"
printf '%s' "$opt" | pbcopy 2>/dev/null && note=" (copied to the clipboard)" || note=""
echo
echo "Installed. In Steam: right-click 9 Kings > Properties > General > Launch Options, paste$note:"
echo
echo "$opt"
echo
echo "Logs: $game/BepInEx/LogOutput.log and $game/BepInEx/NineKingsCombatLog/"
