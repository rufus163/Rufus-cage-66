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
echo "=== Claude itself, asked through its debugging port"; cp "$W" /tmp/v.sh; (ONLYVPN_GUARD="$G" bash /tmp/v.sh claude --remote-debugging-port=9444 --remote-allow-origins='*' > /tmp/c 2>&1 &)
for i in $(seq 90); do curl -s -m 2 http://127.0.0.1:9444/json > /tmp/pages && grep -q webSocket /tmp/pages && break; sleep 1; done; sleep 6; curl -s -m 3 http://127.0.0.1:9444/json | grep -E '"(url|type)"' | head
cat > /tmp/ask.js <<'JS'
const http = require('http'); http.get('http://127.0.0.1:9444/json', r => { let s = ''; r.on('data', d => s += d); r.on('end', () => { for (const p of JSON.parse(s)) { if (!p.webSocketDebuggerUrl) continue; const w = new WebSocket(p.webSocketDebuggerUrl);
  w.onopen = () => w.send(JSON.stringify({ id: 1, method: 'Runtime.evaluate', params: { expression: "JSON.stringify([Intl.DateTimeFormat().resolvedOptions().timeZone, Intl.DateTimeFormat().resolvedOptions().locale, navigator.language, navigator.languages.join(), new Date().toString(), matchMedia('(prefers-color-scheme: dark)').matches])", returnByValue: true } }));
  w.onmessage = m => { console.log('CLAUDE', p.type, p.url.slice(0, 60), JSON.parse(m.data).result?.result?.value); w.close() }; w.onerror = e => console.log('no', p.url.slice(0, 60)) } }) }).on('error', e => console.log('closed: ' + e.message)); setTimeout(() => process.exit(0), 8000)
JS
node /tmp/ask.js | tee /tmp/claude-says; m="$(ps -axo pid,comm | awk '/Claude.app\/Contents\/MacOS\/Claude$/{print $1}' | head -1)"; ps -Eww -o command= -p "$m" | tr ' ' '\n' | grep -E '^(TZ|LANG|-Apple|en_|\()' ; screencapture -x -t jpg /tmp/dark.jpg && sips -Z 1400 /tmp/dark.jpg > /dev/null && echo "PICTURE dark $(base64 -i /tmp/dark.jpg | tr -d '\n')"
grep -q CLAUDE /tmp/claude-says && { grep -E "$AWAY" /tmp/claude-says && no "Claude's window tells the place" || yes "Claude's own window sees Los Angeles"; } || echo "note  Claude does not open that port, so its window could not be asked"
tail -5 /tmp/c; "$G" --end all; exit $bad
