#!/bin/bash
# selkies-session
# As startwm.sh, for Wayland. Unlocks the keyring Claude Desktop keeps its login in
echo | gnome-keyring-daemon --replace --unlock --components=secrets >/dev/null 2>&1
exec sleep infinity
