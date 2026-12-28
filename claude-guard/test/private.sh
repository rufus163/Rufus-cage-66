#!/bin/bash
# What macOS keeps from an app that you open yourself, and a Terminal with Full Disk Access gives to all it starts. GitHub's
# Terminal has that access, so each place can be tried three times: without the wall, behind it, and with the switch for it on
cd "$(dirname "$0")/../.."; L="$HOME/Library"; mkdir -p "$HOME/Pictures/Photos Library.photoslibrary/database" "$L/Containers/com.docker.docker" "$L/Group Containers/group.com.apple.weather" "$L/Caches/com.apple.findmy.fmipcore" "$L/Containers/com.apple.Maps" 2>/dev/null
cat > /tmp/private-try.sh <<'S'
L="$HOME/Library"
for p in "$L/Messages" "$L/Mail" "$L/Safari" "$L/Cookies" "$L/Accounts" "$L/Calendars" "$L/Application Support/AddressBook" "$L/Application Support/CallHistoryDB" "$L/Application Support/Knowledge" "$L/Application Support/MobileSync" \
  "$L/Containers/com.apple.Maps" "$L/Group Containers/group.com.apple.weather" "$L/Caches/com.apple.findmy.fmipcore" "$HOME/Pictures/Photos Library.photoslibrary" "/Library/Application Support/com.apple.TCC/TCC.db" "$L/Containers/com.docker.docker" "$HOME/Documents" "$HOME/.ssh"; do
  if [ -d "$p" ]; then ls "$p" >/dev/null 2>&1; else head -c 1 "$p" >/dev/null 2>&1; fi && echo "opens   ${p#"$HOME/"}" || echo "closed  ${p#"$HOME/"}"; done
S
behind() { bash /tmp/confirm; bash onlyvpn.sh run sh /tmp/private-try.sh 2>&1 | grep -E '^(opens|closed) '; }; was="$(bash onlyvpn.sh protected)"
sh /tmp/private-try.sh > /tmp/private1; behind > /tmp/private3; bash onlyvpn.sh protect $was private; behind > /tmp/private2; bash onlyvpn.sh protect $was
echo "without the wall:"; cat /tmp/private1; echo "behind the wall:"; cat /tmp/private3; echo "with the switch on:"; cat /tmp/private2
# Places that show where you live belong to another protection, which is on
grep -vE 'Maps|weather|findmy' /tmp/private1 > /tmp/private4; grep -vE 'Maps|weather|findmy' /tmp/private3 | diff /tmp/private4 - && echo "ok    behind the wall it is up to macOS, as for any other app" || { echo "FAIL  the wall closes something of these"; exit 1; }
echo "macOS's names for contacts, calendars, reminders and photos: $(launchctl print "gui/$(id -u)" 2>/dev/null | grep -oE 'com\.apple\.(contactsd|AddressBook|CalendarAgent|calaccessd|remindd|photo)[A-Za-z0-9._-]*' | sort -u | paste -sd' ' -)"
[ "$(grep -c '^opens' /tmp/private1)" -ge 9 ] || { echo "FAIL  too little opens without the wall, so this proves nothing"; exit 1; }
[ "$(grep '^opens' /tmp/private2 | sed 's/^opens *//' | paste -sd, -)" = "Library/Containers/com.docker.docker,Documents,.ssh" ] && echo "ok    only Docker's folder and your own files open" || { echo "FAIL  not as it should be"; exit 1; }
