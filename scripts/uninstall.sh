#!/bin/sh
# Removes the combat logger, its launcher, and BepInEx if this installer put it there.
#     sh scripts/uninstall.sh ["/path/to/9 Kings"]
# Also clear the Launch Options line in Steam. Your logs in BepInEx/NineKingsCombatLog are kept
# unless you pass --delete-logs.
set -eu
del_logs=0
if [ "${1:-}" = "--delete-logs" ]; then del_logs=1; shift; fi
game="${1:-$HOME/Library/Application Support/Steam/steamapps/common/9 Kings}"
[ -d "$game/9Kings.app" ] || { echo "9Kings.app not found in: $game" >&2; exit 1; }
if pgrep -f "9Kings.app/Contents/MacOS/9Kings" >/dev/null 2>&1; then
  echo "9 Kings is running. Quit it first." >&2; exit 1
fi
rm -rf "$game/BepInEx/plugins/NineKingsCombatLog" "$game/CombatLog.app" "$game/combatlog-run.sh"
if [ -f "$game/BepInEx/.combatlog-installed-bepinex" ]; then
  rm -rf "$game/BepInEx/core" "$game/BepInEx/cache" "$game/BepInEx/patchers" "$game/BepInEx/.combatlog-installed-bepinex" \
         "$game/libdoorstop.dylib" "$game/.doorstop_version"
  rm -f "$game/BepInEx/config/BepInEx.cfg"
fi
rm -f "$game/BepInEx/config/ninekings.combatlog.cfg"
if [ $del_logs = 1 ]; then rm -rf "$game/BepInEx/NineKingsCombatLog"; fi
# Remove BepInEx entirely if nothing else is left in it but logs we were told to delete.
if [ -d "$game/BepInEx" ] && [ -z "$(find "$game/BepInEx" -type f ! -name '*.log' ! -name '.DS_Store' 2>/dev/null)" ]; then
  rm -rf "$game/BepInEx"
fi
echo "Uninstalled. Now clear 9 Kings' Launch Options in Steam (Properties > General)."
echo "To be sure the game files are original: Steam > 9 Kings > Properties > Installed Files > Verify integrity."
