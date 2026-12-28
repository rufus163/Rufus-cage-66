#!/bin/bash
# A Mac that is set to Singapore: what programs learn about time zone and region, without the wall and behind it
cd "$(dirname "$0")/../.."; bad=0; no() { echo "FAIL  $*"; bad=1; }; yes() { echo "ok    $*"; }
A="/Applications/Claude Guard.app/Contents"; G="$A/MacOS/ClaudeGuard"; W="$A/Resources/onlyvpn.sh"; C=~/.config/onlyvpn; AWAY='Singapore|_SG|-SG|"SG"|\+08|GMT\+8| SG'
sudo pkill -f test/tunnel.py; sleep 1; sudo python3 claude-guard/test/tunnel.py > /tmp/tun 2>&1 & sleep 2
sudo systemsetup -settimezone Asia/Singapore 2>&1 | tail -1; ls -l /etc/localtime; defaults write -g AppleLocale en_SG; defaults write -g AppleLanguages -array en-SG zh-Hans-SG; defaults write -g AppleInterfaceStyle Dark; export LANG=en_SG.UTF-8
sudo defaults write /Library/Preferences/.GlobalPreferences com.apple.TimeZonePref.Last_Selected_City -array 1.35 103.8 0 Asia/Singapore SG Singapore Singapore Singapore; killall cfprefsd; sleep 1
xcrun swiftc claude-guard/test/where.swift -o /tmp/where 2>&1 | grep error
mkdir -p /tmp/el && cd /tmp/el && { npm init -y > /dev/null; npm i --silent electron > /tmp/npm 2>&1 || tail -3 /tmp/npm; node node_modules/electron/install.js 2>&1 | tail -1; }; E=/tmp/el/node_modules/electron/dist/Electron.app/Contents/MacOS/Electron; ls -d "$E"
cat > /tmp/el/main.js <<'JS'
const { app, BrowserWindow, nativeTheme } = require('electron'), all = () => ({ zone: Intl.DateTimeFormat().resolvedOptions().timeZone, locale: Intl.DateTimeFormat().resolvedOptions().locale, now: new Date(0).toString() });
app.whenReady().then(async () => {
  const w = new BrowserWindow({ show: false }); await w.loadURL('data:text/html,x');
  const page = await w.webContents.executeJavaScript(`({ zone: Intl.DateTimeFormat().resolvedOptions().timeZone, locale: Intl.DateTimeFormat().resolvedOptions().locale, languages: navigator.languages.join(), now: new Date(0).toString(), dark: matchMedia('(prefers-color-scheme: dark)').matches })`);
  console.log('SAYS ' + JSON.stringify({ main: all(), page, locale: app.getLocale(), system: app.getSystemLocale(), country: app.getLocaleCountryCode(), preferred: app.getPreferredSystemLanguages(), dark: nativeTheme.shouldUseDarkColors })); app.exit(0) });
JS
sed -i '' 's/"main": *"[^"]*"/"main": "main.js"/' package.json; cd - > /dev/null
cat > /tmp/asks.sh <<'S'
#!/bin/bash
/tmp/where; echo "where, told as Claude is:"; /tmp/where $SHOWN | sed 's/^/  /'
echo "date: $(date '+%Z %z')  python: $(python3 -c 'import time; print(time.tzname, time.strftime("%z"))')  node: $(node -p 'Intl.DateTimeFormat().resolvedOptions().timeZone+" "+Intl.DateTimeFormat().resolvedOptions().locale')  locale: $(locale | tr '\n' ' ')"
echo "defaults: $(defaults read -g AppleLocale 2>&1 | tail -1)  $(defaults read /Library/Preferences/.GlobalPreferences com.apple.TimeZonePref.Last_Selected_City 2>&1 | tr -d '\n ' | tail -c 90)  osascript: $(osascript -e 'user locale of (system info)' 2>&1)  systemsetup: $(systemsetup -gettimezone 2>&1 | tail -1)"
timeout=25; ( "$E" /tmp/el --no-sandbox $SHOWN 2>/dev/null | grep '^SAYS' ) & p=$!; for i in $(seq $timeout); do kill -0 $p 2>/dev/null || break; sleep 1; done; pkill -f node_modules/electron/dist
S
chmod +x /tmp/asks.sh; export E
echo "=== without the wall"; SHOWN= /tmp/asks.sh | tee /tmp/p0; grep -cE "$AWAY" /tmp/p0
for v in "the region readable" full; do
  cp "$W" /tmp/v.sh; [ "$v" = full ] || sed -i '' '/kCFPreferencesAnyApplication/d; /ByHost/d' /tmp/v.sh; bash /tmp/confirm
  export SHOWN='-AppleLocale en_US -AppleLanguages ("en-US","zh-Hans-US")'
  echo "=== behind the wall, $v"; bash /tmp/v.sh run /tmp/asks.sh > /tmp/p1 2>&1; cat /tmp/p1
  [ "$v" = full ] || continue
  grep -E "$AWAY" /tmp/p1 && no "something still tells the place" || yes "nothing behind the wall tells the place"; grep -q 'SAYS.*America/Los_Angeles.*"country":"US"' /tmp/p1 && yes "an app like Claude sees Los Angeles and US" || no "an app like Claude does not see Los Angeles and US"
done
echo "=== the check"; "$G" --drive > /tmp/d 2>&1; grep -E 'zone|region|verdict' /tmp/d; grep -q 'verdict: safe' /tmp/d && yes "safe" || no "not safe"
echo "=== Claude Code"; npm i -g --silent @anthropic-ai/claude-code > /tmp/npm 2>&1 || tail -3 /tmp/npm; cat > /tmp/z.js <<'JS'
const d = Intl.DateTimeFormat().resolvedOptions(); console.log('CODE ' + [d.timeZone, d.locale, new Date(0).toString(), process.env.LANG].join(' | '))
JS
echo "without: $(BUN_BE_BUN=1 claude run /tmp/z.js 2>&1 | tail -1)"; BUN_BE_BUN=1 bash "$W" run claude run /tmp/z.js 2>&1 | grep '^CODE' | tee /tmp/z; grep -q America/Los_Angeles /tmp/z && ! grep -qE "$AWAY" /tmp/z && yes "Claude Code sees Los Angeles" || no "Claude Code does not see Los Angeles, or could not be asked"
echo "=== Claude itself, with the Mac's windows dark"; osascript -e 'tell application "System Events" to tell appearance preferences to set dark mode to true' 2>&1; sleep 2; echo "an app without the wall: $(/tmp/where | tail -1)"; bash /tmp/confirm; bash "$W" run /tmp/where $SHOWN 2>&1 | tail -1
touch /tmp/mark; sleep 1; ("$G" --drive --for=45 > /tmp/d 2>&1 &); for i in $(seq 120); do grep -q ' running ' /tmp/d && break; sleep 0.5; done; sleep 15
for m in $(ps -axo pid,comm | awk '/Claude.app\/Contents\/.*Claude/{print $1}'); do ps -Eww -o command= -p "$m" | tr ' ' '\n' | grep -E '^(TZ|LANG|LC_[A-Z]*)=|^(en|zh)[-_]|--lang=|^\("' | paste -sd' ' -; done | sort | uniq -c
osascript -e 'tell application id "com.anthropic.claudefordesktop" to activate' 2>/dev/null; sleep 2; screencapture -x -t jpg /tmp/dark.jpg && sips -Z 1400 /tmp/dark.jpg > /dev/null && echo "PICTURE dark $(base64 -i /tmp/dark.jpg | tr -d '\n')"
fresh() { find ~/Library/Logs/Claude ~/Library/Application\ Support/Claude -type f -newer /tmp/mark -print0 2>/dev/null; }; echo "Claude has written $(fresh | tr '\0' '\n' | wc -l) files since it was started"
x="$(fresh | xargs -0 grep -laE 'Asia/Singapore|en[-_]SG|Hans[-_]SG' 2>/dev/null | head -5)"; [ -z "$x" ] && yes "nothing that Claude writes down has the place that the Mac is set to" || no "Claude has written down the place that the Mac is set to: $x"
fresh | xargs -0 grep -ahoE 'America/Los_Angeles|en[-_]US' 2>/dev/null | sort | uniq -c
for i in $(seq 100); do pgrep -f 'ClaudeGuard --drive' > /dev/null || break; sleep 0.5; done; tail -1 /tmp/d; exit $bad
