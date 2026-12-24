#!/bin/sh
# Downloads the official BepInEx 5.4.23.6 macOS universal zip into vendor/ (git-ignored) and checks
# its SHA-256 against the value published on the GitHub release.
set -eu
root=$(cd "$(dirname "$0")/.." && pwd -P)
zip="$root/vendor/BepInEx_macos_universal_5.4.23.6.zip"
sha=2e711e21f6570da964fce4654b1976500dbe043f61778bce0008500078564638
mkdir -p "$root/vendor"
if [ ! -f "$zip" ]; then
  curl -fL -o "$zip" https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_macos_universal_5.4.23.6.zip
fi
echo "$sha  $zip" | shasum -a 256 -c -
rm -rf "$root/vendor/bepinex"
mkdir -p "$root/vendor/bepinex"
unzip -q "$zip" -d "$root/vendor/bepinex"
echo "BepInEx extracted to vendor/bepinex"
