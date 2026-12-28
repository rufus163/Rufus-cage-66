#!/bin/bash
# onlyvpn: starts Claude, Claude Code, Codex or ChatGPT so that your VPN is their only way out. Nothing to install, no
# password, and nothing else on this Mac or your router changes.
#
#   bash onlyvpn.sh claude           the Claude app
#   bash onlyvpn.sh code             Claude Code, in the folder you are in
#   bash onlyvpn.sh codex            Codex, in the folder you are in
#   bash onlyvpn.sh chatgpt          the ChatGPT app
#   bash onlyvpn.sh claudecheck      Claude Check, behind the same wall as the Claude app: it shows what Claude could see
#   bash onlyvpn.sh check [NAME]     only test whether everything holds for one of these
#   bash onlyvpn.sh vpn              say which address is your VPN; also when it changed and an app is paused
#   bash onlyvpn.sh port 7890        the HTTP or mixed port of your VPN app, if it is not found by itself
#
# Before a name, -l 3000,5173 lets the app use these ports on this Mac too, such as for a website you are building.
#
# How: the app runs in macOS's own sandbox, which refuses every connection except to your VPN app's port on this Mac. If
# the VPN app is closed there is nobody at that port, so there is no network. If websites suddenly see another address
# than your VPN's, the app is frozen until that is over. Started any other way, from the Dock for one, an app has none of
# this. Written for the bash 3.2 that comes with macOS.
set -u
PATH="$PATH:/usr/bin:/bin:/usr/sbin:/sbin"
CONF="$HOME/.config/onlyvpn"; EVERY="${ONLYVPN_EVERY:-20}"
SANDBOX="${SANDBOX_EXEC:-/usr/bin/sandbox-exec}"
ME="$(cd "$(dirname "$0")" && pwd -P)/$(basename "$0")"

die()  { printf '%s\n' "$*" >&2; exit 1; }
ok()   { printf '  ok    %s\n' "$*"; }
note() { printf '  note  %s\n' "$*"; }
fail() { printf '  FAIL  %s\n' "$*"; bad=1; }

# ---------- your VPN ----------
is_port() { case "$1" in ''|*[!0-9]*) return 1 ;; esac; [ "$1" -ge 1 ] && [ "$1" -le 65535 ]; }
is_ip()   { echo "$1" | grep -Eq '^([0-9]{1,3}\.){3}[0-9]{1,3}$|^[0-9a-fA-F]*:[0-9a-fA-F:]+$'; }
via()     { curl -s -m "${2:-8}" --noproxy '' -x "http://127.0.0.1:$PORT" "$1" 2>/dev/null; }
seen()    { local t; t="$(via "https://$SITE/cdn-cgi/trace")"; IP="$(echo "$t" | sed -n 's/^ip=//p')"; LAND="$(echo "$t" | sed -n 's/^loc=//p')"; is_ip "$IP"; }      # where the service itself sees you
mine()    { grep -qxF "$1" "$CONF/addresses" 2>/dev/null; }

find_port() {
  local p; PORT="$(cat "$CONF/port" 2>/dev/null)"; is_port "$PORT" && return
  for p in $(scutil --proxy 2>/dev/null | awk '/HTTPSPort/{print $3}') 7890 7897 1087 1089 6152 2080 2081 8889 10809 10808 12334 20170 33210 8080 1080; do
    PORT="$p"; nc -z -w 1 127.0.0.1 "$p" >/dev/null 2>&1 && [ -n "$(via https://claude.ai/cdn-cgi/trace 5)" ] && { echo "$p" > "$CONF/port"; echo "Found your VPN app on port $p."; return; }
  done
  die "No VPN app found. Connect it, and turn on its local HTTP port (also called mixed port) in its settings. A SOCKS port alone is not enough. If it is on: bash $0 port NUMBER"
}
confirm() {
  seen || seen || die "Not started: $SITE does not answer through port $PORT. Is your VPN connected?"
  mine "$IP" && return
  [ -t 0 ] || die "Not started: $SITE sees you at $IP ($LAND), which you have not confirmed as your VPN. In Terminal: bash $0 vpn"
  local a; read -r -p "$SITE sees you at $IP ($LAND). Is that your VPN? [y/N] " a
  case "$a" in y|Y|yes|Yes) echo "$IP" >> "$CONF/addresses" ;; *) die "Not started. Connect your VPN, or switch its app to global mode, then try again." ;; esac
}

# ---------- the wall ----------
# Everything is allowed except what is refused here; later lines win. An app you use every day needs far too many parts of
# macOS for the other way round.
profile() {
  local p
  cat <<'EOF'
(version 1)
(allow default)

; --- network: the VPN app's port and no other. The DNS service would ask your router, and Docker has a network of its own
(deny network*)
; Nothing may listen: "localhost" would mean every address of this Mac, and who listens hears its address announced
(allow network-bind (local unix-socket (subpath "/")))
(allow network-inbound (local unix-socket (subpath "/")))
(allow network-outbound (remote unix-socket (subpath "/")))
(deny network-outbound
  (remote unix-socket (literal "/private/var/run/mDNSResponder"))
  (remote unix-socket (regex #"docker[^/]*\.sock$"))
  (remote unix-socket (regex #"/tmux-[0-9]+/")))      ; a Terminal that runs outside would take commands
(deny system-socket (socket-domain AF_ROUTE))
EOF
  for p in $PORT $LOCAL; do echo "(allow network-outbound (remote ip \"localhost:$p\"))"; done
  for p in $LOCAL; do echo "(allow network-bind (local tcp \"localhost:$p\")) (allow network-inbound (local tcp \"localhost:$p\"))"; done
  cat <<'EOF'

; --- parts of macOS that go online, or start something, outside this wall on an app's behalf
(deny mach-lookup
  (global-name "com.apple.nsurlsessiond")
  (global-name "com.apple.NetworkSharing")
  (global-name-prefix "com.apple.coremedia.mediaplaybackd")
  (xpc-service-name-prefix "com.apple.WebKit.")
  (xpc-service-name "com.apple.Virtualization.VirtualMachine"))
(when (defined? 'job-creation) (deny job-creation))
(deny appleevent-send)
(deny file-write* (subpath (string-append (param "HOME") "/Library/LaunchAgents")))
(deny file-write* (regex #"^/Users/[^/]+/\.(zshrc|zprofile|zshenv|zlogin|zlogout|bash_profile|bash_login|bashrc|profile)$"))

; --- your addresses: Wi-Fi, router, IPv6
(deny sysctl-read
  (sysctl-name-prefix "net.routetable") (sysctl-name-prefix "net.inet.tcp.pcblist") (sysctl-name-prefix "net.inet.udp.pcblist")
  (sysctl-name-prefix "net.inet.mptcp.pcblist") (sysctl-name-prefix "net.inet.raw.pcblist") (sysctl-name-prefix "net.inet6.icmp6.nd6_"))
(when (defined? 'socket-ioctl) (deny socket-ioctl))
(deny process-info-pidfdinfo)                       ; the connections of other apps
(allow process-info-pidfdinfo (target same-sandbox))
(deny mach-lookup
  (global-name-prefix "com.apple.SystemConfiguration.")      ; also its helper, which tells the names of your connections and whether IPv6 is on
  (global-name "com.apple.network.IPConfiguration") (global-name "com.apple.airportd")
  (global-name-regex #"^com\.apple\.locationd") (global-name-regex #"^com\.apple\.wifi"))
(deny mach-lookup (global-name "com.apple.diagnosticd") (global-name "com.apple.logd.admin"))
(deny file-read* (subpath "/Library/Preferences/SystemConfiguration") (literal "/private/var/run/resolv.conf") (subpath "/private/var/db/diagnostics")
  (regex #"/Library/(Group )?Containers/[^/]*[Ss]hadowrocket"))
(deny iokit-get-properties (iokit-property "IOMACAddress") (iokit-property "local-mac-address"))      ; of the network cards
EOF
  # Claude may see the real serial number and hardware ID of this Mac, Codex and ChatGPT not
  [ $MACID = 1 ] || cat <<'EOF'

; --- which Mac this is
(deny iokit-get-properties
  (iokit-property "IOPlatformSerialNumber") (iokit-property "IOPlatformUUID") (iokit-property "serial-number")
  (iokit-property "mlb-serial-number") (iokit-property "Serial Number") (iokit-property "SerialNumber")
  (iokit-property "USB Serial Number") (iokit-property "kUSBSerialNumberString"))
(when (defined? 'syscall-unix) (deny syscall-unix (syscall-number SYS_gethostuuid)))
EOF
  telltale | while IFS= read -r p; do echo "(deny iokit-get-properties (iokit-property \"$p\"))"; done
  cat <<'EOF'

; --- your other accounts, messages, browsers and keys
(deny file-read* file-write*
EOF
  for p in .ssh .aws .gnupg .kube .netrc .config/gcloud .config/gh .config/onlyvpn .docker .goldcage .zsh_history .bash_history .zsh_sessions \
    Library/{Accounts,Calendars,Cookies,HomeKit,IdentityServices,Mail,Messages,PersonalizationPortrait,Safari,Suggestions} \
    "Library/Application Support/"{AddressBook,Arc,BraveSoftware,CallHistoryDB,Chromium,com.apple.TCC,Firefox,Google,Knowledge,"Microsoft Edge",MobileSync,Vivaldi}; do
    echo "  (subpath (string-append (param \"HOME\") \"/$p\"))"
  done
  # Your Apple Account, and the list of all you downloaded. In Terminal, npm may need its file
  for p in Library/Preferences/{MobileMeAccounts.plist,com.apple.LaunchServices.QuarantineEventsV2{,-wal,-shm,-journal}} $([ "$KIND" != app ] || echo .npmrc); do
    echo "  (literal (string-append (param \"HOME\") \"/$p\"))"
  done
  echo ')'
  # Codex and the Codex part of ChatGPT stop with an error if they cannot ask macOS for its proxy settings. The second rule
  # hides the address of the router, which often has its hardware address inside, but also stops Apple's way of loading pages
  if [ "$NETINFO" = 1 ]; then echo '(allow mach-lookup (global-name "com.apple.SystemConfiguration.configd"))'; else echo '(deny necp-client-open)'; fi
  # In Terminal, signing in works by copying the link. An app may open it in your browser
  [ "$KIND" = app ] || echo '(deny lsopen)'
  # Codex has a wall of its own that keeps it to one folder. macOS does not allow one inside another, so this stands in
  [ "$WHAT" != codex ] || cat <<'EOF'
(deny file-write* (subpath (param "HOME")))
(allow file-write* (subpath (param "FOLDER")) (subpath (string-append (param "HOME") "/.codex")) (subpath (string-append (param "HOME") "/Library/Caches")))
(deny file-write* (subpath (string-append (param "HOME") "/Library/LaunchAgents")))
EOF
  # Or the next start could be without a wall
  echo '(deny file-write* (literal (param "SELF")))'
}
walled() {  # walled COMMAND...
  local p="http://127.0.0.1:$PORT" no="localhost,127.0.0.1,::1,.local"
  ONLYVPN_PORT="$PORT" ONLYVPN_VPN="$([ "$WHAT" != claudecheck ] || paste -sd, - < "$CONF/addresses")" HTTP_PROXY="$p" HTTPS_PROXY="$p" ALL_PROXY="$p" http_proxy="$p" https_proxy="$p" all_proxy="$p" NO_PROXY="$no" no_proxy="$no" NODE_USE_ENV_PROXY=1 \
    "$SANDBOX" -p "$WALL" -D "HOME=$HOMEDIR" -D "FOLDER=$(pwd -P)" -D "SELF=$ME" "$@"
}

# ---------- does it hold? ----------
# Prints what is NOT refused. Only the sandbox's own refusal counts, so a bad connection cannot pass for a good wall
PROBE='use Socket qw(:all); my @t = (["IPv4", PF_INET, pack_sockaddr_in(443, inet_aton("1.1.1.1"))], ["IPv6", PF_INET6, pack_sockaddr_in6(443, inet_pton(AF_INET6, "2606:4700:4700::1111"))]);
$SIG{ALRM} = sub { }; for my $t (@t) { my ($n, $f, $a) = @$t;
  socket(my $s, $f, SOCK_STREAM, 0); alarm 4; my $r = connect($s, $a); my $e = $! + 0; alarm 0; print "$n\n" if $r || $e != 1;
  socket(my $u, $f, SOCK_DGRAM, 0); $r = send($u, "x", 0, $a); $e = $! + 0; print "$n (UDP)\n" if $r || $e != 1; }
print "name lookups\n" if gethostbyname("example.com"); print "done\n";'
identity() {  # KIND|VALUE of what an app should not find out. Of an IPv6 address, the part that is your home's
  [ $MACID = 1 ] || ioreg -rd1 -c IOPlatformExpertDevice | awk -F'"' '/IOPlatformSerialNumber/{print "serial number|" $4} /IOPlatformUUID/{print "hardware ID|" $4}'
  networksetup -listallhardwareports | awk '/^Ethernet Address: ..:/{print "network hardware address|" $3; gsub(/:/, "", $3); print "network hardware address|" $3}'
  ifconfig | awk '$1 == "inet6" && $2 ~ /^[23]/ {n = split($2, a, ":"); print "public IPv6 address|" (n > 4 && a[2] a[3] a[4] != "" && a[2] != "" && a[3] != "" && a[4] != "" ? a[1] ":" a[2] ":" a[3] ":" a[4] ":" : $2)}' | sort -u
}
telltale() {  # the names under which this Mac's hardware list keeps any of that; they differ from model to model
  { ioreg -l -w0; ioreg -p IODeviceTree -l -w0; } 2>/dev/null | LC_ALL=C ID="$ID" awk 'BEGIN { n = split(tolower(ENVIRON["ID"]), l, "\n"); for (i = 1; i <= n; i++) { v = l[i]; sub(/^[^|]*\|/, "", v); if (length(v) > 5) want[v] } }
    { t = tolower($0); for (v in want) if (index(t, v) && match($0, /"[A-Za-z0-9 _.,#-]+" = /)) { print substr($0, RSTART + 1, RLENGTH - 5); break } }' | sort -u
}
# Ways to ask macOS about itself and its network, each tried from inside
ASK='ioreg -l -w0
ioreg -p IODeviceTree -l -w0
ifconfig -a
netstat -rn
netstat -an
arp -an
scutil --nwi
echo "show State:/Network/Interface/en0/IPv6" | scutil
networksetup -listallhardwareports
networksetup -getinfo Wi-Fi
lsof -nP -i
ndp -an
ndp -p
route -n get default
route -n get -inet6 2606:4700:4700::1111
sysctl net
dscacheutil -q host -a name $(hostname)
cat /etc/resolv.conf
ipconfig getsummary en0'
readable() {  # reads what they answered: KIND (where from), for what should not be in there
  LC_ALL=C ID="$ID" awk 'BEGIN { n = split(ENVIRON["ID"], l, "\n"); for (i = 1; i <= n; i++) { k = v = l[i]; sub(/\|.*/, "", k); sub(/^[^|]*\|/, "", v); if (length(v) > 5) kind[tolower(v)] = k } }
    /^@@ / { from = substr($0, 4); next }
    { t = tolower($0); for (v in kind) if (index(t, v)) { w = from; if (match($0, /"[^"]+" = /)) w = w ", " substr($0, RSTART + 1, RLENGTH - 5); print kind[v] " (" w ")" } }' | sort -u
}
check() {
  local bad=0 out found other
  echo "Checking the wall around $LABEL..."
  out="$(walled /bin/echo works 2>&1)"
  [ "$out" = works ] || { fail "the sandbox does not start on this macOS: $out"; return 1; }
  out="$(walled /usr/bin/perl -e "$PROBE" 2>&1)"
  case "$out" in done) ok "every connection around your VPN is refused: IPv4, IPv6, UDP and name lookups" ;; *) fail "not refused: $(echo "$out" | grep -v '^done$' | paste -sd, -)" ;; esac
  out="$(walled /usr/bin/curl -s -m 10 "https://$SITE/cdn-cgi/trace" 2>/dev/null | sed -n 's/^ip=//p')"
  if [ -n "$out" ] && mine "$out"; then ok "$SITE sees $out, your VPN"; else fail "from inside, $SITE sees ${out:-nothing, so there is no connection}"; fi

  found="$(walled /bin/sh -c 'echo "$1" | while IFS= read -r c; do echo "@@ $c"; eval "$c" </dev/null; done' - "$ASK" 2>/dev/null | readable)"
  if [ -z "$found" ]; then ok "$([ $MACID = 1 ] || echo "serial number, ")your real IPv6 address and the hardware addresses of your network cards cannot be read"
  else note "$LABEL can still read the following. It cannot connect with it, but it could mention it:"; echo "$found" | sed 's/^/          /'; fi

  other="$(via https://myip.ipip.net/ 6 | grep -Eo '([0-9]{1,3}\.){3}[0-9]{1,3}' | head -1)"
  [ -z "$other" ] || mine "$other" || note "A website in China sees $other instead. If that is your own address, your VPN app sends some websites around the VPN. $SITE is not among them, but pages that $LABEL opens may be, and one could tell it that address. Global mode in the VPN app prevents it"
  return $bad
}

# ---------- starting, and keeping watch ----------
tree() { ps -axo pid=,ppid= | awk -v r="$1" '{ up[$1] = $2 } END { for (p in up) { q = p; n = 0; while (q > 1 && q != r && n++ < 50) q = up[q]; if (q == r) print p } }'; }
tell() { osascript -e "display notification \"$1\" with title \"$LABEL\"" >/dev/null 2>&1; }
watch_vpn() {  # watch_vpn PIDFILE: freezes the app while it would go out by another address than your VPN's
  local pid misses=0 paused=0 why; trap 'exit 0' TERM; trap '' INT HUP
  while [ ! -s "$1" ]; do sleep 1; done; pid="$(cat "$1")"
  while sleep "$EVERY" & wait $!; kill -0 "$pid" 2>/dev/null; do
    why=''
    if seen; then misses=0; mine "$IP" || why="Paused: $SITE now sees $IP ($LAND), not your VPN. If that is your VPN too, run in Terminal: bash onlyvpn.sh vpn"
    else misses=$((misses + 1)); [ $misses -lt 2 ] || why="Paused: your VPN does not answer. It goes on by itself when the VPN is back"; fi
    if [ -n "$why" ]; then
      kill -STOP $(tree "$pid") 2>/dev/null      # each time, as something may have been starting just then
      [ $paused = 1 ] || tell "$why"; paused=1
    elif [ $paused = 1 ] && [ $misses = 0 ]; then kill -CONT $(tree "$pid") 2>/dev/null; paused=0; tell "Your VPN is back"; fi
  done
}
start() {  # start COMMAND...
  local pidfile w rc; pidfile="$(mktemp "$CONF/run.XXXXXX")" || die "Could not write to $CONF"
  watch_vpn "$pidfile" </dev/null >/dev/null 2>&1 & w=$!
  trap : INT HUP TERM                            # these are for the app; the watch goes on until it has ended
  walled /bin/sh -c 'echo $$ >&9; exec 9>&-; exec "$@"' - "$@" 9>"$pidfile"; rc=$?
  kill $w 2>/dev/null; wait $w 2>/dev/null; rm -f "$pidfile"; return $rc
}

find_app() {  # find_app NAME...: sets APP and BIN, and FLAGS for how it is told about the proxy
  local n d; APP=''
  for n in "$@"; do for d in /Applications "$HOME/Applications"; do [ -n "$APP" ] || [ ! -d "$d/$n.app" ] || APP="$d/$n.app"; done; done
  [ -n "$APP" ] || die "$1 is not in your Applications folder."
  BIN="$APP/Contents/MacOS/$(defaults read "$APP/Contents/Info" CFBundleExecutable 2>/dev/null)"; [ -x "$BIN" ] || die "Could not find the program in $APP."
  codesign -d --entitlements - --xml "$APP" 2>/dev/null | tr -d ' \t\n' | grep -q 'com.apple.security.app-sandbox</key><true/>' &&
    die "$LABEL comes with a sandbox of its own, and macOS does not allow one inside another. It cannot be started this way."
  if [ "$WHAT" = claudecheck ]; then FLAGS=''      # nothing is made easier for it than for Claude
  elif [ -d "$APP/Contents/Frameworks/Electron Framework.framework" ]; then
    # --no-sandbox: Chrome's engine wants to put up walls inside this one, which macOS does not allow
    FLAGS="--no-sandbox --proxy-server=http://127.0.0.1:$PORT --force-webrtc-ip-handling-policy=disable_non_proxied_udp"
  else
    FLAGS=''; NETINFO=1
    scutil --proxy | awk -v p="$PORT" '/HTTPSEnable/{e = $3} /HTTPSProxy/{h = $3} /HTTPSPort/{o = $3} END { exit !(e == 1 && h ~ /^(127\.0\.0\.1|localhost)$/ && o == p) }' ||
      die "$LABEL has no proxy setting of its own and uses the one of macOS. Turn on \"system proxy\" in your VPN app, with port $PORT, then try again."
  fi
}

[ "$(uname -s)" = Darwin ] || die "This is for macOS."
mkdir -p "$CONF" && chmod 700 "$CONF" || die "Could not write to $CONF"
LOG="$HOME/Library/Logs/onlyvpn.log"      # not in the hidden folder: a program that may not look at its own output stops at once
HOMEDIR="$(cd "$HOME" && pwd -P)"; LOCAL=''; NETINFO=0; MACID=1; ONLY=0; SITE=claude.ai; FLAGS=''; BIN=''
if [ "${1:-}" = -l ]; then
  LOCAL="$(echo "${2:-}" | tr ',' ' ')"; [ -n "$LOCAL" ] || die "-l needs ports, as in -l 3000,5173"; for p in $LOCAL; do is_port "$p" || die "$p is not a port."; done; shift 2
fi
[ "${1:-}" != check ] || { ONLY=1; shift; set -- "${1:-code}"; }
WHAT="${1:-help}"; [ $# = 0 ] || shift
case "$WHAT" in
  claude)  KIND=app; LABEL=Claude ;;
  code)    KIND=cli; LABEL="Claude Code" ;;
  codex)   KIND=cli; LABEL=Codex; SITE=chatgpt.com; NETINFO=1; MACID=0 ;;
  chatgpt) KIND=app; LABEL=ChatGPT; SITE=chatgpt.com; NETINFO=1; MACID=0 ;;
  claudecheck) KIND=app; LABEL="Claude Check" ;;
  port) is_port "${1:-}" || die "Which port? For example: bash $0 port 7890"; echo "$1" > "$CONF/port"; echo "Remembered."; exit ;;
  vpn) find_port; for SITE in claude.ai chatgpt.com; do if seen; then confirm; echo "$SITE sees $IP ($LAND), your VPN."; else echo "$SITE does not answer through port $PORT."; fi; done; exit ;;
  *) sed -n '2,14p' "$ME" | sed 's/^# \{0,1\}//'; exit ;;
esac

find_port
case "$WHAT" in
  claude) find_app Claude ;; claudecheck) find_app "Claude Check" ;; chatgpt) find_app ChatGPT Codex ;;
  code) BIN="$(command -v claude)" || die "Claude Code is not installed." ;;
  codex) BIN="$(command -v codex)" || die "Codex is not installed."
    case "$HOMEDIR/" in "$(pwd -P)/"*) die "Go to the folder of your project first. Codex may change everything in the folder it is started in." ;; esac
    FLAGS="--sandbox danger-full-access --ask-for-approval untrusted" ;;
esac
confirm; ID="$(identity 2>/dev/null)"; WALL="$(profile)"
check || die "Not started, because the wall does not hold."
[ $ONLY = 0 ] || exit 0

if [ "$KIND" = app ]; then
  # Handed to one that is already open, it would run without the wall
  ! pgrep -f "$APP/Contents/MacOS/" >/dev/null || die "$LABEL is already open, without the wall. Quit it with Cmd-Q, then try again."
  echo "Starting $LABEL. Leave this window open; closing it closes $LABEL."
  SECONDS=0; start "$BIN" $FLAGS "$@" </dev/null >"$LOG" 2>&1; rc=$?
  [ $SECONDS -ge 15 ] || { tail -15 "$LOG"; die "$LABEL ended right away (code $rc), so it may not get along with the wall. The lines above say more."; }
else start "$BIN" $FLAGS "$@"; fi
