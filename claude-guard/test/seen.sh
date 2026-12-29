#!/bin/bash
# What a program sees that Claude Guard starts as Claude, compared with one that is opened normally. It stands in Claude's place, so it gets the same wall
cd "$(dirname "$0")/../.."; A="/Applications/Claude Guard.app"; G="$A/Contents/MacOS/ClaudeGuard"; W="$A/Contents/Resources/onlyvpn.sh"; C=/Applications/Claude.app; export ONLYVPN_GUARD="$G"; sw_vers -productVersion
[ ! -e $C ] || { echo "Claude is installed here. This is for test Macs without it"; exit 1; }
mkdir -p $C/Contents/MacOS; printf '<?xml version="1.0"?><plist version="1.0"><dict><key>CFBundleIdentifier</key><string>com.example.seen</string><key>CFBundleExecutable</key><string>Claude</string><key>CFBundlePackageType</key><string>APPL</string></dict></plist>' > $C/Contents/Info.plist
swiftc -swift-version 5 claude-guard/test/seen.swift -o $C/Contents/MacOS/Claude 2>&1 | grep error: ; codesign -f -s - $C 2>/dev/null
mkdir -p "$C/Contents/Frameworks/Electron Framework.framework"      # Claude Guard tells by this what kind of app it is
sudo systemsetup -settimezone Europe/Berlin > /dev/null 2>&1; defaults write -g AppleLocale de_DE; defaults write -g AppleLanguages -array en-GB de-DE; killall cfprefsd 2>/dev/null; sleep 1      # an ordinary Mac somewhere else
sudo python3 claude-guard/test/tunnel.py > /tmp/tun 2>&1 & sleep 2
sudo route -n add -host 203.0.113.9 -interface "$(head -1 /tmp/tun)" > /dev/null; e="$(route -n get default | awk '/interface:/{print $2}')"; sudo networksetup -createpppoeservice "$e" "My VPN" me secret 2>&1 | head -2      # the stand-in for a VPN, and a saved one
sudo mkdir -p /Library/Managed\ Preferences; go() { echo "/tmp/seen.$1" > /tmp/seen.to; bash /tmp/confirm; bash "${2:-$W}" claude > /tmp/log.$1 2>&1; [ -s /tmp/seen.$1 ] || { echo "nothing from $1:"; tail -20 /tmp/log.$1; }; }
echo /tmp/seen.normal > /tmp/seen.to; env -u ONLYVPN_GUARD $C/Contents/MacOS/Claude; go guard; [ -s /tmp/seen.guard ] || exit 1
bash "$W" protect vpn address freeze zone region language location chrome apps docker serial; go serial; [ -s /tmp/seen.serial ] || exit 1
# What could be added: refused by hand here, to see whether it holds
cp "$W" /tmp/more.sh; python3 - <<'P'
s=open('/tmp/more.sh').read(); a='  # Or the next start could be without a wall\n'; assert s.count(a)==1
s=s.replace(a,'''  cat <<'EOF'
(deny process-exec (literal "/usr/bin/fdesetup") (literal "/usr/bin/profiles") (literal "/usr/bin/systemextensionsctl"))
(deny iokit-get-properties (iokit-property "Encrypted") (iokit-property "Product Name") (iokit-property "Model Number") (iokit-property "Volume UUID") (iokit-property "UUID"))
(deny mach-lookup (global-name-prefix "com.apple.diskmanagementd") (global-name-prefix "com.apple.ManagedClient") (global-name-prefix "com.apple.mdmclient") (global-name-prefix "com.apple.devicecheckd") (global-name-prefix "com.apple.ctkd") (global-name-prefix "com.apple.CryptoTokenKit"))
(deny file-read* (subpath "/Library/Managed Preferences") (subpath "/private/var/db/ConfigurationProfiles"))
(deny iokit-open (iokit-user-client-class "AppleSEPUserClient") (iokit-user-client-class "AppleKeyStoreUserClient"))
EOF
'''+a); open('/tmp/more.sh','w').write(s)
P
go more /tmp/more.sh
python3 - <<'P'
import os
r={n:dict(l.rstrip('\n').split('\t',1) for l in open(f'/tmp/seen.{n}') if '\t' in l) if os.path.exists(f'/tmp/seen.{n}') else {} for n in ('normal','guard','serial','more')}
for k,v in r['normal'].items():
    print(f'SEEN {k}\n     normal: {v[:230]}')
    for n in ('guard','serial','more'):
        x=r[n].get(k,'(no answer)'); b=r[{'guard':'normal','serial':'guard','more':'serial'}[n]].get(k,'(no answer)'); print(f'     {n}: '+('the same' if x==b else x[:230]))
bad=0
def has(ok, what):
    global bad; print(('ok    ' if ok else 'FAIL  ')+what); bad|=not ok
g,s=r['guard'],r['serial']; none=('','-')
has(g['time zone'].startswith('America/Los_Angeles') and g['time zone, the file of macOS'] in none and g['time zone, without a word about it']=='UTC','the time zone of this Mac is named nowhere')
has(g['country']=='US' and g['languages']=='en-US','region and language are those of home'); has(g['disk serial number'] not in none and g['serial number, asked directly'] not in none,'the serial numbers are readable, as chosen')
has(all(s[k] in none for k in s if k.startswith('serial number') or k=='disk serial number' or k.startswith('hardware ID')),'with the switch none is, also not that of the disk')
raise SystemExit(bad)
P
