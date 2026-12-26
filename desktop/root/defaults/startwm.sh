#!/bin/bash
# selkies-session
# Selkies provides the window manager and the panel. This only prepares the session.
# File dialogs are started by the session bus; without this their text is enlarged twice on Retina
[ "${GDK_SCALE:-1}" = 2 ] && dbus-update-activation-environment GDK_DPI_SCALE=0.5
# Unlock the keyring Claude Desktop keeps its login in. (It ignores a completely empty password, so this one is a line break.)
echo | gnome-keyring-daemon --replace --unlock --components=secrets >/dev/null 2>&1
# Keycodes that Chrome and Electron swallow; reserving them stops Selkies from using them for typed characters
xmodmap -e "keycode 8 = VoidSymbol" -e "keycode 93 = VoidSymbol" -e "keycode 197 = VoidSymbol" -e "keycode 202 = VoidSymbol" 2>/dev/null
exec sleep infinity
