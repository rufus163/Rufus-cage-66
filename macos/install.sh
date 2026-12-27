#!/bin/bash
# Installs (or updates) Claude Cage Native. Everything goes into ~/.goldcage and Applications; nothing needs sudo.
#   bash install.sh [--proxy PORT] [--workspace FOLDER]
# To start over, or to get rid of it: bash remove.sh
set -euo pipefail
cd "$(dirname "$0")"
[ "$(uname -s)" = Darwin ] || { echo "This is for macOS." >&2; exit 1; }
[ "$(id -u)" != 0 ] || { echo "Please run this without sudo." >&2; exit 1; }
[ "$(sw_vers -productVersion | cut -d. -f1)" -ge 13 ] || { echo "Claude Cage needs macOS 13 or newer." >&2; exit 1; }
home="${GOLDCAGE_HOME:-$HOME/.goldcage}"; src="$home/src"
own="$HOME/Applications"; apps="$own"; [ ! -w /Applications ] || apps=/Applications
mkdir -p "$home"; chmod 700 "$home"

if ! xcode-select -p >/dev/null 2>&1; then   # Apple's compiler: the app is built here, on your Mac
  echo "Apple's command line tools are needed to build the app. In the window that opens, click Install. This goes on by itself when they are ready."
  xcode-select --install >/dev/null 2>&1 || true
  [ -t 0 ] || { echo "Run this again once they are installed." >&2; exit 1; }
  until xcode-select -p >/dev/null 2>&1; do sleep 5; done
fi

new=''; [ "$(pwd -P)" = "$( [ -d "$src" ] && cd "$src" && pwd -P )" ] || new="$(mktemp -d "$home/src-new.XXXXXX")"
if [ -n "$new" ]; then
  cp -R claudecage install.sh remove.sh compose.yaml compose.native.yaml compose.nodmi.yaml engine.list gateway desktop native app LICENSE README.md "$new/"
  ln -s claudecage "$new/goldcage"     # its name before; what was set up then still calls it
  xattr -dr com.apple.quarantine "$new" 2>/dev/null || true
fi
from="${new:-$src}"; chmod +x "$from/claudecage" "$from"/native/run "$from"/native/selftest

echo "Building Claude Cage Native..."
if ! bash "$from/app/build.sh" "$src/claudecage" "$apps" "$from/bin"; then     # perhaps it may not write there
  [ "$apps" != "$own" ] && apps="$own" && bash "$from/app/build.sh" "$src/claudecage" "$apps" "$from/bin" || { [ -z "$new" ] || rm -rf "${new:?}"; echo "The app could not be built; the lines above say why. What you had before is unchanged." >&2; exit 1; }
fi
if [ -n "$new" ]; then
  if [ -d "$src" ]; then old="$home/src-old"; [ ! -d "$old" ] || mv "$old" "$(mktemp -d)/"; mv "$src" "$old"; fi
  mv "$new" "$src"
fi
echo "It is in $apps."

# An open window would go on as the old version; the cage keeps running. The app that started this closes by itself.
by="$(ps -o comm= -p "${CAGE_APP_PID:-0}" 2>/dev/null || true)"
for open in GoldCage ClaudeCage ClaudeCageNative; do for pid in $(pgrep -u "$(id -u)" -x "$open" || true); do [ "$pid" = "${CAGE_APP_PID:-}" ] || kill "$pid" || true; done; done
# Until version 1.5 there was a second app, a whole Linux desktop in a window. It is no longer part of this.
gone=''
for was in {/Applications,"$own"}/{"Claude Cage","GoldCage","Claude Cage Native"}.app; do
  [ -d "$was" ] && [ "$was" != "$apps/Claude Cage Native.app" ] || continue
  case "$(defaults read "$was/Contents/Info" CFBundleIdentifier 2>/dev/null)" in local.goldcage.app|local.goldcage.native) mv "$was" "$(mktemp -d)/" 2>/dev/null && gone=1 || echo "Please drag this one to the Trash; it is no longer needed: $was" ;; esac
done
[ -z "$gone" ] || echo "The older app is gone. If its icon is still in your Dock, drag it out."

link=''
for d in /opt/homebrew/bin /usr/local/bin "$HOME/.local/bin"; do
  if [ -d "$d" ] && [ -w "$d" ] || [ "$d" = "$HOME/.local/bin" ]; then mkdir -p "$d"
    [ -e "$d/claudecage" ] && [ ! -L "$d/claudecage" ] && continue
    ln -sf "$src/claudecage" "$d/claudecage"; link="$d/claudecage"
    [ ! -L "$d/goldcage" ] || ln -sf "$src/claudecage" "$d/goldcage"      # the name it had before keeps working
    break; fi
done
case ":$PATH:" in *":$(dirname "${link:-/}"):"*) ;; *) echo "Add this to ~/.zshrc to use the claudecage command everywhere:  export PATH=\"\$PATH:$(dirname "$link")\"" ;; esac

if [ -f "$home/profiles/default/config" ] && [ $# = 0 ]; then
  echo "Updating the cage; your logins and data stay..."; "$src/claudecage" upgrade
  case "$by" in */ClaudeCageNative) exit 0 ;; esac      # started from the app, which opens itself again
else "$src/claudecage" setup "$@"; fi
exec "$src/claudecage" open
