#!/bin/bash
# Installs (or upgrades) Claude Cage for macOS. Everything goes into ~/.goldcage and ~/Applications; nothing needs sudo.
#   bash install.sh [--proxy PORT] [--workspace FOLDER]
set -euo pipefail
cd "$(dirname "$0")"
[ "$(uname -s)" = Darwin ] || { echo "This is for macOS." >&2; exit 1; }
[ "$(id -u)" != 0 ] || { echo "Please run this without sudo." >&2; exit 1; }
[ "$(sw_vers -productVersion | cut -d. -f1)" -ge 13 ] || { echo "Claude Cage needs macOS 13 or newer." >&2; exit 1; }
home="${GOLDCAGE_HOME:-$HOME/.goldcage}"; src="$home/src"; app="$HOME/Applications/Claude Cage.app"
mkdir -p "$home"; chmod 700 "$home"

if [ "$(pwd -P)" != "$( [ -d "$src" ] && cd "$src" && pwd -P )" ]; then
  new="$(mktemp -d "$home/src-new.XXXXXX")"
  cp -R goldcage install.sh compose.yaml compose.native.yaml compose.nodmi.yaml engine.list gateway desktop native app LICENSE README.md "$new/"
  xattr -dr com.apple.quarantine "$new" 2>/dev/null || true
  if [ -d "$src" ]; then old="$home/src-old"; [ ! -d "$old" ] || mv "$old" "$(mktemp -d)/"; mv "$src" "$old"; fi
  mv "$new" "$src"
fi
chmod +x "$src/goldcage" "$src/app/build.sh" "$src"/native/run "$src"/native/selftest

if ! xcode-select -p >/dev/null 2>&1 && [ -t 0 ]; then   # Apple's compiler, for the native window
  echo "Apple's command line tools are needed for the app. In the window that opens, click Install."
  echo "This goes on by itself when they are ready. To skip them and use a browser window instead, press Return."
  xcode-select --install >/dev/null 2>&1 || true
  until xcode-select -p >/dev/null 2>&1; do if read -r -t 5 _; then break; fi; done
fi
if xcode-select -p >/dev/null 2>&1; then
  echo "Building the Claude Cage app..."
  if bash "$src/app/build.sh" "$src/goldcage" "$app"; then
    was="$HOME/Applications/GoldCage.app"     # what the app was called before; the desktop itself is not affected
    if [ -d "$was" ] && [ "$(defaults read "$was/Contents/Info" CFBundleIdentifier 2>/dev/null)" = local.goldcage.app ]; then
      pkill -u "$(id -u)" -x GoldCage || true
      mv "$was" "$(mktemp -d)/" && echo "GoldCage is now called Claude Cage. If its old icon is still in your Dock, drag it out and add the new one."
    fi
  else echo "The app could not be built; the desktop will open in a browser window instead."; fi
else
  echo "Apple's command line tools are not installed, so the desktop will open in a browser window for now."
  echo "For the native app: run  xcode-select --install  and then this installer again."
fi

link=''
for d in /opt/homebrew/bin /usr/local/bin "$HOME/.local/bin"; do
  if [ -d "$d" ] && [ -w "$d" ] || [ "$d" = "$HOME/.local/bin" ]; then mkdir -p "$d"
    [ -e "$d/goldcage" ] && [ ! -L "$d/goldcage" ] && continue
    ln -sf "$src/goldcage" "$d/goldcage"; link="$d/goldcage"; break; fi
done
case ":$PATH:" in *":$(dirname "${link:-/}"):"*) ;; *) echo "Add this to ~/.zshrc to use the goldcage command everywhere:  export PATH=\"\$PATH:$(dirname "$link")\"" ;; esac

if [ -f "$home/profiles/default/config" ] && [ $# = 0 ]; then
  echo "Upgraded. Rebuilding the desktop with your data kept..."; exec "$src/goldcage" upgrade
fi
exec "$src/goldcage" setup "$@"
