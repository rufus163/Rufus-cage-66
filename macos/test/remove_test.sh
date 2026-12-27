#!/bin/bash
# On a real Mac that can be thrown away: installs over an older version, then removes everything, and looks at what is left.
# It really deletes: only for the test machine, never for a Mac with Claude Cage on it.   remove_test.sh
set -uo pipefail
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "Only for the test machine." >&2; exit 2; }
cd "$(dirname "$0")/.."; here="$PWD"; bad=0; R=~/.goldcage; S=/Users/Shared/cage; L=~/Library
ok() { if eval "$2" >/dev/null 2>&1; then echo "PASS  $1"; else echo "FAIL  $1"; bad=1; fi; }
traces() { find $L ${TMPDIR:-/tmp} "$(getconf DARWIN_USER_CACHE_DIR)" -maxdepth 3 \( -name "*local.goldcage*" -o -name "ClaudeCage*" -o -name "claudecage-*" -o -name "NSIRD_Claude Cage*" \) 2>/dev/null; }
app() { mkdir -p "$1/Contents/MacOS"; defaults write "$1/Contents/Info" CFBundleIdentifier "$2"; }

# as it was with 1.5, and next to it what only looks like it
app "/Applications/Claude Cage.app" local.goldcage.app; app ~/Applications/GoldCage.app com.example.goldcage; app "/Applications/Claude.app" com.anthropic.claudefordesktop
mkdir -p $R/profiles/default/mac/kept $R/vm $R/engine/bin ~/.local/bin ~/mine $L/LaunchAgents $S/Desktop "$S/Projects/a b"; echo old > $S/Desktop/note.txt; echo code > "$S/Projects/a b/x.py"; echo work > ~/mine/work.txt; echo x > $R/profiles/default/mac/kept/1
echo "WORKSPACE=$S" > $R/profiles/default/config; echo "DATA_VOLUME=desktop_config" >> $R/profiles/default/config
printf '#!/bin/bash\necho "$*" >> /tmp/colima-calls\n' > $R/engine/bin/colima; chmod 755 $R/engine/bin/colima
echo '#!/bin/bash' > /usr/local/bin/goldcage; ln -s ~/mine/work.txt ~/.local/bin/goldcage; defaults write local.other.app a b; printf '<plist version="1.0"><dict/></plist>' > $L/LaunchAgents/local.other.plist

# the installer, up to where it would need the engine
bash install.sh < /dev/null > /tmp/install.log 2>&1; cat /tmp/install.log | head -20
ok "installs Claude Cage Native" '[ "$(defaults read "/Applications/Claude Cage Native.app/Contents/Info" CFBundleIdentifier)" = local.goldcage.native ] && codesign --verify --strict "/Applications/Claude Cage Native.app"'
ok "with the command it is to call" '[ "$(defaults read "/Applications/Claude Cage Native.app/Contents/Info" GoldCageCommand)" = $R/src/claudecage ]'
ok "and the parts for your files" '[ -x $R/src/bin/cage-files ] && [ -x $R/src/bin/cage-sync ]'
ok "the desktop app is gone" '[ ! -e "/Applications/Claude Cage.app" ]'; ok "another app with an old name is not" '[ -d ~/Applications/GoldCage.app ]'
ok "nothing half done is left behind" '! ls -d $R/src-new* '
c=$R/src/claudecage; echo hello > ~/mine/a.txt; echo "K=1" > ~/mine/.env; bash $c sync add ~/mine | head -3
ok "folders can be connected" '[ -f $S/Projects/mine/a.txt ] && [ ! -e $S/Projects/mine/.env ]'; bash $c sync remove mine | head -2; bash $c login on

# a build that fails changes nothing
cp -R "$here" /tmp/broken; echo 'not C' >> /tmp/broken/app/files.c; before="$(shasum $R/src/claudecage "/Applications/Claude Cage Native.app/Contents/MacOS/ClaudeCageNative")"; echo '# new' >> /tmp/broken/claudecage
ok "a build that fails says so" '! bash /tmp/broken/install.sh < /dev/null'; ok "and changes nothing" '[ "$before" = "$(shasum $R/src/claudecage "/Applications/Claude Cage Native.app/Contents/MacOS/ClaudeCageNative")" ] && ! ls -d $R/src-new*'

# used for a while
app "/Applications/Claude Cage.app" local.goldcage.app; for i in local.goldcage.app local.goldcage.native; do defaults write $i Blocked -array x; mkdir -p $L/Caches/$i $L/WebKit/$i/WebsiteData "$L/Saved Application State/$i.savedState" $L/HTTPStorages/$i; done
echo x > "${TMPDIR:-/tmp}/claudecage-default0.command"; mkdir -p $L/Logs/DiagnosticReports; echo x > $L/Logs/DiagnosticReports/ClaudeCageNative-2026-01-01.ips; ln -sf $R/src/claudecage ~/.local/bin/claudecage
mkfifo /tmp/in; $R/src/bin/cage-sync $R/profiles/default/sync $S serve < /tmp/in > /dev/null 2>&1 & exec 9> /tmp/in; (exec -a "$R/engine/bin/limactl" sleep 600) & open "/Applications/Claude Cage Native.app"; sleep 2
ls "$HOME/Library/Preferences" | grep -c local.goldcage

ok "asks first, and no means no" '! echo no | CAGE_TEST=1 bash remove.sh > /tmp/no.log && [ -d $R ] && [ -d "/Applications/Claude Cage.app" ] && [ -f $S/Desktop/note.txt ] && pgrep -x cage-sync'; cat /tmp/no.log
ok "without a Terminal it does nothing" '! bash remove.sh < /dev/null && [ -d $R ]'
cp $R/src/remove.sh /tmp/r.sh; cmp /tmp/r.sh remove.sh && time bash $c uninstall -y; echo "ends with $?"
ok "both apps are gone" '[ ! -e "/Applications/Claude Cage.app" ] && [ ! -e "/Applications/Claude Cage Native.app" ]'
ok "its folder is gone" '[ ! -e $R ]'; ok "the engine was stopped first" 'grep -q "^stop --force" /tmp/colima-calls'
ok "nothing of it runs any more" '! pgrep -x cage-sync && ! pgrep -x ClaudeCageNative && ! pgrep -f engine/bin/limactl'
ok "no command, no start-up item" '[ ! -L ~/.local/bin/claudecage ] && [ ! -L /opt/homebrew/bin/claudecage ] && [ ! -L /usr/local/bin/claudecage ] && ! ls $L/LaunchAgents/local.goldcage*'
sleep 1; ok "no settings, caches or reports" '! traces | grep .'; traces
ok "the shared folder is in the Trash, whole" '[ ! -e $S ] && [ "$(cat ~/.Trash/cage/Desktop/note.txt)" = old ] && [ -f "$HOME/.Trash/cage/Projects/a b/x.py" ]'; ls -la ~/.Trash | head
ok "your files are as they were" '[ "$(cat ~/mine/work.txt)" = work ] && [ -f ~/mine/.env ]'
ok "other apps and settings too" '[ -d ~/Applications/GoldCage.app ] && [ -d /Applications/Claude.app ] && [ -f /usr/local/bin/goldcage ] && [ -L ~/.local/bin/goldcage ] && [ "$(defaults read local.other.app a)" = b ] && [ -f $L/LaunchAgents/local.other.plist ]'
mkfifo /tmp/quiet; exec 8<>/tmp/quiet; bash remove.sh -y <&8 > /tmp/none.txt 2>&1 & p=$!; for i in 1 2 3 4 5 6 7 8 9 10; do kill -0 $p 2>/dev/null || break; sleep 1; done      # as in Terminal, where nobody types
ok "a second time there is nothing to do, and it does not wait" '! kill -0 $p && grep "There is nothing" /tmp/none.txt'
bash install.sh < /dev/null > /tmp/again.log 2>&1; ok "and it can be installed anew" '[ -d "/Applications/Claude Cage Native.app" ] && [ -x $R/src/bin/cage-files ]'; tail -3 /tmp/again.log
bash remove.sh -y > /dev/null; ok "and removed again, half set up" '[ ! -e $R ] && [ ! -e "/Applications/Claude Cage Native.app" ]'
exit $bad
