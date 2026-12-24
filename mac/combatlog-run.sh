#!/bin/sh
# Starts 9 Kings with BepInEx (Doorstop) and the combat logger, natively (arm64 on Apple Silicon).
# Installed beside 9Kings.app by scripts/install.sh. Steam launch option:
#     "<game folder>/CombatLog.app" %command%
# %command% expands to the game's .app (or its binary). Without the loader the game starts unmodded.
# Approach adapted from rashadnaqeeb/9kings-access (MIT): open(1) the game's own bundle with the
# Doorstop variables and Steam's variables, and wait for it so Steam shows the game as running.
set -eu

game_dir=$(cd "$(dirname "$0")" && pwd -P)
log="$game_dir/BepInEx/combatlog-launch.log"
mkdir -p "$game_dir/BepInEx"
{
  echo "---- $(date) ----"
  echo "args: $*"
} >>"$log" 2>/dev/null || true

app="${1:-$game_dir/9Kings.app}"
[ $# -gt 0 ] && shift
case "$app" in
  *.app) ;;
  *) app=$(cd "$(dirname "$app")/../.." && pwd -P) ;;   # a path to Contents/MacOS/9Kings
esac
[ -d "$app" ] || app="$game_dir/9Kings.app"

arch=x86_64
[ "$(sysctl -n hw.optional.arm64 2>/dev/null || echo 0)" = 1 ] && arch=arm64

target="$game_dir/BepInEx/core/BepInEx.Preloader.dll"
doorstop="$game_dir/libdoorstop.dylib"
if [ ! -f "$target" ] || [ ! -f "$doorstop" ]; then
  echo "loader missing; starting unmodded" >>"$log" 2>/dev/null || true
  exec open -W "$app" --args "$@"
fi

inherited="${DYLD_INSERT_LIBRARIES:-${STEAM_DYLD_INSERT_LIBRARIES:-}}"
insert="$doorstop${inherited:+:$inherited}"

set -- --arch "$arch" \
  --env DOORSTOP_ENABLED=1 \
  --env "DOORSTOP_TARGET_ASSEMBLY=$target" \
  --env DOORSTOP_IGNORE_DISABLED_ENV=0 \
  --env "DYLD_INSERT_LIBRARIES=$insert" \
  --env "DYLD_LIBRARY_PATH=$game_dir${DYLD_LIBRARY_PATH:+:$DYLD_LIBRARY_PATH}"
for name in $(env | sed -n 's/^\(Steam[A-Za-z0-9_]*\)=.*/\1/p; s/^\(SteamAppId\|SteamGameId\)=.*/\1/p' | sort -u); do
  set -- "$@" --env "$name=$(printenv "$name")"
done
echo "open $* $app" >>"$log" 2>/dev/null || true
exec open -W "$@" "$app"
