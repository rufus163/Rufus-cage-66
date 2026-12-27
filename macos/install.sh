#!/bin/bash
# Installs (or upgrades) Claude Cage for macOS. Everything goes into ~/.goldcage and Applications; nothing needs sudo.
#   bash install.sh [--proxy PORT] [--workspace FOLDER]
set -euo pipefail
cd "$(dirname "$0")"
[ "$(uname -s)" = Darwin ] || { echo "This is for macOS." >&2; exit 1; }
[ "$(id -u)" != 0 ] || { echo "Please run this without sudo." >&2; exit 1; }
[ "$(sw_vers -productVersion | cut -d. -f1)" -ge 13 ] || { echo "Claude Cage needs macOS 13 or newer." >&2; exit 1; }
home="${GOLDCAGE_HOME:-$HOME/.goldcage}"; src="$home/src"
own="$HOME/Applications"; apps="$own"; [ ! -w /Applications ] || apps=/Applications
mkdir -p "$home"; chmod 700 "$home"

if [ "$(pwd -P)" != "$( [ -d "$src" ] && cd "$src" && pwd -P )" ]; then
  new="$(mktemp -d "$home/src-new.XXXXXX")"
  cp -R claudecage install.sh compose.yaml compose.native.yaml compose.nodmi.yaml engine.list gateway desktop native app LICENSE README.md "$new/"
  ln -s claudecage "$new/goldcage"     # its name before; what was set up then still calls it
  xattr -dr com.apple.quarantine "$new" 2>/dev/null || true
  if [ -d "$src" ]; then old="$home/src-old"; [ ! -d "$old" ] || mv "$old" "$(mktemp -d)/"; mv "$src" "$old"; fi
  mv "$new" "$src"
fi
chmod +x "$src/claudecage" "$src/app/build.sh" "$src"/native/run "$src"/native/selftest

if ! xcode-select -p >/dev/null 2>&1 && [ -t 0 ]; then   # Apple's compiler, for the native window
  echo "Apple's command line tools are needed for the app. In the window that opens, click Install."
  echo "This goes on by itself when they are ready. To skip them and use a browser window instead, press Return."
  xcode-select --install >/dev/null 2>&1 || true
  until xcode-select -p >/dev/null 2>&1; do if read -r -t 5 _; then break; fi; done
fi
if xcode-select -p >/dev/null 2>&1; then
  echo "Building the two apps, Claude Cage and Claude Cage Native..."
  ok=''; bash "$src/app/build.sh" "$src/claudecage" "$apps" && ok=1
  if [ -z "$ok" ] && [ "$apps" != "$own" ]; then     # not allowed there
    apps="$own"; bash "$src/app/build.sh" "$src/claudecage" "$apps" && ok=1
  fi
  if [ -n "$ok" ]; then
    echo "They are in $apps."
    # An open window would go on as the old version; the desktop keeps running. The app that started this closes by itself.
    for open in GoldCage ClaudeCage ClaudeCageNative; do for pid in $(pgrep -u "$(id -u)" -x "$open" || true); do [ "$pid" = "${CAGE_APP_PID:-}" ] || kill "$pid" || true; done; done
    for was in "$own/GoldCage.app" "$own/Claude Cage.app" "$own/Claude Cage Native.app"; do    # what it was called, and where it was, before
      [ -d "$was" ] && [ "$own" != "$apps" -o "$was" = "$own/GoldCage.app" ] || continue
      case "$(defaults read "$was/Contents/Info" CFBundleIdentifier 2>/dev/null)" in local.goldcage.app|local.goldcage.native) mv "$was" "$(mktemp -d)/" && moved=1 ;; esac
    done
    [ -z "${moved:-}" ] || echo "The old one in your home folder's Applications is gone. If its icon is still in your Dock, drag it out and add the new one."
  else echo "The apps could not be built; the desktop will open in a browser window instead."; fi
else
  echo "Apple's command line tools are not installed, so the desktop will open in a browser window for now."
  echo "For the native app: run  xcode-select --install  and then this installer again."
fi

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
  echo "Upgraded. Rebuilding the desktop with your data kept..."; "$src/claudecage" upgrade
  [ -z "${CAGE_APP_PID:-}" ] || exit 0      # started from the app, which opens itself again
  exec "$src/claudecage" open
fi
exec "$src/claudecage" setup "$@"
