#!/bin/bash
# onlyvpn: starts Claude, Claude Code, Codex or ChatGPT so that your VPN is their only way out. Nothing to install, no
# password, and nothing else on this Mac or your router changes.
#
#   bash onlyvpn.sh claude           the Claude app
#   bash onlyvpn.sh code             Claude Code, in the folder you are in
#   bash onlyvpn.sh claudecheck      Claude Check, behind the same wall as both: it shows what they could see
#   bash onlyvpn.sh run COMMAND      any program of Terminal, behind the same wall
#   bash onlyvpn.sh servers          keeps your network away from the servers that Claude starts on this Mac; undo: servers off
#   bash onlyvpn.sh terminal         from then on, claude in a Terminal starts behind the wall by itself; undo: terminal off
#   bash onlyvpn.sh switches         what is open, and the four things that you can switch, with the risk of each
#   bash onlyvpn.sh allow NAME       switch one on: cowork, chrome, apps or docker. Off again: forbid NAME
#   bash onlyvpn.sh update           a safe update of Claude and Claude Code, through your VPN
#   bash onlyvpn.sh codex            Codex, in the folder you are in; chatgpt for the ChatGPT app. Both stricter
#   bash onlyvpn.sh check [NAME]     only test whether everything holds for one of these
#   bash onlyvpn.sh vpn              say which address is your VPN; also when it changed and an app is paused
#   bash onlyvpn.sh port 7890        the HTTP or mixed port of your VPN app, if it is not found by itself
#
# The app Claude Guard has this inside and does the same with a window. What you choose there counts here too.
#
# What is hidden from Claude: your real addresses, router, Wi-Fi names, the hardware addresses of your network cards and
# your location, and every connection but the one to your VPN app's port. All else on this Mac works as usual: your files,
# Git, SSH, logins, servers on this Mac, extensions. For what macOS itself keeps from apps, such as Messages, Mail and Photos,
# macOS asks you, as always. Claude is told "not permitted"; only time zone, region and language are always shown as those of your home.
#
# How: the app runs in macOS's own sandbox, which refuses every connection except to this Mac itself, where your VPN app
# has its port. If the VPN app is closed there is nobody at that port, so there is no network. If websites suddenly see
# another address than your VPN's, the app is frozen until that is over, and no new connection leaves unless it was seen in
# the last seconds that the address is still your VPN's. Started any other way, from the Dock for one, an
# app has none of this. Written for the bash 3.2 that comes with macOS.
set -u; BRIEF=0
PATH="$PATH:/usr/bin:/bin:/usr/sbin:/sbin"
CONF="$HOME/.config/onlyvpn"; EVERY="${ONLYVPN_EVERY:-20}"; SOON="${ONLYVPN_SOON:-3}"; BEATFILE=''; ACTFILE=''; OKFILE=''; WATCHFILE=''; STATEFILE="$CONF/state"
SANDBOX="${SANDBOX_EXEC:-/usr/bin/sandbox-exec}"
ME="$(cd "$(dirname "$0")" && pwd -P)/$(basename "$0")"

die()  { printf '%s\n' "$*" >&2; exit 1; }
ok()   { [ $BRIEF = 1 ] || printf '  ok    %s\n' "$*"; }
note() { printf '  note  %s\n' "$*"; }
info() { [ $BRIEF = 1 ] || note "$@"; }      # nothing that you have to act on
fail() { printf '  FAIL  %s\n' "$*"; bad=1; }

# ---------- your VPN ----------
is_port() { case "$1" in ''|*[!0-9]*) return 1 ;; esac; [ "$1" -ge 1 ] && [ "$1" -le 65535 ]; }
is_ip()   { echo "$1" | grep -Eq '^([0-9]{1,3}\.){3}[0-9]{1,3}$|^[0-9a-fA-F]*:[0-9a-fA-F:]+$'; }
via()     { curl -s -m "${2:-8}" --noproxy '' -x "http://127.0.0.1:$PORT" "$1" 2>/dev/null; }
seen()    { local t; t="$(via "https://$SITE/cdn-cgi/trace")"; IP="$(echo "$t" | sed -n 's/^ip=//p')"; LAND="$(echo "$t" | sed -n 's/^loc=//p')"; is_ip "$IP"; }      # where the service itself sees you
tunnel() {  # the network card that your VPN app made, if it has one. While it is there, the VPN is connected. If it is not clear which one, all
  local c all; all="$(ifconfig 2>/dev/null | awk '/^[a-z]/{n = $1; sub(/:.*/, "", n)} $1 == "inet" && n ~ /^(utun|ipsec|ppp|tun|tap)[0-9]/ && !had[n]++ {print n}')"
  case "$all" in '') return 0 ;; *"
"*) ;; *) echo "$all"; return 0 ;; esac      # none, or just one: no need to ask which of them the internet takes
  c="$(route -n get 1.1.1.1 2>/dev/null | awk '/interface:/{print $2}')"
  if echo "$all" | grep -qxF "${c:-none}"; then echo "$c"; else echo "$all" | paste -sd, -; fi
}
mine()    { [ -n "$1" ] && grep -qxF "$1" "$CONF/addresses" 2>/dev/null; }

find_port() {
  local p; PORT="$(cat "$CONF/port" 2>/dev/null)"; is_port "$PORT" && return
  for p in $(scutil --proxy 2>/dev/null | awk '/HTTPSPort/{print $3}') 7890 7897 1082 1087 1089 6152 2080 2081 8889 10809 10808 12334 20170 33210 8080 1080; do
    PORT="$p"; nc -z -w 1 127.0.0.1 "$p" >/dev/null 2>&1 && [ -n "$(via https://claude.ai/cdn-cgi/trace 5)" ] && { echo "$p" > "$CONF/port"; echo "Found your VPN app on port $p."; return; }
  done
  die "No VPN app found. Connect it, and turn on its local HTTP port (also called mixed port) in its settings. A SOCKS port alone is not enough. If it is on, in Terminal: bash \"$0\" port NUMBER"
}
confirm() {
  seen || seen || die "Not started: $SITE does not answer through port $PORT. Is your VPN connected?"
  mine "$IP" && return
  [ -t 0 ] || die "Not started: $SITE sees you at $IP ($LAND), which you have not confirmed as your VPN. $([ -n "${ONLYVPN_GUARD:-}" ] && echo "If it is, click Back and then Next in Claude Guard, and confirm it there." || echo "In Terminal: bash \"$0\" vpn")"
  local a; read -r -p "$SITE sees you at $IP ($LAND). Is that your VPN? [y/N] " a
  case "$a" in y|Y|yes|Yes) echo "$IP" >> "$CONF/addresses" ;; *) die "Not started. Connect your VPN, or switch its app to global mode, then try again." ;; esac
}

# Asked in two ways: netstat knows every program, but says nothing at all when its input is neither a Terminal nor empty
all_listening() { { netstat -anp tcp </dev/null 2>/dev/null | awk '$NF == "LISTEN" {n = $4; sub(/.*\./, "", n); print n}'; lsof -nP -iTCP -sTCP:LISTEN </dev/null 2>/dev/null | awk 'NR > 1 {n = $9; sub(/.*:/, "", n); print n}'; } | sort -un; }
listening() { all_listening | grep -vxE "$PORT|${DOOR:-0}$(gates)"; }
gates() {  # |PORT of each other gate like ours, as of Claude Code in a Terminal. They lead to the same VPN and refuse the same
  local f p w; for f in "$CONF"/gate.*.door; do [ -s "$f" ] || continue; read -r p w < "$f"
    if ps -o command= -p "$w" 2>/dev/null | grep -q '^/usr/bin/perl -e use strict; use Socket'; then printf '|%s' "$p"; else rm -f "$f" "${f%.door}.tun"; fi; done
}
bad_ports() {  # bad_ports PORT...: those behind which a program of this Mac leads out past the gate, or tells who this Mac is. A port and why
  local p r i ip way u found; r="$(mktemp -d "$CONF/ports.XXXXXX")" || return
  lsof -nP -iTCP -sTCP:LISTEN 2>/dev/null | awk '$1 ~ /^(ControlCe|rapportd|sharingd|remoted)/ {n = $9; sub(/.*:/, "", n); print n, "AirPlay and the like, which tell the hardware address"}' > "$r/0"
  for p in "$@"; do (
      for way in http socks5h; do ip="$(curl -s -m 4 --noproxy '' -x "$way://127.0.0.1:$p" https://1.1.1.1/cdn-cgi/trace 2>/dev/null | sed -n 's/^ip=//p')"; [ -z "$ip" ] || { echo "$p leads out as $ip, past the gate" > "$r/$p"; break; }; done
      if [ -n "$ID" ] && [ ! -s "$r/$p" ]; then
        found="$( { echo "@@ port"; for u in "" info; do curl -s -m 2 --noproxy '*' "http://127.0.0.1:$p/$u" 2>/dev/null | head -c 200000 | LC_ALL=C tr -c '[:print:]\n' ' '; echo; done; } | tee "$r/said.$p" | readable)"
        [ -z "$found" ] || echo "$p tells your $(echo "$found" | head -1 | sed 's/ (.*//')" > "$r/$p"
        ! LC_ALL=C grep -qi deviceID "$r/said.$p" || echo "$p tells the hardware address, as AirPlay does" > "$r/$p"; rm -f "$r/said.$p"; fi
      : > "$r/done.$p" ) & done
  for i in $(seq 150); do [ "$(ls "$r" | grep -c '^done')" -lt $# ] || break; sleep 0.1; done      # the wait of the old bash does not wait for all
  cat "$r"/* 2>/dev/null | sort -un; rm -rf "$r"
}

# ---------- what is protected ----------
# Each of these can be off. vpn: every connection goes through the VPN app. address: this Mac's addresses and router cannot be
# read. freeze: Claude stops when the VPN does. zone, region, language: Claude is always shown those of your home. location: also Wi-Fi
# names. private: what macOS itself keeps from apps, such as Messages. keys: SSH keys, logins, browser data. serial: serial
# number and hardware ID, also of the disk. The last four: see risk
# What counts, in this order: 1. nothing that could contribute to a ban: vpn address freeze zone region language location, and that the
# programs which chrome, apps and docker open cannot show your real address. 2. Claude's features. 3. other privacy, where it
# costs none: private keys serial cowork are off until you want them. Only what Claude reads by itself matters, not what a command could find
PROTECTIONS='vpn address freeze zone region language location private keys serial cowork chrome apps docker'; SWITCHES='cowork chrome apps docker'; OUTSIDE='chrome apps docker'
protections() {  # sets PROTECT, those that are on
  if [ $FREE = 0 ]; then PROTECT='vpn address freeze location keys serial'
  elif [ -e "$CONF/protect" ]; then PROTECT="$(grep -xE "$(echo $PROTECTIONS | tr ' ' '|')" "$CONF/protect" | tr '\n' ' ')"
    grep -qE '^# [234]$' "$CONF/protect" || PROTECT="$PROTECT zone region"      # chosen before there were these two
    grep -qE '^# [34]$' "$CONF/protect" || PROTECT="$(echo " $PROTECT " | sed 's/ private / /; s/ cowork / /')"      # and before features came first
    grep -qxF '# 4' "$CONF/protect" || PROTECT="$PROTECT language"      # and before there was this one
  else local p; PROTECT='vpn address freeze zone region language location'; for p in $OUTSIDE; do grep -qxF "$p" "$CONF/open" 2>/dev/null || PROTECT="$PROTECT $p"; done; fi      # "open" is from before there was "protect"
}
kept() { case " $PROTECT " in *" $1 "*) ;; *) return 1 ;; esac; }
protect() {  # protect NAME...: these and no others
  local p; for p in "$@"; do case " $PROTECTIONS " in *" $p "*) ;; *) die "Which one? $PROTECTIONS" ;; esac; done
  { echo '# what onlyvpn protects'; echo '# 4'; printf '%s\n' "$@"; } > "$CONF/protect.new" && mv "$CONF/protect.new" "$CONF/protect" && rm -f "$CONF/open"
}
is_open() { ! kept "$1"; }
risk() {
  case "$1" in
    cowork) echo "Cowork: Claude works in a small virtual machine of its own.
  Its connections go out through Claude itself, so through your VPN app. Should the machine ever get a connection of its own,
  it is ended at once." ;;
    chrome) echo "Claude in Chrome: Claude reads and clicks in your browser, signed in everywhere as you.
  Risk: the browser is outside the wall. Any page that shows visitors their address shows it to Claude as well, and a page
  may ask the browser for your location. What your browser could see of your home network, Claude could too." ;;
    apps) echo "Controlling other apps: AppleScript, clicking and typing in other programs, opening files, Shortcuts, iPhone simulators.
  Risk: other programs are outside the wall. In a Terminal window that it opens, Claude could run any command, and System
  Settings shows every address of this Mac. This one opens the widest door of all." ;;
    docker) echo "Docker: Claude builds and runs containers.
  Risk: containers run in Docker's own virtual machine, outside the wall, and connect by themselves. They see the address
  that this Mac has without the wall." ;;
  esac
}
real_card() { networksetup -listallhardwareports 2>/dev/null | awk '/^Device: en[0-9]+$/{print $2}' | while read -r c; do ifconfig "$c" 2>/dev/null | grep -q 'inet [0-9]' && echo "$c"; done; }
service_of() { networksetup -listnetworkserviceorder 2>/dev/null | awk -v d="Device: $1)" '/^\([0-9*]+\) /{n = $0; sub(/^\([0-9*]+\) /, "", n)} index($0, d) {print n; exit}'; }
asked() {  # asked HOST ADDRESS HOW...: the address that HOST, reached at ADDRESS, sees of a connection made that way
  local h="$1" a="$2"; shift 2; curl -s --connect-timeout 3 -m 6 --connect-to "$h:443:$a:443" "$@" "https://$h/cdn-cgi/trace" 2>/dev/null | sed -n 's/^ip=//p' | head -1
}
site_address() {  # where SITE is on the internet, asked through the VPN app: this Mac itself may only know a made-up address for it
  local u; for u in "https://1.1.1.1/dns-query?name=$SITE&type=A" "https://dns.google/resolve?name=$SITE&type=A"; do
    curl -s -m 6 --noproxy '' -x "http://127.0.0.1:$1" -H 'accept: application/dns-json' "$u" 2>/dev/null | grep -Eo '"data": *"([0-9]{1,3}\.){3}[0-9]{1,3}"' | head -1 | grep -Eo '([0-9]{1,3}\.){3}[0-9]{1,3}' && return; done
}
# A line for each reason why a program outside the wall could show your real address: REASON, tab, WHAT TO DO, tab, COMMAND.
# A program can tie a connection to a network card. Without Enforce Routes, that one skips the VPN. With it, macOS sends it through
# the VPN all the same, so it still connects. What counts is the address that the far side sees: your VPN's, or another
outside_reasons() {
  local c s n h to a='' t p w x port six=0 fix='In your VPN app, switch Enforce Routes on. In Shadowrocket: Settings > Tunnel. Then disconnect the VPN and connect it again. If it stays like this, also switch Include All Networks on there'
  port="${PORT:-}"; [ -n "$port" ] || port="$(cat "$CONF/port" 2>/dev/null)"
  for c in $(real_card); do
    s="$(service_of "$c")"; n="${s:-$c}"
    if [ -n "$s" ] && ! networksetup -getinfo "$s" 2>/dev/null | grep -q '^IPv6: Off'; then six=1
      printf 'IPv6 is on for %s\tSwitch it off with this command in Terminal. Your internet goes on without it\tnetworksetup -setv6off "%s"\n' "$s" "$s"; fi
    w=''
    for h in "$SITE" 1.1.1.1; do
      if [ "$h" = "$SITE" ]; then [ -n "$a" ] || a="$(site_address "$port")"; [ -n "$a" ] || continue; to="$a"; else to="$h"; fi
      t="$(asked "$h" "$to" --noproxy '*' --interface "$c")"; [ -n "$t" ] || continue
      if mine "$t"; then w=fine; continue; fi
      p="$(asked "$h" "$to" --noproxy '' -x "http://127.0.0.1:$port")"; [ -n "$p" ] || p="$(asked "$h" "$to" --noproxy '' -x "http://127.0.0.1:$port")"
      if [ "$t" = "$p" ]; then w=fine; else w=around; break; fi      # the same as through the VPN app: it did not get around it
    done
    case "$w" in
      around) printf 'a program can go around your VPN over %s\t%s\t\n' "$n" "$fix" ;;
      '') for x in 1.1.1.1 9.9.9.9 223.5.5.5; do      # no site said which address it saw. If nothing gets out that way, all is well
            nc -z -b "$c" -G 3 -w 3 "$x" 443 >/dev/null 2>&1 && { printf 'it could not be told whether a program can go around your VPN over %s\tSee that your VPN is connected, then look again\t\n' "$n"; break; }; done ;;
    esac
  done
  [ $six = 1 ] || [ -z "$(ifconfig 2>/dev/null | awk '/^[a-z]/{t = ($1 ~ /^(utun|tun|tap|ppp|ipsec)/)} !t && $1 == "inet6" && $2 ~ /^[23]/')" ] ||
    printf 'this Mac has a public IPv6 address\tSwitch IPv6 off for the connection that has it. In Terminal: networksetup -setv6off NAME\t\n'
  return 0
}
outside_leaks() { outside_reasons | cut -f1 | paste -sd';' - | sed 's/;/; /g' | awk '{print toupper(substr($0, 1, 1)) substr($0, 2)}'; }      # the same in one line; nothing if it could not
switches() {
  local n; echo "Protected now: $PROTECT"; echo "Claude Guard shows what each of these does. These four are for programs outside the wall:"; echo
  for n in $SWITCHES; do printf '[%s] %s\n' "$(is_open $n && echo ON || echo off)" "$n"; risk $n | sed 's/^/     /'; done
  echo; echo "The last three only count while IPv6 is off and no program can go around your VPN, which Enforce Routes sees to. Now: $(l="$(outside_leaks)"; echo "${l:-both are as they should be}")."
}
allow() {
  local a l; case " $SWITCHES " in *" ${1:-none} "*) ;; *) die "Which one? $SWITCHES" ;; esac
  risk "$1"; l=''; [ "$1" = cowork ] || l="$(outside_leaks)"; [ -z "$l" ] || die "
Not switched on. $l.
Switch IPv6 off for your connection (sudo networksetup -setv6off \"Wi-Fi\") and Enforce Routes on in your VPN app, then try again."
  [ -t 0 ] || die "Run this in Terminal, so that you can answer."
  read -r -p "Switch it on? [y/N] " a; case "$a" in y|Y|yes|Yes) protect $(echo $PROTECT | tr ' ' '\n' | grep -vxF "$1"); echo "On. It counts from the next start." ;; *) echo "Left off." ;; esac
}
browser_leaks() {  # says what a page in your browser would see of you, if that is not your VPN
  local v ip; for v in 4 6; do ip="$(curl -$v -s -m 4 --noproxy '*' "https://$SITE/cdn-cgi/trace" 2>/dev/null | sed -n 's/^ip=//p')"
    [ -z "$ip" ] || mine "$ip" || { echo "Your browser goes around your VPN: $SITE sees it at $ip"; return; }; done
}
what_is_open() {  # sets OPENED: what is not protected. The last four only while nothing outside the wall could show your address
  local p l want=''; OPENED=''; WHY=''; [ $FREE = 1 ] || return 0
  kept keys || OPENED='files'
  for p in vpn address zone region language location private cowork; do kept $p || OPENED="$OPENED $p"; done
  for p in $OUTSIDE; do kept $p || want="$want $p"; done
  if [ -n "$want" ]; then WHY="$(outside_leaks)"; if [ -z "$WHY" ]; then OPENED="$OPENED$want"; else note "This stays closed for now:$want. $WHY"; fi; fi
  l="$(browser_leaks)"; if [ -z "$l" ]; then OPENED="$OPENED links"; else note "Links do not open in your browser, so signing in does not work. $l"; fi
}
on() { case " $OPENED " in *" $1 "*) ;; *) return 1 ;; esac; }
forbid() { case " $SWITCHES " in *" ${1:-none} "*) ;; *) die "Which one? $SWITCHES" ;; esac; is_open "$1" || die "That is not on."; protect $PROTECT "$1"; echo "Off, from the next start."; }

# ---------- home ----------
# Claude is always shown the time zone, region and language of your home, also while you travel and whatever this Mac is set to
ZONE=America/Los_Angeles; REGION=US; TONGUE=en; PLACE=''; SHOWN=''; ISHOME=0
mac_is_home() { [ /etc/localtime -ef "/usr/share/zoneinfo/$ZONE" ]; }      # this Mac itself is set to the time zone of your home
at_home() {  # sets PLACE, what every program is told, and SHOWN, what one with a window is told on top of it
  local n v l r have; PLACE=''; SHOWN=''
  ! kept zone || { PLACE="TZ=$ZONE"; ! mac_is_home || ISHOME=1; }
  kept region || kept language || return 0
  have="$(locale -a 2>/dev/null)"
  for n in LANG LC_ALL LC_COLLATE LC_CTYPE LC_MESSAGES LC_MONETARY LC_NUMERIC LC_TIME; do
    v="${!n:-}"; [[ "$v" =~ ^([a-z][a-z][a-z]?)([_.-]|$) ]] || continue      # C, POSIX and UTF-8 name no language
    v="${BASH_REMATCH[1]}_$REGION.UTF-8"; ! kept language && echo "$have" | grep -qxF "$v" || v="${TONGUE}_$REGION.UTF-8"; PLACE="$PLACE $n=$v"
  done
  l="$(defaults read -g AppleLocale 2>/dev/null)"; r=''; case "$l" in *_*) r="_${l#*_}" ;; esac; l="${l%%[_@]*}"
  ! kept region || r="_$REGION"; ! kept language || l="$TONGUE"; SHOWN="-AppleLocale ${l:-en}$r"
  if kept language; then
    SHOWN="$SHOWN -AppleLanguages (\"$TONGUE-$REGION\")"; PLACE="$PLACE __CF_USER_TEXT_ENCODING=$(printf '0x%X' "$(id -u)"):0x0:0x0"      # macOS names a language there too
    [ -z "${LANGUAGE:-}" ] || PLACE="$PLACE LANGUAGE=${TONGUE}_$REGION"
  else
    l="$(defaults read -g AppleLanguages 2>/dev/null | sed -nE "s/^[^A-Za-z]*([a-z]{2,3}(-[A-Z][a-z]{3})?).*/\"\1-$REGION\"/p" | awk '!had[$0]++' | paste -sd, -)"; [ -z "$l" ] || SHOWN="$SHOWN -AppleLanguages ($l)"
  fi
}

# ---------- the wall ----------
# Everything is allowed except what is refused here; later lines win. An app you use every day needs far too many parts of
# macOS for the other way round. FREE = 1 is for Claude; Codex and ChatGPT get the stricter one.
profile() {
  local p
  cat <<'EOF'
(version 1)
(allow default)

EOF
  # Nothing behind the wall may change what watches over it. It may end other programs, such as a server in another Terminal:
  # should it hit the watch or the gate, nothing gets out any more, and Claude Guard closes Claude
  # Two services that do not exist. That these are refused tells which programs are behind this wall, and behind which start of it
  [ $FREE = 0 ] || echo "(deny mach-lookup (global-name \"local.claudeguard.wall\") (global-name \"local.claudeguard.wall-$$\"))"
  [ -z "${ONLYVPN_GUARD:-}" ] || echo "(deny file-write* (subpath \"${ONLYVPN_GUARD%/Contents/MacOS/*}\"))"
  if ! on vpn; then cat <<'EOF'

; --- network: the VPN app's port and no other. The DNS service would ask your router, and Docker has a network of its own
(deny network*)
(allow network-bind (local unix-socket (subpath "/")))
(allow network-inbound (local unix-socket (subpath "/")))
(allow network-outbound (remote unix-socket (subpath "/")))
(deny network-outbound (remote unix-socket (literal "/private/var/run/mDNSResponder")))
EOF
  fi
  on address || echo '(deny system-socket (socket-domain AF_ROUTE))'
  if [ $FREE = 1 ] && ! on vpn; then cat <<'EOF'
; Servers on this Mac, by TCP. Not by UDP: who listens there hears this Mac's own address announced
(allow network-outbound (remote tcp "localhost:*"))
EOF
    ! on servers || echo '(allow network-bind (local tcp "localhost:*")) (allow network-inbound (local tcp "localhost:*"))'
    echo "(deny network-outbound (remote tcp \"localhost:$PORT\"))"
  fi
  cat <<'EOF'
; A Terminal that runs outside would take commands. So would this Mac itself, by signing in to it or by its screen
; A tmux started behind the wall has a place of its own, which "walled" names to it
(deny network-outbound (remote unix-socket (regex #"/tmux-[0-9]+/")) (remote unix-socket (regex #"/(\.screen|uscreens)/")))
(allow network-outbound (remote unix-socket (subpath (string-append (param "HOME") "/Library/Caches/onlyvpn-tmux"))))
(deny network-outbound (remote tcp "localhost:22") (remote tcp "localhost:3031") (remote tcp "localhost:3283") (remote tcp "localhost:5900"))
EOF
  for p in $EXITS; do echo "(deny network-outbound (remote tcp \"localhost:$p\"))"; done
  on docker || echo '(deny network-outbound (remote unix-socket (regex #"(docker|podman|containerd)[^/]*\.sock$")))'
  [ $FREE = 0 ] || on chrome || echo '(deny network-outbound (remote unix-socket (regex #"/claude-mcp-browser-bridge-"))) (deny network-bind network-inbound (local unix-socket (regex #"/claude-mcp-browser-bridge-")))'
  for p in $DOOR $LOCAL; do echo "(allow network-outbound (remote ip \"localhost:$p\"))"; done
  [ $FREE = 1 ] || for p in $LOCAL; do echo "(allow network-bind (local tcp \"localhost:$p\")) (allow network-inbound (local tcp \"localhost:$p\"))"; done
  cat <<'EOF'

; --- parts of macOS that go online, or start something, outside this wall on an app's behalf
EOF
  on vpn || echo '(deny mach-lookup (global-name "com.apple.nsurlsessiond") (global-name "com.apple.NetworkSharing") (global-name-prefix "com.apple.coremedia.mediaplaybackd") (xpc-service-name-prefix "com.apple.WebKit."))'
  cat <<'EOF'
(when (defined? 'job-creation) (deny job-creation))
(deny mach-lookup (global-name "com.apple.xpc.smd"))      ; Claude would start with the Mac, without the wall
(when (defined? 'file-ioctl) (deny file-ioctl (ioctl-command TIOCSTI)))      ; typing into the Terminal window it runs in
(deny file-write* (subpath (string-append (param "HOME") "/Library/LaunchAgents")))
EOF
  [ $FREE = 1 ] || echo '(deny file-write* (regex #"^/Users/[^/]+/\.(zshrc|zprofile|zshenv|zlogin|zlogout|bash_profile|bash_login|bashrc|profile)$"))'
  on cowork || echo '(deny mach-lookup (xpc-service-name-prefix "com.apple.Virtualization."))'
  on apps || cat <<'EOF'
(deny appleevent-send)
(when (defined? 'hid-control) (deny hid-control))
(deny process-exec (regex #"/Claude\.app/Contents/Helpers/(app-cu-helper|Claude iOS Sim\.app/.*)$"))
(deny mach-lookup (global-name-prefix "com.apple.CoreSimulator.") (global-name-prefix "com.apple.siriactionsd") (global-name-prefix "com.apple.shortcuts"))
EOF
  cat <<'EOF'

; ps belongs to the administrator, and macOS starts no such program inside a sandbox. It can only list what is running
(allow process-exec (literal "/bin/ps") (with no-sandbox))

EOF
  on address || cat <<'EOF'

; --- your addresses and your router
(deny sysctl-read
  (sysctl-name-prefix "net.routetable") (sysctl-name-prefix "net.inet.tcp.pcblist") (sysctl-name-prefix "net.inet.udp.pcblist")
  (sysctl-name-prefix "net.inet.mptcp.pcblist") (sysctl-name-prefix "net.inet.raw.pcblist") (sysctl-name-prefix "net.inet6.icmp6.nd6_"))
(when (defined? 'socket-ioctl) (deny socket-ioctl))
(when (defined? 'mach-priv-task-port) (deny mach-priv-task-port) (allow mach-priv-task-port (target same-sandbox)))      ; taking over a program outside
(deny mach-lookup
  (global-name-prefix "com.apple.SystemConfiguration.")      ; also its helper, which tells the names of your connections and whether IPv6 is on
  (global-name "com.apple.network.IPConfiguration"))
(deny file-read* (subpath "/Library/Preferences/SystemConfiguration") (literal "/private/var/run/resolv.conf")
  (subpath "/private/var/db/dhcpclient") (subpath "/private/var/networkd")
  (regex #"/Library/(Group )?Containers/[^/]*[Ss]hadowrocket"))
(deny iokit-get-properties (iokit-property "IOMACAddress") (iokit-property "local-mac-address"))      ; of the network cards
EOF
  on location || cat <<'EOF'

; --- your location, and the names of Wi-Fi networks, which are on public maps
(deny mach-lookup
  (global-name "com.apple.airportd") (global-name-regex #"^com\.apple\.locationd") (global-name-regex #"^com\.apple\.wifi")
  (global-name-prefix "com.apple.geod") (global-name-prefix "com.apple.routined") (global-name-prefix "com.apple.findmy"))
(deny file-read* (subpath "/private/var/db/locationd") (regex #"^/Library/Preferences/com\.apple\.wifi"))
(deny file-read* (literal "/Library/Preferences/SystemConfiguration/com.apple.airport.preferences.plist") (literal "/Library/Preferences/com.apple.wifi.known-networks.plist"))
EOF
  # Claude may see the real serial number and hardware ID of this Mac, Codex and ChatGPT not
  # The Claude app does not tell its extensions the time zone, so they ask macOS. At home they may. Elsewhere they get UTC
  ! kept zone || [ $ISHOME = 1 ] || echo '(deny file-read* (literal "/private/etc/localtime"))      ; names the time zone that this Mac is set to'
  [ $MACID = 1 ] || cat <<'EOF'

; --- which Mac this is. The serial number of the disk stands among its characteristics
(deny iokit-get-properties
  (iokit-property "IOPlatformSerialNumber") (iokit-property "IOPlatformUUID") (iokit-property "serial-number")
  (iokit-property "mlb-serial-number") (iokit-property "Serial Number") (iokit-property "SerialNumber")
  (iokit-property "USB Serial Number") (iokit-property "kUSBSerialNumberString") (iokit-property "Device Characteristics"))
(when (defined? 'syscall-unix) (deny syscall-unix (syscall-number SYS_gethostuuid)))
EOF
  on address || telltale | while IFS= read -r p; do echo "(deny iokit-get-properties (iokit-property \"$p\"))"; done
  echo '(deny file-read* file-write* (subpath (string-append (param "HOME") "/.config/onlyvpn")))      ; what you answered here
'
  # macOS keeps these from the Claude app when you open it yourself. Started from Terminal it would get them, if Terminal has
  # Full Disk Access. Photos, Maps, Weather, Find My and your own contact card also show where you live
  if [ $FREE = 1 ] && ! on private; then
    cat <<'EOF'

; --- what macOS itself keeps from apps
(deny file-read* file-write*
  (subpath "/Library/Application Support/com.apple.TCC")
  (regex #"\.photoslibrary(/|$)") (regex #"^/Users/[^/]+/Library/Caches/(CloudKit|FamilyCircle|GeoServices|com\.apple\.(findmy|Safari|homed|HomeKit|routined|Maps|geod)[^/]*)(/|$)")
EOF
    for p in Library/{Accounts,Assistant,Biome,Calendars,Containers,Cookies,DuetExpertCenter,"Group Containers",HomeKit,IdentityServices,IntelligencePlatform,Mail,Messages,Metadata/CoreSpotlight,PersonalizationPortrait,Photos,Reminders,Safari,Sharing,StatusKit,Suggestions,Weather} \
      "Library/Application Support/"{AddressBook,CallHistoryDB,CallHistoryTransactions,com.apple.TCC,FaceTime,Knowledge,MobileSync}; do
      echo "  (subpath (string-append (param \"HOME\") \"/$p\"))"
    done
    cat <<'EOF'
)
; Docker keeps its login and its own connections there, and Claude its own things
(allow file-read* file-write* (regex #"^/Users/[^/]+/Library/(Group )?Containers/[^/]*(docker|anthropic|claude)[^/]*(/|$)"))
(deny mach-lookup
  (global-name-prefix "com.apple.contactsd") (global-name-prefix "com.apple.AddressBook.") (global-name-prefix "com.apple.CalendarAgent")
  (global-name-prefix "com.apple.calaccessd") (global-name-prefix "com.apple.remindd") (global-name-prefix "com.apple.photos.") (global-name-prefix "com.apple.photolibraryd"))
EOF
  fi
  if [ $FREE = 1 ] && ! on location; then cat <<'EOF'
(deny file-read* file-write* (regex #"^/Users/[^/]+/Library/(Weather|Containers/com\.apple\.(Maps|weather|geod|findmy)[^/]*|Group Containers/group\.com\.apple\.(weather|Maps|findmy)[^/]*|Caches/(GeoServices|com\.apple\.(findmy|routined|Maps|geod|weather)[^/]*))(/|$)"))
EOF
  fi
  if kept keys; then
    cat <<'EOF'

; --- your other accounts, messages, browsers and keys
(deny file-read* file-write*
EOF
    for p in .ssh .aws .gnupg .kube .netrc .config/gcloud .config/gh  .docker .goldcage .zsh_history .bash_history .zsh_sessions \
      Library/{Accounts,Calendars,Cookies,HomeKit,IdentityServices,Mail,Messages,PersonalizationPortrait,Safari,Suggestions} \
      "Library/Application Support/"{AddressBook,Arc,BraveSoftware,CallHistoryDB,Chromium,com.apple.TCC,Firefox,Google,Knowledge,"Microsoft Edge",MobileSync,Vivaldi}; do
      echo "  (subpath (string-append (param \"HOME\") \"/$p\"))"
    done
    # Your Apple Account, and the list of all you downloaded. For Codex in Terminal, npm may need its file
    for p in Library/Preferences/{MobileMeAccounts.plist,com.apple.LaunchServices.QuarantineEventsV2{,-wal,-shm,-journal}} $([ $FREE = 0 ] && [ "$KIND" != app ] || echo .npmrc); do
      echo "  (literal (string-append (param \"HOME\") \"/$p\"))"
    done
    echo ')'
  fi
  # Codex and the Codex part of ChatGPT stop with an error if they cannot ask macOS for its proxy settings. The second rule
  # hides the address of the router, which often has its hardware address inside, but also stops Apple's way of going online.
  # Claude's quick dictation needs that way, and goes to the gate with it. So the main program of the app may, and what runs inside
  # it may not. Of all that this way tells, the app only asks whether there is a network and of which kind
  if [ "$NETINFO" = 1 ]; then echo '(allow mach-lookup (global-name "com.apple.SystemConfiguration.configd"))'; elif ! on address; then echo '(deny necp-client-open)'; [ "$WHAT" != claude ] || echo "(allow necp-client-open (process-path \"$BIN\"))"; fi
  # Opening anything starts it outside the wall. Only the main program of the Claude app may, for signing in and links, and
  # not what runs inside it. Claude Code in Terminal hands its links to this launcher
  if ! on apps; then echo '(deny lsopen)'; [ "$WHAT" != chatgpt ] || echo '(allow lsopen)'; [ "$WHAT" != claude ] || ! on links || echo "(allow lsopen (process-path \"$BIN\")) (allow appleevent-send (require-all (process-path \"$BIN\") (appleevent-destination \"com.apple.finder\")))"; fi
  if [ $FREE = 1 ]; then echo "(deny file-write* (subpath \"$HELP\"))"; echo "(allow file-write-data (literal \"$HELP/links.$DOOR\"))"; fi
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
  local p="http://127.0.0.1:$DOOR" no="localhost,127.0.0.1,::1,.local" more='' own="$CONF/bin:"      # own: the bash of macOS takes a / inside a pattern for its end
  if [ $FREE = 1 ]; then
    # Sessions that go on after claude has ended would be run by one service for all, which may have been started without the wall
    more="-u TMUX -u TMUX_PANE CLAUDE_CODE_DISABLE_AGENT_VIEW=1 TMUX_TMPDIR=$HOMEDIR/Library/Caches/onlyvpn-tmux"; mkdir -p "$HOMEDIR/Library/Caches/onlyvpn-tmux"
    # Git over SSH goes through the VPN also without the lines in ~/.ssh/config, unless you have a way of your own
    [ ! -x "$HELP/ssh" ] || [ -n "${GIT_SSH_COMMAND:-}${GIT_SSH:-}" ] || [ -n "$(git config --global core.sshCommand 2>/dev/null)" ] || more="$more GIT_SSH_COMMAND=$HELP/ssh"
    # The Claude app does not want to be started with settings for Node, so there only npm knows it, for what it starts
    [ ! -e "$HELP/cards.js" ] || { more="$more npm_config_node_options=--require=$HELP/cards.js"; [ "$KIND" = app ] || [ -n "${NODE_OPTIONS:-}" ] || more="$more NODE_OPTIONS=--require=$HELP/cards.js"; }
  fi
  ONLYVPN_PORT="$DOOR" ONLYVPN_OPEN="$OPENED" ONLYVPN_VPN="$([ "$WHAT" != claudecheck ] || paste -sd, - < "$CONF/addresses")" HTTP_PROXY="$p" HTTPS_PROXY="$p" ALL_PROXY="$p" http_proxy="$p" https_proxy="$p" all_proxy="$p" NO_PROXY="$no" no_proxy="$no" NODE_USE_ENV_PROXY=1 PATH="$([ $FREE = 0 ] || echo "$HELP:")${PATH//"$own"/}" BROWSER="$([ $FREE = 0 ] && echo "${BROWSER:-}" || echo "$HELP/open")" \
    $([ $GROUPED = 1 ] && echo "sudo -n -E -C 10 -u $ME_USER -g $GROUP --") "$SANDBOX" -p "$WALL" -D "HOME=$HOMEDIR" -D "FOLDER=$(pwd -P)" -D "SELF=$ME" /usr/bin/env -u SUDO_COMMAND -u SUDO_USER -u SUDO_UID -u SUDO_GID $more $PLACE "$@"
}

# ---------- servers on this Mac, but not for your network ----------
# The wall cannot tell a server for this Mac from one for the whole network, and many tools start the second kind. macOS's
# own firewall can: Claude runs in a group of its own, and whatever comes from outside for that group is turned away. Making
# the group and the rule takes your password once. Until then your network can reach such servers, as those of any other app
GROUP=onlyvpn; RULE=/etc/pf.anchors/onlyvpn; RIGHTS=/etc/sudoers.d/onlyvpn; ME_USER="$(id -un)"
guarded() { [ -e "$RIGHTS" ] && pf_holds; }
pf_holds() {  # the rule is there, in force and part of what the firewall looks at; if it is not, it is put back
  local i; for i in 1 2; do
    sudo -n /sbin/pfctl -a com.apple/onlyvpn -sr 2>/dev/null | grep -q '^block.* in .*group = ' && sudo -n /sbin/pfctl -s info 2>/dev/null | grep -q '^Status: Enabled' && sudo -n /sbin/pfctl -sr 2>/dev/null | grep -q '^anchor "com.apple/\*" all' && return 0
    [ $i = 2 ] || { sudo -n /sbin/pfctl -a com.apple/onlyvpn -f "$RULE"; sudo -n /sbin/pfctl -E; } >/dev/null 2>&1
  done; return 1
}
servers_ready() {
  local a; if on vpn; then OPENED="$OPENED servers"; return; fi      # then macOS lets any server answer anybody, as for other apps
  if guarded; then OPENED="$OPENED servers fenced"; GROUPED=1; return; fi
  if [ $ONLY = 0 ] && [ -t 0 ] && [ -z "${ONLYVPN_GUARD:-}" ] && [ ! -e "$CONF/no-servers" ]; then      # Claude Guard has a button for it
    echo "For Claude to start servers on this Mac that your network cannot reach, macOS's own firewall has to turn away what comes from outside for Claude, and only for Claude. That takes the password of this Mac once."
    read -r -p "Set it up? [Y/n] " a
    case "$a" in n|N|no|No) touch "$CONF/no-servers" ;; *) sudo /bin/bash "$ME" guard-setup "$ME_USER" && guarded && { OPENED="$OPENED servers fenced"; GROUPED=1; return; }; note "That did not work" ;; esac
  fi
  OPENED="$OPENED servers"; [ $FREE = 0 ] || info "Servers that Claude starts on this Mac can be reached from your network. To keep it out, in Terminal: bash onlyvpn.sh servers"
}
# With these settings sudo becomes the program and does not stay above it. Otherwise fg could not bring back Claude Code after Ctrl-Z
guard_setup() {  # with the rights of the administrator: guard_setup USER
  local g; [ "$(id -u)" = 0 ] && id "$1" >/dev/null 2>&1 && case "$1" in *[!A-Za-z0-9._-]*) false ;; esac || die "This part needs the password of an administrator."
  g="$(dscl . -read /Groups/$GROUP PrimaryGroupID 2>/dev/null | awk '{print $2}')"
  if [ -z "$g" ]; then g=700; while dscl . -list /Groups PrimaryGroupID | awk '{print $2}' | grep -qx "$g"; do g=$((g + 1)); done; dscl . -create /Groups/$GROUP && dscl . -create /Groups/$GROUP RealName "Claude behind onlyvpn" && dscl . -create /Groups/$GROUP PrimaryGroupID "$g" || return 1; fi
  printf '# onlyvpn: whatever comes from outside for the group of Claude is turned away, and nothing of it leaves but to this Mac itself\nblock return in quick on ! lo0 proto tcp from any to any group %s\nblock drop in quick on ! lo0 proto udp from any to any group %s\nblock return out quick on ! lo0 proto { tcp udp } from any to any group %s\n' "$g" "$g" "$g" > "$RULE" && chmod 644 "$RULE" || return 1
  printf '%s\n' "# onlyvpn: $1 may start programs in the group of Claude, inside macOS's sandbox only, and look whether the firewall's rule is there" \
    'Defaults!/usr/bin/sandbox-exec closefrom_override, !use_pty, !pam_session, !pam_setcred' "$1 ALL=($1:$GROUP) NOPASSWD:SETENV: /usr/bin/sandbox-exec" "$1 ALL=(root) NOPASSWD: /sbin/pfctl -a com.apple/onlyvpn -sr, /sbin/pfctl -a com.apple/onlyvpn -f $RULE, /sbin/pfctl -sr, /sbin/pfctl -s info, /sbin/pfctl -E" > "$RIGHTS.new"
  chmod 440 "$RIGHTS.new"; visudo -cqf "$RIGHTS.new" && mv "$RIGHTS.new" "$RIGHTS" || { rm -f "$RIGHTS.new"; return 1; }
}
guard_off() { sudo /bin/sh -c "rm -f $RIGHTS $RULE; pfctl -a com.apple/onlyvpn -F rules; dscl . -delete /Groups/$GROUP" >/dev/null 2>&1; echo "Removed. Your network can reach the servers that Claude starts, as those of any other app."; }

# ---------- SSH and Git over SSH ----------
# ssh knows nothing about proxies. The helper named ssh sends it, and Git, through the VPN app's port. Programs that do not ask
# for that one, such as scp, need these lines at the end of ~/.ssh/config: "terminal" adds them. They only
# count for a program behind the wall, which has ONLYVPN_PORT, and only where you have not set another way yourself
SSHLINES='# onlyvpn: behind the wall, SSH goes through the VPN app. Does nothing for other programs
Match exec "test -n \"$ONLYVPN_PORT\"" !host localhost,127.0.0.1,::1
  ProxyCommand /usr/bin/nc -X connect -x 127.0.0.1:"$ONLYVPN_PORT" %h %p'
ssh_lines() { mkdir -p "$HOME/.ssh" && chmod 700 "$HOME/.ssh" && printf '\n%s\n' "$SSHLINES" >> "$HOME/.ssh/config"; }

# ---------- "claude" in a Terminal ----------
# With these lines in the settings of your Terminal, claude starts behind the wall by itself, just as you type it. Behind the wall
# they put the helpers for links and SSH first again, as macOS sorts the places of programs anew in each Terminal. Without this
# launcher they say so, and start nothing without protection
shell_file() { case "${SHELL:-/bin/zsh}" in */zsh) echo "${ZDOTDIR:-$HOME}/.zshrc" ;; */bash) echo "$HOME/.bash_profile" ;; *) return 1 ;; esac; }
terminal_set() { local f; f="$(shell_file)" && grep -q '^# onlyvpn: claude' "$f" 2>/dev/null; }
quoted() { printf "'%s'" "$(printf '%s' "$1" | sed "s/'/'\\\\''/g")"; }
shell_lines() {
  printf '%s\n' '# onlyvpn: claude starts behind the wall by itself. To start it without: with its full path, such as ~/.local/bin/claude' 'unalias claude 2>/dev/null' \
    'if [ -n "${ONLYVPN_PORT:-}" ]; then PATH="$HOME/Library/Caches/onlyvpn:$PATH"; else PATH="$HOME/.config/onlyvpn/bin:$PATH"; fi' 'function claude {' \
    '  if [ -n "${ONLYVPN_PORT:-}" ]; then command claude "$@"; else "$HOME/.config/onlyvpn/bin/claude" "$@"; fi' '}' '# onlyvpn: end'
}
# This is what they start. It lies in a folder of its own that comes first, so that it also counts where another command starts
# claude, as in caffeinate -i claude, or a script of yours. No program behind the wall can see or change it
SHIM="$CONF/bin/claude"
shim() {
  printf '%s\n' '#!/bin/bash' '# Part of onlyvpn: claude, behind the wall' "by=$(quoted "$ME")" "[ ! -r \"\$by\" ] || $([ -z "${ONLYVPN_GUARD:-}" ] || echo "ONLYVPN_GUARD=$(quoted "$ONLYVPN_GUARD") ")exec /bin/bash \"\$by\" code \"\$@\"" \
    'real="$(type -aP claude | grep -vxF "$HOME/.config/onlyvpn/bin/claude" | head -1)"' \
    'echo "Claude Guard is not where it was, so claude would start without protection. Put it back into your Applications folder and open it once. To start claude all the same: ${real:-its full path}" >&2; exit 1'
}
real_claude() { type -aP claude | grep -vxF "$SHIM" | head -1; }
# The lines are as this version writes them, and nothing below them gives claude another meaning or puts another folder first, as an installer may do later
terminal_well() {
  local f; f="$(shell_file)" && [ "$(sed -n '/^# onlyvpn: claude/,/^# onlyvpn: end/p' "$f")" = "$(shell_lines)" ] && [ -x "$SHIM" ] && [ "$(cat "$SHIM")" = "$(shim)" ] && ! sed '1,/^# onlyvpn: end/d' "$f" | grep -qE '^[^#]*((^|[; ])PATH=|(^|[; ])path=|alias +(-g +)?claude=|(function +)claude( |\(|$)|(^|[; ])claude *\(\))'
}
settled() { case "$ME" in /Volumes/*|*/AppTranslocation/*) return 1 ;; esac; }      # not started from the disk image, whose place is gone later
terminal_mend() { terminal_set && [ -n "${ONLYVPN_GUARD:-}" ] && settled && ! terminal_well && terminal >/dev/null; }      # turned on earlier: kept as it should be
terminal() {  # terminal, or terminal off
  local f; f="$(shell_file)" || die "Only zsh and bash are known here. Start Claude Code with: bash $ME code"
  [ "${1:-}" = off ] || settled || die "Drag Claude Guard into your Applications folder and open it from there. Then turn this on"
  [ "${1:-}" != off ] || [ ! -e "$HOME/.ssh/config" ] || { awk '/^# onlyvpn: /{skip = 3} skip > 0 {skip--; next} {print}' "$HOME/.ssh/config" > "$CONF/ssh.new" && cat "$CONF/ssh.new" > "$HOME/.ssh/config"; rm -f "$CONF/ssh.new"; }
  if terminal_set; then awk '/^# onlyvpn: claude/ {n = 12; next} n < 0 {n = 0; if (/^# onlyvpn: end/) next} n > 0 {n = /^}$/ ? -1 : n - 1; next} {print}' "$f" > "$CONF/shell.new" && cat "$CONF/shell.new" > "$f"; rm -f "$CONF/shell.new"; fi
  [ "${1:-}" != off ] || { echo "Removed. claude in a new Terminal window starts without the wall."; return; }
  [ ! -s "$f" ] || [ -z "$(tail -c 1 "$f")" ] || echo >> "$f"      # a last line without an end would swallow the first of these
  shell_lines >> "$f"; mkdir -p "$CONF/bin" && shim > "$SHIM.new" && chmod 755 "$SHIM.new" && mv "$SHIM.new" "$SHIM" || die "Could not write to $CONF"
  grep -q '^# onlyvpn: ' "$HOME/.ssh/config" 2>/dev/null || ssh_lines
  echo "From the next Terminal window on, claude starts behind the wall."
}

# ---------- a safe update ----------
# Everything is fetched from behind the wall. The new app only takes the old one's place if macOS says that it comes from
# the same maker, that Apple has checked it, and that it is newer. The old one is kept until the next update
MAKER='anchor apple generic and certificate leaf[subject.OU] = "Q6L2SF6YDW"'      # Anthropic
newer() { [ "$1" != "$2" ] && [ "$(printf '%s\n%s\n' "$1" "$2" | sort -t. -k1,1n -k2,2n -k3,3n | tail -1)" = "$1" ]; }
version() { defaults read "$1/Contents/Info" CFBundleShortVersionString 2>/dev/null; }
# macOS only lets an app change others if you allow that once, under App Management. Asked before anything is fetched. What you
# allowed counted for the version of Claude Guard at that time: a newer one is asked about anew, and the old answer would be in the
# way. So that one is cleared, but only once for each version, as what you have answered since then has to stay
may_change() {
  local i t="$APP/.onlyvpn" is; is="$(shasum "${ME%/Resources/*}/MacOS/ClaudeGuard" 2>/dev/null | cut -c1-40)"      # has its signature inside, so each version has another
  for i in 1 2; do if ( : > "$t" ) 2>/dev/null; then rm -f "$t"; return; fi; [ $i = 1 ] && [ -n "$is" ] && [ "$(cat "$CONF/asked-for" 2>/dev/null)" != "$is" ] || break
    ! tccutil reset SystemPolicyAppBundles local.claudeguard >/dev/null 2>&1 || echo "$is" > "$CONF/asked-for"; done
  [ -O "$APP" ] || die "$APP does not belong to you, so Claude cannot be updated here. Drag Claude into the Applications folder yourself"
  die "macOS has to allow this once: switch on Claude Guard in System Settings > Privacy & Security > App Management, then come back. If it is on already, quit Claude Guard and open it again. Until then Claude stays as it is, and works"
}
# The old one is kept under a name that macOS does not take for an app. Otherwise a link for Claude, as after signing in, could open that one, without the wall
lay_down() {  # one from before it was kept that way. If macOS does not let it be renamed yet, macOS at least forgets that it is there
  [ ! -d "$CONF/previous/Claude.app" ] || mv "$CONF/previous/Claude.app" "$CONF/previous/Claude $(version "$CONF/previous/Claude.app")" 2>/dev/null ||
    /System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -u "$CONF/previous/Claude.app" >/dev/null 2>&1
}
update_app() {
  local have feed new url dir app old id p rc; find_app Claude; have="$(version "$APP")"
  codesign --verify --deep --strict -R="$MAKER" "$APP" 2>/dev/null || die "The Claude in $APP is not a genuine one from Anthropic, or was changed. Download it again from claude.ai/download"
  # First as the app itself asks, with the number that it has given itself, then the public list
  id="$(cat "$HOME/Library/Application Support/Claude/ant-did" 2>/dev/null | base64 -D 2>/dev/null | tr -cd '0-9a-fA-F-')"
  for feed in "https://api.anthropic.com/api/desktop/darwin/universal/squirrel/update?device_id=$id&version=$have&os_version=$(sw_vers -productVersion)" https://downloads.claude.ai/releases/darwin/universal/RELEASES.json; do
    dir="$(walled /usr/bin/curl -sL -m 20 "$feed" 2>/dev/null)"; url="$(echo "$dir" | tr ',{}' '\n' | sed -nE 's/.*"url" *: *"(https:[^"]*\.zip)".*/\1/p' | tail -1)"
    new="$(echo "$url" | grep -oE '[0-9]+\.[0-9]+\.[0-9]+' | head -1)"; [ -z "$new" ] || ! newer "$new" "$have" || break; url=''
  done
  if [ "${1:-}" = look ]; then echo "$([ -n "$url" ] && echo "new $new" || echo "none $have")"; return; fi
  [ -n "$url" ] || { echo "Claude $have: Anthropic offers nothing newer."; return; }
  ! pgrep -f "$APP/Contents/MacOS/" >/dev/null || die "Claude $new is there. Quit Claude with Cmd-Q first, then try again."
  may_change
  echo "Claude $have: getting $new..."; dir="$(mktemp -d "$CONF/update.XXXXXX")" || return 1
  walled /usr/bin/curl -fL -m 1800 --progress-bar "$url" > "$dir/new.zip" & p=$!; trap 'kill $(tree $p) 2>/dev/null; rm -rf "$dir"; exit 1' TERM; wait $p; rc=$?; trap '' TERM      # up to here it can be stopped
  [ $rc = 0 ] && ditto -xk "$dir/new.zip" "$dir/new" || { rm -rf "$dir"; die "The download did not work. Claude stays as it is."; }
  app="$dir/new/Claude.app"
  if ! codesign --verify --deep --strict -R="$MAKER and identifier \"com.anthropic.claudefordesktop\"" "$app" || ! spctl -a -t exec "$app" || ! newer "$(version "$app")" "$have"; then
    rm -rf "$dir"; die "What came is not a newer, genuine Claude that Apple has checked. It was thrown away, and Claude stays as it is."; fi
  ! pgrep -f "$APP/Contents/MacOS/" >/dev/null || { rm -rf "$dir"; die "Claude was opened in the meantime, so it stays as it is. Quit it with Cmd-Q first, then try again."; }
  mv "$APP" "$dir/old" 2>/dev/null || { rm -rf "$dir"; die "macOS did not let the new Claude be put in place. Claude stays as it is."; }
  mv "$app" "$APP" || { mv "$dir/old" "$APP"; rm -rf "$dir"; die "Could not put the new one in place. Claude stays as it is."; }
  old="$CONF/previous"; rm -rf "$old"; mkdir -p "$old"; old="$old/Claude $have"; mv "$dir/old" "$old"
  rm -rf "$dir"; echo "The old one is in $old."; echo "Claude is now $(version "$APP")."
}
update() {
  lay_down; find_port; confirm; open_gate; ID="$(identity 2>/dev/null)"; what_is_open >/dev/null; ONLY=1; servers_ready >/dev/null; WALL="$(profile)"
  case "${1:-}" in app) update_app; return ;; look) update_app look; return ;; esac
  ( update_app ); BIN="$(real_claude)"; [ -n "$BIN" ] || return 0
  echo; echo "Claude Code:"; walled "$BIN" update
}

# ---------- links ----------
# In place of "open", which the wall refuses: hands links, and nothing else, to this launcher, which opens them in your browser
HELPER='#!/bin/bash
# Part of onlyvpn. Behind its wall this stands in for "open": for links, documents and folders. Programs only with that switch on
# Each start of Claude has a way of its own. An extension of the Claude app is not told which one, but the wall refuses all others
hand() { local w; for w in "$(dirname "$0")"/links.${ONLYVPN_PORT:-*}; do [ -p "$w" ] && { printf "%s\n" "$1" > "$w"; } 2>/dev/null && exit; done; }
show=""; [ "$#" = 2 ] && [ "$1" = -R ] && { show=-R; shift; }
if [ "$#" = 1 ]; then
  case "$1" in http://*|https://*) hand "$1" ;; -*) ;; *) [ ! -e "$1" ] || hand "$show$(cd "$(dirname "$1")" && pwd -P)/$(basename "$1")" ;; esac
fi
for u in "$@"; do case "$u" in http://*|https://*) hand "$u" ;; esac; done
exec /usr/bin/open "$@"'
SSHHELPER='#!/bin/bash
# Part of onlyvpn. Behind its wall SSH goes through the VPN port, unless that host has a way of its own
if [ -n "$ONLYVPN_PORT" ]; then
  how="$(/usr/bin/ssh -G "$@" 2>/dev/null)"
  echo "$how" | grep -iE "^proxy(command|jump) " | grep -qvi " none$" || echo "$how" | grep -qE "^hostname (localhost|127\.0\.0\.1|::1)$" || set -- -o "ProxyCommand=/usr/bin/nc -X connect -x 127.0.0.1:$ONLYVPN_PORT %h %p" "$@"
fi
exec /usr/bin/ssh "$@"'
CARDS='// Part of onlyvpn. Behind its wall no program may list the network cards of this Mac, as your real address is among them. Next.js,
// webpack and others would stop at that, so they are told of the one that leads to this Mac itself
const os = require("os"), real = os.networkInterfaces;
os.networkInterfaces = function networkInterfaces() { try { return real.call(os) } catch { return { lo0: [{ address: "127.0.0.1", netmask: "255.0.0.0", family: "IPv4", mac: "00:00:00:00:00:00", internal: true, cidr: "127.0.0.1/8" }] } } };
try { require("module").syncBuiltinESMExports() } catch {}'
hand_over() {  # hand_over WHAT: opens it outside the wall. Not what would run there: the switch "apps" is for that
  case "$1" in https://*|http://localhost[:/]*|http://127.0.0.1[:/]*) /usr/bin/open "$1"; return ;; -R/*) /usr/bin/open -R "${1#-R}"; return ;; /*) ;; *) return ;; esac
  case "$(echo "$1" | tr '[:upper:]' '[:lower:]')" in *.app|*.command|*.tool|*.sh|*.terminal|*.workflow|*.action|*.pkg|*.mpkg|*.scpt|*.scptd|*.applescript|*.jar|*.prefpane|*.webloc|*.inetloc|*.fileloc) return ;; esac
  if [ -d "$1" ] || { [ -f "$1" ] && [ ! -x "$1" ]; }; then /usr/bin/open "$1"; fi
}
links_ready() {  # each start has a way of its own, as several windows may be open
  local f w; w="$(gates)|"; for f in "$HELP"/links "$HELP"/links.*; do case "$w" in *"|${f##*.}|"*) ;; *) rm -f "$f" ;; esac; done
  mkdir -p "$HELP" && printf '%s\n' "$HELPER" > "$HELP/open" && printf '%s\n' "$SSHHELPER" > "$HELP/ssh" && chmod 755 "$HELP/open" "$HELP/ssh"; printf '%s\n' "$CARDS" > "$HELP/cards.js"; on links || return 0
  LINKSMINE=1; w="$HELP/links.$DOOR"; rm -f "$w"; mkfifo -m 600 "$w" && exec 8<>"$w" || return 0
  ( trap '' INT HUP; while IFS= read -r u <&8; do hand_over "$u" >/dev/null 2>&1; sleep 1; done ) >/dev/null 2>&1 7>&- & LINKSPID=$!; disown
}

# ---------- the gate ----------
# Claude does not get the VPN app's port itself but this one in front of it. A VPN app hands on what is meant for your home
# network, such as the page of your router, and the gate does not. All else it passes on as it comes
GATE='use strict; use Socket qw(:all); use IO::Select; my ($vpn, $file, $tun, $beat, $act, $ok, $soon, $watch) = @ARGV; my $boss = getppid; my ($last, $grace, $dead, $cut) = (time, 0, 0, 0); $SIG{CHLD} = "IGNORE"; $SIG{INT} = $SIG{HUP} = $SIG{PIPE} = "IGNORE";
sub four { my @b = unpack "C4", shift; $b[0] == 0 || $b[0] == 10 || $b[0] == 127 || $b[0] >= 224 || ($b[0] == 100 && ($b[1] & 192) == 64) || ($b[0] == 169 && $b[1] == 254) || ($b[0] == 172 && ($b[1] & 240) == 16) || ($b[0] == 192 && $b[1] == 168) || ($b[0] == 198 && ($b[1] & 254) == 18) }
sub home { my $h = lc shift; $h =~ s/^\[|\]$//g; $h =~ s/%.*//; $h =~ s/\.+$//; return 1 if $h eq "" || $h !~ /^[a-z0-9._:-]+$/;
  if ($h =~ /:/) { my $a = inet_pton(AF_INET6, $h) or return 1; my @w = unpack "n8", $a; return 1 if ($w[0] & 0xfe00) == 0xfc00 || ($w[0] & 0xffc0) == 0xfe80 || $w[0] >= 0xff00; return four(substr $a, 12) if !grep($_, @w[0 .. 4]) || ($w[0] == 0x64 && $w[1] == 0xff9b); return four(substr $a, 2, 4) if $w[0] == 0x2002; return 0 }
  if ($h =~ /^(0x[0-9a-f]*|[0-9]+)(\.(0x[0-9a-f]*|[0-9]+)){0,3}$/) { my $a = inet_aton($h) or return 1; return four($a) }
  $h !~ /\./ || $h =~ /(^|\.)(local|lan|home|internal|intranet|localdomain|home\.arpa|in-addr\.arpa|nip\.io|sslip\.io|xip\.io|localtest\.me|lvh\.me|fritz\.box|tplogin\.cn|tplinkwifi\.net|tplinklogin\.net|miwifi\.com|router\.asus\.com|asusrouter\.com|routerlogin\.(net|com)|melogin\.cn|falogin\.cn|leike\.cc|orbilogin\.(net|com)|myrouter\.io|zte\.home|huaweimobilewifi\.com|hiwifi\.com|phicomm\.me|my\.keenetic\.net|speedport\.ip|livebox\.home)$/ }
sub head { my $s = shift; my $b = ""; while ($b !~ /\r?\n\r?\n/) { return if length $b > 262144 || !sysread($s, $b, 65536, length $b) } $b =~ /^(.*?\r?\n)\r?\n(.*)$/s; ($1, $2) }
sub up { return 0 if $dead; open(my $t, "<", $tun) or return 0; my $n = <$t>; close $t; for my $c (split /,/, $n // "") { return 0 if $c =~ /^([a-z]+[0-9]+)\s*$/ && `/sbin/ifconfig $1 2>/dev/null` !~ /^\s+inet /m } 1 }
sub all { my ($s, $b) = @_; while (length $b) { my $n = syswrite($s, $b) or return 0; substr($b, 0, $n) = "" } 1 }
my $l; socket($l, PF_INET, SOCK_STREAM, 0) && bind($l, pack_sockaddr_in(0, INADDR_LOOPBACK)) && listen($l, 256) or exit 1; open(my $f, ">", "$file.new") or exit 1; print $f +(unpack_sockaddr_in(getsockname $l))[0]; close $f; rename "$file.new", $file;
my $door = IO::Select->new($l); while (getppid == $boss) { my $got = $door->can_read(2); my $now = time; $grace = $now + 5 if abs($now - $last) > 6; $last = $now;      # after sleep, the watch gets a moment
  my @s = stat $beat; $dead = @s && abs($now - $s[9]) > 15 && $now > $grace; if ($dead && !$cut) { $cut = 1; system("/usr/bin/pkill", "-KILL", "-P", $$) } $cut = 0 unless $dead;      # the watch has stopped: nothing goes on
  next unless $got; accept(my $c, $l) or next; my $p = fork; if ($p) { close $c; next } exit 0 unless defined $p; close $l;
  my ($h, $rest) = head($c) or exit; $h =~ m{^(\S+) +(\S+) +(HTTP/\S+)} or exit; my ($verb, $to, $how, $host, $port, $path) = ($1, $2, $3);
  if ($verb eq "CONNECT") { ($host, $port) = $to =~ /^(.*):(\d+)$/ or exit } else { ($host, $port, $path) = $to =~ m{^http://(?:[^/@]*@)?(\[[^\]]*\]|[^/:?]*)(?::(\d+))?(.*)$}i or do { all($c, "HTTP/1.1 400 Not for a proxy\r\nContent-Length: 0\r\n\r\n"); exit }; $port ||= 80; $path = "/$path" if $path !~ m{^/} }
  if (home($host)) { all($c, "HTTP/1.1 403 Your home network is hidden from Claude\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"); exit }
  # Nothing new goes out on a look that is older than a few seconds. The watch is told to look now, and this connection waits for it
  if (!$dead && -e $ok) { my ($since, $told) = (time, 0); while (abs(time - ((stat $ok)[9] // 0)) > $soon) {
    unless ($told++) { my @a = stat $act; unless (@a && $a[7] && $a[9] == time) {      # once a second is enough, however many wait
      if (open(my $t, ">", $act)) { print $t "$$ ", time; close $t } if (open(my $w, "<", $watch)) { my $n = <$w> // ""; close $w; kill "USR2", $1 if $n =~ /^(\d+)$/ } } }
    if (time - $since > 9) { all($c, "HTTP/1.1 502 Not known what the servers would see\r\nContent-Length: 0\r\n\r\n"); exit } select(undef, undef, undef, 0.02) } }
  my $v; unless (up() && socket($v, PF_INET, SOCK_STREAM, 0) && connect($v, pack_sockaddr_in($vpn, INADDR_LOOPBACK))) { all($c, "HTTP/1.1 502 The VPN is off\r\nContent-Length: 0\r\n\r\n"); exit }
  all($v, "CONNECT $host:$port HTTP/1.1\r\nHost: $host:$port\r\n\r\n"); my ($a, $more) = head($v); defined $a or exit;
  $a =~ s{^HTTP/\S+ 2[^\r\n]*}{HTTP/1.0 200 Connected} if $how eq "HTTP/1.0";      # the nc of macOS, through which SSH goes, knows no other answer
  if ($verb eq "CONNECT" || $a !~ m{^HTTP/\S+ 2}) { all($c, "$a\r\n$more"); exit if $a !~ m{^HTTP/\S+ 2}; all($v, $rest) or exit }
  else { my @h = grep { !/^(proxy-[a-z-]+|connection|keep-alive):/i } split /\r?\n/, $h; shift @h; all($v, join("\r\n", "$verb $path HTTP/1.1", @h, "Connection: close", "", "") . $rest) or exit; all($c, $more) }
  my $w = IO::Select->new($c, $v); while (my @r = $w->can_read) { for my $s (@r) { my $o = $s == $c ? $v : $c; if (sysread($s, my $b, 65536)) { all($o, $b) or exit } else { shutdown($o, 1); $w->remove($s) } } last unless $w->count } exit }'
open_gate() {
  local f i; f="$(mktemp "$CONF/gate.XXXXXX")" || die "Could not write to $CONF"; rm -f "$f"
  DOORFILE="$f.door"; TUNFILE="$f.tun"; BEATFILE="$f.beat"; ACTFILE="$f.act"; OKFILE="$f.ok"; WATCHFILE="$f.watch"; [ "$WHAT" = claude ] || STATEFILE="$f.state"; TUN="$(tunnel)"; [ -z "$TUN" ] || HADTUN=1; echo "$TUN" > "$TUNFILE"; : > "$ACTFILE"
  /usr/bin/perl -e "$GATE" "$PORT" "$f" "$TUNFILE" "$BEATFILE" "$ACTFILE" "$OKFILE" "$SOON" "$WATCHFILE" </dev/null >/dev/null 2>&1 7>&- & GATEPID=$!; disown; trap 'kill -CONT $GATEPID 2>/dev/null; kill $GATEPID $LINKSPID 2>/dev/null; [ $LINKSMINE = 0 ] || rm -f "$HELP/links.$DOOR"; [ "$STATEFILE" = "$CONF/state" ] || rm -f "$STATEFILE"; rm -f "$TUNFILE" "$DOORFILE" "$BEATFILE" "$ACTFILE" "$OKFILE" "$WATCHFILE"' EXIT
  for i in $(seq 50); do [ ! -s "$f" ] || break; sleep 0.1; done; DOOR="$(cat "$f" 2>/dev/null)"; rm -f "$f"; is_port "$DOOR" || die "Not started: the gate in front of your VPN app does not open."
  DOORFILE="$f.door"; echo "$DOOR $GATEPID" > "$DOORFILE"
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
at_once() { local f="$1"; shift; ( "$@" > "$f" 2>/dev/null; : > "$f.done" ) & }      # at_once FILE COMMAND...: does not wait for it
until_done() { local i f; for f in "$@"; do for i in $(seq 400); do [ ! -e "$f.done" ] || break; sleep 0.05; done; done; }      # the wait of the old bash does not wait for all
sees_site() { walled /usr/bin/curl -s -m 10 "https://$SITE/cdn-cgi/trace" | sed -n 's/^ip=//p'; }
sees_router() { local l; l="$(netstat -rn -f inet </dev/null 2>/dev/null | awk '$1 == "default" && $NF ~ /^en/ {print $2; exit}')"; walled /usr/bin/curl -s -m 5 -p -o /dev/null -w '%{http_code}' "http://${l:-192.168.1.1}/"; }
sees_itself() { walled /bin/sh -c 'echo "$1" | while IFS= read -r c; do echo "@@ $c"; eval "$c" </dev/null; done' - "$ASK" 2>/dev/null | readable; }
sees_me() { via "$1" 6 | grep -Eo '([0-9]{1,3}\.){3}[0-9]{1,3}' | head -1; }
check() {
  local bad=0 out found other d
  echo "Checking the wall around $LABEL..."
  out="$(walled /bin/echo works 2>&1)"
  [ "$out" = works ] || { fail "the sandbox does not start on this macOS: $out"; return 1; }
  d="$(mktemp -d "$CONF/check.XXXXXX")" || die "Could not write to $CONF"
  at_once "$d/probe" walled /usr/bin/perl -e "$PROBE"; at_once "$d/site" sees_site; at_once "$d/itself" sees_itself; [ $FREE = 0 ] || at_once "$d/router" sees_router
  # Only to tell you about other websites. It changes nothing about the wall, so Claude Code in a Terminal does not wait for it
  [ "$WHAT" = code ] || { at_once "$d/abroad" sees_me https://ipinfo.io/ip; at_once "$d/china" sees_me https://myip.ipip.net/; }
  until_done "$d/probe" "$d/site" "$d/itself" $([ $FREE = 0 ] || echo "$d/router") $([ "$WHAT" = code ] || echo "$d/abroad" "$d/china")
  out="$(cat "$d/probe" 2>/dev/null)"
  if on vpn; then note "$LABEL may go around your VPN, as \"only through my VPN\" is off"; else case "$out" in done) ok "every connection around your VPN is refused: IPv4, IPv6, UDP and name lookups" ;; *) fail "not refused: $(echo "${out:-no answer}" | grep -v '^done$' | paste -sd, -)" ;; esac; fi
  out="$(cat "$d/site" 2>/dev/null)"
  if [ -n "$out" ] && mine "$out"; then ok "$SITE sees $out, your VPN"; else fail "from inside, $SITE sees ${out:-nothing, so there is no connection}"; fi
  [ -e "$d/itself.done" ] || fail "it could not be told what $LABEL can read about this Mac's network"
  found="$(cat "$d/itself" 2>/dev/null)"
  if [ -z "$found" ]; then ok "$([ $MACID = 1 ] || echo "serial number, ")your real IPv6 address and the hardware addresses of your network cards cannot be read"
  else note "$LABEL can still read the following. It cannot connect with it, but it could mention it:"; echo "$found" | sed 's/^/          /'; fi

  [ -z "$BADPORTS" ] || [ $BRIEF = 1 ] || { note "These ports on this Mac stay closed for $LABEL:"; echo "$BADPORTS" | sed 's/^/          /'; }
  if [ $FREE = 1 ]; then out="$(cat "$d/router" 2>/dev/null)"
    if [ "${out:-000}" = 000 ]; then ok "your router cannot be reached through your VPN app either"; else fail "through your VPN app, $LABEL reaches your router"; fi; fi
  other="$(cat "$d/abroad" 2>/dev/null)"
  [ -z "$other" ] || mine "$other" || note "ipinfo.io sees $other instead. That is another server of your VPN, or your own address if your VPN app sends some websites around the VPN. Global mode in the VPN app prevents it"
  other="$(cat "$d/china" 2>/dev/null)"
  [ -z "$other" ] || mine "$other" || note "A website in China sees $other instead. If that is your own address, your VPN app sends some websites around the VPN. $SITE is not among them, but pages that $LABEL opens may be, and one could tell it that address. Global mode in the VPN app prevents it"
  rm -rf "$d"; return $bad
}

# ---------- starting, and keeping watch ----------
tree() { ps -axo pid=,ppid= | awk -v r="$1" '{ up[$1] = $2 } END { for (p in up) { q = p; n = 0; while (q > 1 && q != r && n++ < 50) q = up[q]; if (q == r) print p } }'; }
tell() {  # tell TITLE TEXT: a notification. It comes from Claude Guard, also where that one is not open, and takes the place of the last one about the same: Claude, or Claude Code
  local g="${ONLYVPN_GUARD:-${ME%/Resources/*}/MacOS/ClaudeGuard}"
  if [ -x "$g" ]; then "$g" --tell "$1" "$2" "$WHAT"; else osascript -e "display notification \"$2\" with title \"$1\""; fi >/dev/null 2>&1 </dev/null
}
TELLER=''; tells() { local before="$TELLER"; ( while [ -n "$before" ] && kill -0 "$before" 2>/dev/null; do sleep 0.1; done; tell "$@" ) & TELLER=$!; }      # the watch does not wait for it, and they come in their order
say()  { case "$WHAT" in claude|code) printf '%s\t%s\t%s\t%s\n' "$1" "$2" "${IP:-}" "${LAND:-}" > "$STATEFILE.new" && mv "$STATEFILE.new" "$STATEFILE" ;; esac; }      # for Claude Guard
look() {  # look KNOWN [1]: the questions that take a while. What SITE sees, then a line for each thing that is not as it should be
  local p l now; if ! seen; then echo none; else echo "seen $IP $LAND"
    # Claude's servers see a confirmed address: for the next SOON seconds the gate lets new connections through
    ! mine "$IP" || [ -z "$OKFILE" ] || [ ! -e "$OKFILE" ] || echo $SECONDS > "$OKFILE"; fi
  [ "${2:-0}" != 1 ] || return 0      # asked only because a connection waits at the gate: the rest waits for its regular turn
  case " $OPENED " in *" chrome "*|*" apps "*|*" docker "*) l="$(outside_leaks)"; [ -z "$l" ] || echo "why $l. $LABEL can reach programs outside the wall, so this could show your real address" ;; esac
  ! on links || { l="$(browser_leaks)"; [ -z "$l" ] || echo "why $l"; }
  [ $GROUPED = 0 ] || pf_holds || echo "note Your network can reach the servers that Claude starts, as the firewall's rule for them is gone"
  [ $ISHOME = 0 ] || mac_is_home || echo "note The time zone of your Mac has changed. Quit $LABEL and start it again, so that its extensions do not see the new one"
  # Another program that came later, and leads past the VPN
  now="$(listening)"; [ $FREE = 0 ] || { p="$(echo "$now" | grep -vxF "$1")"; [ -z "$p" ] || { l="$(bad_ports $p | grep -E "^($(echo $p | tr ' ' '|')) ")"; [ -z "$l" ] || echo "$l" | while IFS= read -r p; do
      # Only a way past the VPN is a reason to stop. One that tells something about this Mac is only mentioned
      case "$p" in *" leads out as "*) ours "${p%% *}" || echo "why Another program on port $p. Quit it, or quit $LABEL" ;; *) echo "note A new program on port $p. $LABEL goes on" ;; esac; done; }; }
  echo "known $(echo $now)"      # the ports that are open now. Asked here, so that the watch itself never has to wait for it
}
# Cowork's machine sends all through Claude itself, so through the gate. The app could also give it a connection of its own, which
# would lead around both. macOS then makes a card named vmenet. If one comes while that machine runs, the machine is ended
cards_of_machines() { ifconfig -l 2>/dev/null | tr ' ' '\n' | grep '^vmenet'; }
stray_machine() {
  local m; [ -n "$(cards_of_machines | grep -vxF "$MACHINES")" ] || return 0; m="$("$ONLYVPN_GUARD" --machines)"; [ -n "$m" ] || return 0
  kill -KILL $m 2>/dev/null; echo "Cowork's machine had a connection of its own, past your VPN, so it was ended"
}
ours() {  # ours PORT: only programs behind this wall listen there. They can go nowhere but through the gate. Or it is the gate of one that was started just now
  local o l; case "$(gates)|" in *"|$1|"*) return 0 ;; esac; o="$(lsof -nPt -iTCP:"$1" -sTCP:LISTEN 2>/dev/null)"; l="$(behind)"; [ -n "$o" ] && [ -n "$l" ] && [ -z "$(echo "$o" | grep -vxF "$l")" ]
}
behind() { [ -z "${ONLYVPN_GUARD:-}" ] || [ $FREE = 0 ] || "$ONLYVPN_GUARD" --behind $$; }      # all that runs behind this wall, also what has cut its ties to Claude
wake() {  # wake PID: it, all it has started, and the sudo above it, which stops itself when its program is stopped
  local p; p="$(ps -o ppid= -p "$1" 2>/dev/null | tr -d ' ')"; case "$(ps -o comm= -p "${p:-0}" 2>/dev/null)" in *sudo) kill -CONT "$p" 2>/dev/null ;; esac
  kill -CONT $(tree "$1") $(behind) 2>/dev/null
}
watch_vpn() {  # watch_vpn PIDFILE: freezes the app when your VPN is gone, and while it would go out by another address than your VPN's
  local pid all r="$1.look" job='' since=0 next=0 fresh=0 misses=0 paused=0 why='' q t l p i act='' lastact='' others='' poke=1 quick=0 full=0 me='' tick silent=1 spoke=0 held=0 woke=-99 told='' unsure=0 known='' last='' calm=''
  trap '[ -z "$job" ] || kill $job 2>/dev/null; rm -f "$r" "$r.new"; [ -z "${ONLYVPN_COST:-}" ] || times > "$ONLYVPN_COST"; exit 0' TERM; trap '' INT HUP; trap 'fresh=1' USR1      # USR1: the network has changed, look now
  trap 'poke=1' USR2      # USR2: no time to sleep. A connection waits at the gate, or an answer has come
  known="$(listening)"      # takes a while, and the first signal may come before it is there
  beat() { [ -z "$BEATFILE" ] || echo $SECONDS > "$BEATFILE"; }      # the gate lets nothing through once this stops coming
  while [ ! -s "$1" ]; do beat; sleep 0.2; done; pid="$(cat "$1")"; beat; say running ''; [ -z "$WATCHFILE" ] || me="$(cat "$WATCHFILE" 2>/dev/null)"
  hold() {  # hold WHY [STATE] [1]: nothing of it moves, and nothing that it sent before goes on. 1: you need not be told, as when the Mac sleeps
    kill -STOP $(tree "$pid") 2>/dev/null      # each time, as something may have been starting just then
    [ $paused = 1 ] || { paused=1; silent=1; spoke=0; last=''; held=0; why=''; [ $FREE = 0 ] || { kill -STOP $GATEPID; pkill -KILL -P $GATEPID; } 2>/dev/null; }
    [ $held -gt 2 ] || { held=$((held + 1)); kill -STOP $(behind) 2>/dev/null; }
    # You are told once why. And once more if it then turns out to be something else that does not pass by itself, as another address
    [ "$1" = "$why" ] || { say "${2:-paused}" "$1"; case "$1" in "Your VPN "*|"Your Mac "*) ;; *) silent=1; [ "${1%% now sees *}" != "$last" ] || silent=0 ;; esac; }; why="$1"
    [ $silent = 0 ] || [ -n "${3:-}" ] || { silent=0; spoke=1; last="${1%% now sees *}"; tells "$LABEL is paused" "$1."; }
  }
  lives() {  # is it still there? If it ended just now, one that it has started in its own place counts
    local i; kill -0 "$pid" 2>/dev/null && return; [ "$KIND" = app ] || return 1
    for i in $(seq 30); do beat; p="$(cat "$1" 2>/dev/null)"; [ -z "$p" ] || [ "$p" = "$pid" ] || { pid="$p"; others=''; return 0; }; sleep 0.1; done; return 1
  }
  tick=$SECONDS
  while { [ $poke = 1 ] || { sleep 1 & wait $!; }; }; poke=0; lives "$1"; do
    beat; i=$((SECONDS - tick)); tick=$SECONDS; [ -z "$TELLER" ] || kill -0 "$TELLER" 2>/dev/null || TELLER=''      # another program could get its number later
    if [ "$WHAT" = claude ] && [ -e "$CONF/stop" ]; then      # from Claude Guard: end it, also when it is frozen
      rm -f "$CONF/stop"; say stopping ''; all="$(tree "$pid")"; echo $all > "$1.all"; wake "$pid"; kill -TERM "$pid" 2>/dev/null
      for i in $(seq 30); do kill -0 "$pid" 2>/dev/null || break; sleep 0.2; done; kill -KILL $all 2>/dev/null; continue; fi
    # The Mac goes to sleep: Claude Guard says so just before, and again once it is really awake. Between the two nothing of Claude
    # moves, also when macOS wakes up for a moment now and then. Without Claude Guard: a gap in time, after which nothing that was
    # known before counts, also when the clock was set
    if kept freeze && [ -s "$CONF/asleep" ] && kill -0 "$(cat "$CONF/asleep")" 2>/dev/null; then hold "Your Mac is asleep" paused 1; woke=$SECONDS; misses=1; fresh=1; [ -z "$job" ] || kill $job 2>/dev/null; job=''; rm -f "$r"; continue; fi
    if [ $i -gt 10 ] || [ $i -lt 0 ]; then woke=$SECONDS; misses=1; fresh=1; since=$SECONDS; ! kept freeze || hold "Your Mac was asleep, so your VPN is looked at again" paused 1; fi
    if [ "$WHAT" = claude ]; then      # a second one, started without the wall
      p="$(pgrep -f "^$APP/Contents/MacOS/")"      # only when these are not the same as a second ago is it asked which of them are ours
      [ "$p" = "$others" ] || { others="$p"; p="$(echo "$p" | grep -vxF "$(tree "$pid"; behind)")"; [ -z "$p" ] || { others=''; kill $p 2>/dev/null; tells "Claude was started without protection" "That one was closed. Start Claude from Claude Guard."; }; }; fi
    if [ "$WHAT" = claude ] && [ -n "${ONLYVPN_GUARD:-}" ] && on cowork; then p="$(stray_machine)"; [ -z "$p" ] || tells "$LABEL" "$p."; fi
    q=''; calm="$([ $((SECONDS - woke)) -gt 20 ] || echo 1)"      # just awake: that the VPN comes back takes a moment, and nobody has to be told
    if [ $HADTUN = 1 ]; then t="$(tunnel)"
      if [ -z "$t" ]; then q="Your VPN is not connected"; elif [ "$t" != "$TUN" ]; then TUN="$t"; echo "$t" > "$TUNFILE.new" && mv "$TUNFILE.new" "$TUNFILE"; fresh=1; misses=1; ! kept freeze || hold "Your VPN has changed, so it is looked at again" paused $calm; fi
    elif ! nc -z -w 1 127.0.0.1 "$PORT" >/dev/null 2>&1; then q="Your VPN app does not answer"; fi
    if [ -n "$q" ] && kept freeze; then hold "$q" paused $calm; misses=1; fresh=1; [ -z "$job" ] || kill $job 2>/dev/null; job=''; rm -f "$r"; continue; fi
    if [ $fresh = 1 ] || { [ -n "$job" ] && [ $((SECONDS - since)) -gt 60 ]; }; then [ -z "$job" ] || kill $job 2>/dev/null; job=''; rm -f "$r"; next=0; fresh=0; fi
    if [ -z "$job" ]; then quick=0; act=''; [ -z "$ACTFILE" ] || IFS= read -r act < "$ACTFILE"
      # At the gate a connection waits, as what Claude's servers see was last asked more than SOON seconds ago: asked now, not only every EVERY seconds
      if [ $SECONDS -lt $next ]; then [ $paused = 0 ] && [ $misses = 0 ] && kept freeze && [ "$act" != "$lastact" ] && [ $((SECONDS - since)) -ge $((SOON - 1)) ] || continue; quick=1; full=$next; fi
      since=$SECONDS; lastact="$act"; ( trap - USR1 USR2 TERM; look "$known" $quick > "$r.new" 2>/dev/null; mv "$r.new" "$r"; [ -z "$me" ] || kill -USR2 "$me" 2>/dev/null ) & job=$!; continue; fi
    [ -e "$r" ] || continue
    l="$(cat "$r")"; rm -f "$r"; job=''; next=$((SECONDS + 3)); t="$(echo "$l" | sed -n 's/^why //p' | head -1)"; q=''
    p="$(echo "$l" | sed -n 's/^note //p' | head -1)"
    case "$l" in
      seen*) misses=0; IP="$(echo "$l" | awk '{print $2; exit}')"; LAND="$(echo "$l" | awk '{print $3; exit}')"
        mine "$IP" || ! kept freeze || q=new ;;
      *) misses=$((misses + 1)); ! kept freeze || [ $misses -lt 2 ] || t="Your VPN does not answer" ;;
    esac
    case "$t" in *"could not be told"*) unsure=$((unsure + 1)) ;; *) unsure=0 ;; esac      # it stops at once, but you are only told if the next look, seconds later, says the same
    if [ "$q" = new ]; then hold "$SITE now sees $IP ($LAND). If that is your VPN too, $([ -n "${ONLYVPN_GUARD:-}" ] && echo "confirm it in Claude Guard" || echo "run in Terminal: bash onlyvpn.sh vpn")" new
    elif [ -n "$t" ]; then hold "$t" paused $([ $unsure != 1 ] || echo 1; [ "$t" != "Your VPN does not answer" ] || echo $calm)
    elif [ $misses -gt 0 ] && kept freeze; then :      # asked once more before anything happens
    elif [ $quick = 1 ]; then next=$full; say running ''      # only the address was asked. All else at its regular time
    else next=$((SECONDS + EVERY)); known="$(echo "$l" | sed -n 's/^known //p' | tr ' ' '\n')"
      if [ $paused = 1 ]; then kill -CONT $GATEPID 2>/dev/null; wake "$pid"; paused=0; why=''; [ $spoke = 0 ] || tells "$LABEL goes on" "All is well again."; fi; say running ''; fi
    [ $paused = 1 ] || [ -z "$p" ] || [ "$p" = "$told" ] || { told="$p"; tells "$LABEL" "$p."; }      # not in place of the message why it is frozen
  done
  [ -z "${ONLYVPN_COST:-}" ] || times > "$ONLYVPN_COST"      # for tests: how much processor time all of this took
}
anew() {  # anew PIDFILE: Claude has ended. If it is starting itself anew, as after a change in its settings, that one is watched from now on
  local i p; [ "$KIND" = app ] && [ -n "${ONLYVPN_GUARD:-}" ] && [ ! -e "$1.all" ] || return 1
  for i in $(seq 100); do p="$(pgrep -f "^$APP/Contents/MacOS/" | grep -xF "$(behind)" | while read -r p; do ps -o args= -p "$p" | grep -q -- '--type=' || echo "$p"; done | head -1)"
    [ -z "$p" ] || { echo "$p" > "$1.new" && mv "$1.new" "$1"; return 0; }
    pgrep -f "^$APP/.*--type=relauncher" >/dev/null || [ $i -lt 4 ] || return 1; sleep 0.1; done; return 1
}
start() {  # start COMMAND...
  local pidfile w rc; pidfile="$(mktemp "$CONF/run.XXXXXX")" || die "Could not write to $CONF"
  [ "$WHAT" != claude ] || rm -f "$CONF/stop" "$CONF/left"
  # From here on the gate wants to hear from the watch every few seconds, and wants a fresh look before anything new goes out
  [ -z "$BEATFILE" ] || { echo 0 > "$BEATFILE"; ! kept freeze || { echo 0 > "$OKFILE"; touch -t 200001010000 "$OKFILE"; }; }
  watch_vpn "$pidfile" </dev/null >/dev/null 2>&1 7>&- & w=$!; [ -z "$WATCHFILE" ] || echo $w > "$WATCHFILE"; [ "$WHAT" != claude ] || echo $w > "$CONF/watch"
  trap : INT HUP TERM                            # these are for the app; the watch goes on until it has ended
  walled /bin/sh -c 'echo $$ >&9; exec 9>&-; exec "$@"' - "$@" 9>"$pidfile" 8>&-; rc=$?
  while anew "$pidfile"; do while kill -0 "$(cat "$pidfile")" 2>/dev/null; do sleep 0.5; done; rc=0; done
  # Stopped in Claude Guard: everything of Claude ends, also in the background, in a Terminal, and what was started without the
  # wall. "left" has what is still there. Quit in Claude itself: all that this start of it has left behind
  if [ "$WHAT" = claude ] && [ -n "${ONLYVPN_GUARD:-}" ]; then
    if [ -e "$pidfile.all" ]; then "$ONLYVPN_GUARD" --end all > "$CONF/left" 2>/dev/null; else "$ONLYVPN_GUARD" --end $$ >/dev/null 2>&1; fi
  elif [ -s "$pidfile.all" ]; then sleep 1; kill -KILL $(cat "$pidfile.all") 2>/dev/null; fi
  kill $w 2>/dev/null; wait $w 2>/dev/null; rm -f "$pidfile" "$pidfile.all"; [ -z "$BEATFILE" ] || rm -f "$BEATFILE" "$OKFILE"; [ "$WHAT" != claude ] || rm -f "$CONF/watch" "$CONF/state"; return $rc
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
    FLAGS="--no-sandbox --proxy-server=http://127.0.0.1:$DOOR --force-webrtc-ip-handling-policy=disable_non_proxied_udp"
  else
    FLAGS=''; NETINFO=1
    scutil --proxy | awk -v p="$PORT" '/HTTPSEnable/{e = $3} /HTTPSProxy/{h = $3} /HTTPSPort/{o = $3} END { exit !(e == 1 && h ~ /^(127\.0\.0\.1|localhost)$/ && o == p) }' ||
      die "$LABEL has no proxy setting of its own and uses the one of macOS. Turn on \"system proxy\" in your VPN app, with port $PORT, then try again."
  fi
}

# ---------- for Claude Guard, which has a window instead of questions ----------
who() {  # known, new or own, then the address and country that SITE sees. own: this Mac has it without the VPN too
  local c old; find_port; old="$PORT"
  seen || { rm -f "$CONF/port"; ( find_port >/dev/null 2>&1 ); [ -s "$CONF/port" ] || echo "$old" > "$CONF/port"; find_port; seen; } || die "$SITE does not answer through your VPN app. Is your VPN connected?"
  if mine "$IP"; then echo "known $IP $LAND"; return; fi
  for c in $(real_card); do [ "$(curl -s -m 4 --noproxy '*' --interface "$c" https://1.1.1.1/cdn-cgi/trace 2>/dev/null | sed -n 's/^ip=//p')" != "$IP" ] || { echo "own $IP $LAND"; return; }; done
  echo "new $IP $LAND"
}

[ "$(uname -s)" = Darwin ] || die "This is for macOS."
mkdir -p "$CONF" && chmod 700 "$CONF" || die "Could not write to $CONF"
LOG="$HOME/Library/Logs/onlyvpn.log"      # not in the hidden folder: a program that may not look at its own output stops at once
HOMEDIR="$(cd "$HOME" && pwd -P)"; HELP="$HOMEDIR/Library/Caches/onlyvpn"; LINKSPID=''; LINKSMINE=0; LOCAL=''; NETINFO=0; MACID=1; ONLY=0; FREE=1; GROUPED=0; HADTUN=0; TUN=''; OPENED=''; EXITS=''; BADPORTS=''; SITE=claude.ai; FLAGS=''; BIN=''; QUIET=0; OWNOUT=0; MACHINES=''; protections
if [ "${1:-}" = -l ]; then
  LOCAL="$(echo "${2:-}" | tr ',' ' ')"; [ -n "$LOCAL" ] || die "-l needs ports, as in -l 3000,5173"; for p in $LOCAL; do is_port "$p" || die "$p is not a port."; done; shift 2
fi
[ "${1:-}" != check ] || { ONLY=1; shift; set -- "${1:-code}"; }
WHAT="${1:-help}"; [ $# = 0 ] || shift
case "$WHAT" in
  claude)  KIND=app; LABEL=Claude ;;
  code)    KIND=cli; LABEL="Claude Code" ;;
  run)     KIND=cli; LABEL="${1:-}"; [ -n "$LABEL" ] || die "Which command?" ;;
  codex)   KIND=cli; LABEL=Codex; SITE=chatgpt.com; NETINFO=1; MACID=0; FREE=0 ;;
  chatgpt) KIND=app; LABEL=ChatGPT; SITE=chatgpt.com; NETINFO=1; MACID=0; FREE=0 ;;
  claudecheck) KIND=app; LABEL="Claude Check" ;;
  guardcheck) KIND=cli; LABEL=Claude; WHAT=claudecheck; QUIET=1; [ -x "${ONLYVPN_GUARD:-}" ] || die "This is for Claude Guard." ;;
  who) who; exit ;;
  trust) is_ip "${1:-}" || die "Which address?"; mine "$1" || echo "$1" >> "$CONF/addresses"; exit ;;
  protect) protect "$@"; exit ;;
  protected) echo $PROTECT; exit ;;
  condition) outside_reasons; exit 0 ;;
  ready) guarded && sudo -n -l 2>/dev/null | grep -q '!pam_session' && echo servers; terminal_mend; terminal_set && grep -q '^# onlyvpn: ' "$HOME/.ssh/config" 2>/dev/null && echo terminal; exit ;;
  terminal) terminal "${1:-}"; exit ;;
  switches) switches; exit ;;
  allow) allow "${1:-}"; exit ;;
  forbid) forbid "${1:-}"; exit ;;
  guard-setup) guard_setup "${1:-}"; exit ;;
  servers) [ "${1:-}" != off ] || { guard_off; exit; }; rm -f "$CONF/no-servers"; OPENED=''; servers_ready; on fenced && echo "Your network cannot reach the servers that Claude starts on this Mac."; exit ;;
  update) KIND=app; LABEL=Claude; at_home; update "${1:-}"; exit ;;
  port) is_port "${1:-}" || die "Which port? For example: bash \"$0\" port 7890"; echo "$1" > "$CONF/port"; echo "Remembered."; exit ;;
  vpn) find_port; for SITE in claude.ai chatgpt.com; do if seen; then confirm; echo "$SITE sees $IP ($LAND), your VPN."; else echo "$SITE does not answer through port $PORT."; fi; done; exit ;;
  *) sed -n '2,21p' "$ME" | sed 's/^# \{0,1\}//'; exit ;;
esac
protections; ! kept serial || MACID=0; [ $FREE = 0 ] || at_home; [ "$WHAT" != code ] || [ $ONLY = 1 ] || BRIEF=1
[ "$KIND" != cli ] || [ $ONLY = 1 ] || [ $QUIET = 1 ] || [ -t 1 ] || { exec 7>&1 1>&2; OWNOUT=1; }      # another program reads what this one writes: only its own words go there

find_port; if [ $FREE = 1 ]; then open_gate; else DOOR="$PORT"; fi
case "$WHAT" in
  claude) find_app Claude ;; claudecheck) if [ $QUIET = 1 ]; then BIN="${ONLYVPN_GUARD%/MacOS/*}/Helpers/Check.app/Contents/MacOS/ClaudeGuard"; [ -x "$BIN" ] || BIN="$ONLYVPN_GUARD"; else find_app "Claude Check"; fi ;; chatgpt) find_app ChatGPT Codex ;;
  code) BIN="$(real_claude)"; [ -n "$BIN" ] || BIN="$(ls "$HOME/.local/bin/claude" "$HOME/.claude/local/claude" 2>/dev/null | head -1)"; [ -n "$BIN" ] || die "Claude Code is not installed." ;;
  run) BIN="$(command -v "$1")" || die "There is no $1."; shift ;;
  codex) BIN="$(command -v codex)" || die "Codex is not installed."
    case "$HOMEDIR/" in "$(pwd -P)/"*) die "Go to the folder of your project first. Codex may change everything in the folder it is started in." ;; esac
    FLAGS="--sandbox danger-full-access --ask-for-approval untrusted" ;;
esac
confirm; ID="$(identity 2>/dev/null)"; 
if [ $FREE = 1 ]; then
  all_listening | grep -qx "$PORT" || die "Not started: macOS does not say which ports are open on this Mac, so a program that leads past your VPN could go unnoticed."
  what_is_open; servers_ready; BADPORTS="$(bad_ports $(listening))"; EXITS="$(echo "$BADPORTS" | sed 's/ .*//')"; [ $ONLY = 1 ] || [ $QUIET = 1 ] || links_ready; MACHINES="$(cards_of_machines)"; fi
WALL="$(profile)"
check || die "Not started, because the wall does not hold."
[ $ONLY = 0 ] || exit 0
[ $QUIET = 0 ] || { walled "$BIN" --own "$BIN" --data $SHOWN; exit; }

if [ "$KIND" = app ]; then
  # Handed to one that is already open, it would run without the wall
  ! pgrep -f "$APP/Contents/MacOS/" >/dev/null || die "$LABEL is already open, without the wall. Quit it with Cmd-Q, then try again."
  echo "Starting $LABEL. Leave this window open; closing it closes $LABEL."
  # Claude Guard lets Claude have its own permissions, such as for the microphone, and not those of what started it
  SECONDS=0; start ${ONLYVPN_GUARD:+"$ONLYVPN_GUARD" --own} "$BIN" $FLAGS $SHOWN "$@" </dev/null >"$LOG" 2>&1; rc=$?
  [ $SECONDS -ge 15 ] || { tail -15 "$LOG"; die "$LABEL ended right away (code $rc), so it may not get along with the wall. The lines above say more."; }
elif [ $OWNOUT = 1 ]; then start "$BIN" $FLAGS "$@" >&7 7>&-
else start "$BIN" $FLAGS "$@"; fi
