#!/bin/bash
# A Mac that is set to Singapore: what programs learn about time zone, region and language, without the wall and behind it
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
export SHOWN='-AppleLocale en_US -AppleLanguages ("en-US")'
echo "=== behind the wall"; bash /tmp/confirm; bash "$W" run /tmp/asks.sh > /tmp/p1 2>&1; cat /tmp/p1
grep '^SAYS' /tmp/p1 | grep -E "$AWAY" && no "an app like Claude is told the place" || yes "an app like Claude is told nothing of the place"; grep -q 'SAYS.*America/Los_Angeles.*"country":"US"' /tmp/p1 && yes "it sees Los Angeles and US" || no "it does not see Los Angeles and US"
grep '^date:' /tmp/p1 | grep -E '\+08|Singapore|_SG' && no "a command is told another time" || yes "commands go by Los Angeles too"
grep '^SAYS' /tmp/p1 | grep -q '"languages":"en-US"' && ! grep '^SAYS' /tmp/p1 | grep -qi 'zh\|en-GB' && yes "its only language is English (US)" || no "it sees another language"
bash "$W" run /bin/bash -c 'echo "link: $(readlink /etc/localtime)"; echo "bare: $(env -i /bin/date +%Z)"; echo "encoding: $__CF_USER_TEXT_ENCODING"' > /tmp/p2 2>&1; grep -E '^(link|bare|encoding)' /tmp/p2; grep -qx 'link: ' /tmp/p2 && grep -qx 'bare: UTC' /tmp/p2 && yes "no file of macOS names the time zone" || no "a file of macOS names the time zone"
(export LANG=en_GB.UTF-8 LC_ALL=zh_CN.UTF-8 LC_CTYPE=UTF-8 LANGUAGE=en_GB; bash "$W" run /usr/bin/env) 2>/dev/null | grep -E '^(LANG|LC_|LANGUAGE)' | sort | tee /tmp/p3; [ "$(wc -l < /tmp/p3)" -ge 4 ] && ! grep -vE '=(en_US(\.UTF-8)?|UTF-8)$' /tmp/p3 && yes "a command is told English (US), whatever the Terminal is set to" || no "a command is told another language"
echo "=== at home, and then away while it runs"; sudo systemsetup -settimezone America/Los_Angeles > /dev/null 2>&1; bash "$W" run /usr/bin/env -i /bin/date +%Z 2>/dev/null | tail -1 | grep -qE '^P[SD]T$' && yes "at home, also what is told no time zone goes by Los Angeles" || no "at home, what is told no time zone does not go by Los Angeles"
printf '#!/bin/bash\n[ "$1" != --tell ] || { echo "$*" >> /tmp/tolds; exit; }\nexec "%s" "$@"\n' "$G" > /tmp/teller; chmod +x /tmp/teller; rm -f /tmp/tolds; (ONLYVPN_GUARD=/tmp/teller bash "$W" run /bin/sleep 55 > /tmp/away 2>&1 &); for i in $(seq 60); do pgrep -qx sleep && pgrep -f 'bin/sleep 55' > /dev/null && break; sleep 0.5; done; sleep 3; sudo systemsetup -settimezone Asia/Singapore > /dev/null 2>&1
for i in $(seq 90); do grep -q 'time zone' /tmp/tolds 2>/dev/null && break; sleep 0.5; done; cat /tmp/tolds; [ "$(grep -c 'time zone of your Mac has changed' /tmp/tolds)" = 1 ] && yes "that the Mac has changed its time zone is said once" || { no "that the Mac has changed its time zone is not said, or more than once"; tail -5 /tmp/away; }
echo "=== the check"; "$G" --drive > /tmp/d 2>&1; grep -E 'zone|region|language|verdict' /tmp/d; grep -q 'verdict: safe' /tmp/d && yes "safe" || no "not safe"
echo "=== Claude Code: which day it thinks it is"; npm i -g --silent @anthropic-ai/claude-code > /tmp/npm 2>&1 || tail -3 /tmp/npm; sudo systemsetup -settimezone Pacific/Kiritimati > /dev/null 2>&1; echo '[]' > /tmp/none.json      # nearly a day ahead of Los Angeles
(python3 claude-guard/test/api.py 8124 /tmp/none.json /tmp/none.log /tmp/first > /dev/null 2>&1 &); sleep 1
cp "$W" /tmp/engine.sh; for how in "bash /tmp/engine.sh code" claude; do rm -f /tmp/first; (cd /tmp/el && ANTHROPIC_API_KEY=made-up ANTHROPIC_BASE_URL=http://127.0.0.1:8124 CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC=1 perl -e 'alarm 60; exec @ARGV' $how -p hello < /dev/null > /tmp/cc.said 2>&1); echo "${how##* }: $(python3 -c 'import re; t = open("/tmp/first").read(); print("; ".join(sorted(set(re.findall(r"[Dd]ate[^0-9]{1,40}20\d\d.\d\d.\d\d", t)))) or "no date in %d letters: %s" % (len(t), re.findall(r".{60}[Tt]oday.{60}", t)[:3]))' 2>&1 | tail -1)"; [ -s /tmp/first ] || { echo "  asked nothing; it said:"; tail -5 /tmp/cc.said; }; done | tee /tmp/days
echo "Los Angeles $(TZ=America/Los_Angeles date +%F), this Mac $(TZ=Pacific/Kiritimati date +%F)"; grep '^code' /tmp/days | grep -q "$(TZ=America/Los_Angeles date +%F)" && yes "Claude Code goes by Los Angeles" || no "Claude Code does not go by Los Angeles"; sudo systemsetup -settimezone Asia/Singapore > /dev/null 2>&1; pkill -f api.py
echo "=== Claude itself, with the Mac's windows dark"; osascript -e 'tell application "System Events" to tell appearance preferences to set dark mode to true' 2>&1; sleep 2; echo "an app without the wall: $(/tmp/where | tail -1)"; bash /tmp/confirm; bash "$W" run /tmp/where $SHOWN 2>&1 | tail -1
touch /tmp/mark; sleep 1; ("$G" --drive --for=45 > /tmp/d 2>&1 &); for i in $(seq 120); do grep -q ' running ' /tmp/d && break; sleep 0.5; done; sleep 15
for m in $(ps -axo pid,comm | awk '/Claude.app\/Contents\/.*Claude/{print $1}'); do ps -Eww -o command= -p "$m" | tr ' ' '\n' | grep -E '^(TZ|LANG|LC_[A-Z]*)=|^(en|zh)[-_]|--lang=|^\("' | paste -sd' ' -; done | sort | uniq -c | tee /tmp/told; [ -s /tmp/told ] && ! grep -qE 'SG|GB|zh' /tmp/told && yes "no part of Claude is told another place or language" || no "a part of Claude is told another place or language"
osascript -e 'tell application id "com.anthropic.claudefordesktop" to activate' 2>/dev/null; sleep 2; screencapture -x -t jpg /tmp/dark.jpg && sips -Z 1400 /tmp/dark.jpg > /dev/null && echo "PICTURE dark $(base64 -i /tmp/dark.jpg | tr -d '\n')"
fresh() { find ~/Library/Logs/Claude ~/Library/Application\ Support/Claude -type f -newer /tmp/mark -print0 2>/dev/null; }; echo "Claude has written $(fresh | tr '\0' '\n' | wc -l) files since it was started"
x="$(fresh | xargs -0 grep -laE 'Asia/Singapore|en[-_]SG|Hans[-_]SG' 2>/dev/null | head -5)"; [ -z "$x" ] && yes "nothing that Claude writes down has the place that the Mac is set to" || no "Claude has written down the place that the Mac is set to: $x"
fresh | xargs -0 grep -ahoE 'America/Los_Angeles|en[-_]US' 2>/dev/null | sort | uniq -c
for i in $(seq 100); do pgrep -f 'ClaudeGuard --drive' > /dev/null || break; sleep 0.5; done; tail -1 /tmp/d; exit $bad
