#!/bin/bash
# Can a program outside the wall go around the VPN? The engine decides that from what sites say they see. Here each case is played
# to it with stand-ins for curl, nc, ifconfig and networksetup, so this needs no VPN and runs on any Mac
cd "$(dirname "$0")/../.."; bad=0; T="$(mktemp -d)"; mkdir -p "$T/bin" "$T/home/.config/onlyvpn"; W="$PWD/onlyvpn.sh"
vpn=203.0.113.7; real=198.51.100.50; other=203.0.113.99; site=160.79.104.10; echo $vpn > "$T/home/.config/onlyvpn/addresses"; echo 1082 > "$T/home/.config/onlyvpn/port"
cat > "$T/bin/curl" <<'END'
#!/bin/bash
how=direct; to=''; url=''
while [ $# -gt 0 ]; do case "$1" in
  --interface) how=tied; shift ;; -x) how=port; shift ;; --connect-to) to="${2#*:443:}"; to="${to%:443}"; shift ;;
  -m|--connect-timeout|--noproxy|-H) shift ;; http*) url="$1" ;; esac; shift; done
case "$url" in
  *dns-query*|*resolve*) [ $how = port ] && [ -s "$CASE/site" ] && echo "{\"Status\":0,\"Answer\":[{\"name\":\"claude.ai\",\"type\":1,\"TTL\":60,\"data\":\"$(cat "$CASE/site")\"}]}" ;;
  */cdn-cgi/trace) [ -s "$CASE/$how.$to" ] && printf 'fl=1\nip=%s\nloc=US\n' "$(cat "$CASE/$how.$to")" ;;
esac; exit 0
END
cat > "$T/bin/nc" <<'END'
#!/bin/bash
[ -e "$CASE/opens" ]
END
cat > "$T/bin/networksetup" <<'END'
#!/bin/bash
case "$1" in
  -listallhardwareports) printf 'Hardware Port: Wi-Fi\nDevice: en0\nEthernet Address: 00:00:00:00:00:00\n' ;;
  -listnetworkserviceorder) printf '(1) Wi-Fi\n(Hardware Port: Wi-Fi, Device: en0)\n' ;;
  -getinfo) [ -e "$CASE/six" ] && echo 'IPv6: Automatic' || echo 'IPv6: Off' ;;
esac
END
cat > "$T/bin/ifconfig" <<'END'
#!/bin/bash
printf 'en0: flags=8863<UP>\n\tinet 192.168.1.20 netmask 0xffffff00\n'; [ $# = 0 ] || exit 0
[ ! -e "$CASE/public6" ] || printf '\tinet6 2001:db8:1::5 prefixlen 64\n'; printf 'utun4: flags=8051<UP>\n\tinet 198.18.0.1 --> 198.18.0.1\n\tinet6 2001:db8:9::1 prefixlen 64\n'
END
[ "$(uname -s)" = Darwin ] || printf '#!/bin/bash\necho Darwin\n' > "$T/bin/uname"; chmod +x "$T/bin/"*
# try NAME EXPECTED FILE=VALUE...: the files are what each way gives in this case
try() {
  local name="$1" want="$2" got f; shift 2; export CASE="$T/case"; rm -rf "$CASE"; mkdir "$CASE"
  for f in "$@"; do echo "${f#*=}" > "$CASE/${f%%=*}"; done
  got="$(HOME="$T/home" PATH="$T/bin:$PATH" bash "$W" condition 2>&1 | cut -f1 | paste -sd'|' -)"
  if [ "$got" = "$want" ]; then echo "ok    $name: ${got:-nothing in the way}"; else echo "FAIL  $name: \"$got\", not \"$want\""; bad=1; fi
}
around='a program can go around your VPN over Wi-Fi'
try "Enforce Routes off" "$around" site=$site tied.$site=$real port.$site=$vpn tied.1.1.1.1=$real port.1.1.1.1=$vpn opens=1
try "Enforce Routes on: it connects, but through the VPN" '' site=$site tied.$site=$vpn port.$site=$vpn tied.1.1.1.1=$vpn port.1.1.1.1=$vpn opens=1
try "on, and the VPN has a second server for some sites" '' site=$site tied.$site=$vpn port.$site=$vpn tied.1.1.1.1=$other port.1.1.1.1=$other opens=1
try "on, and all goes out by a server not confirmed yet" '' site=$site tied.$site=$other port.$site=$other tied.1.1.1.1=$other port.1.1.1.1=$other opens=1
try "nothing gets out that way at all" '' site=$site port.$site=$vpn port.1.1.1.1=$vpn
try "it connects, but no site says what it sees" 'it could not be told whether a program can go around your VPN over Wi-Fi' site=$site port.$site=$vpn opens=1
try "one site goes through the VPN, another around it" "$around" site=$site tied.$site=$vpn port.$site=$vpn tied.1.1.1.1=$real port.1.1.1.1=$vpn opens=1
try "off, and the VPN app does not answer" "$around" tied.1.1.1.1=$real opens=1
try "off, and where Claude is could not be looked up" "$around" tied.1.1.1.1=$real port.1.1.1.1=$vpn opens=1
try "on, and where Claude is could not be looked up" '' tied.1.1.1.1=$vpn port.1.1.1.1=$vpn opens=1
try "IPv6 is on" 'IPv6 is on for Wi-Fi' six=1 site=$site tied.$site=$vpn port.$site=$vpn tied.1.1.1.1=$vpn
try "IPv6 is on, and Enforce Routes off" "IPv6 is on for Wi-Fi|$around" six=1 site=$site tied.$site=$real port.$site=$vpn
try "a public IPv6 address, though it is switched off" 'this Mac has a public IPv6 address' public6=1 site=$site tied.$site=$vpn
export CASE="$T/case"; rm -rf "$CASE"; mkdir "$CASE"; echo 1 > "$CASE/six"; echo $site > "$CASE/site"; echo $real > "$CASE/tied.$site"; echo $vpn > "$CASE/port.$site"
HOME="$T/home" PATH="$T/bin:$PATH" bash "$W" condition | grep -q "$(printf '\tnetworksetup -setv6off "Wi-Fi"$')" && echo "ok    the command to switch IPv6 off comes with it" || { echo "FAIL  no command"; bad=1; }
[ "$(HOME="$T/home" PATH="$T/bin:$PATH" bash "$W" switches | tail -1)" = "The last three only count while IPv6 is off and no program can go around your VPN, which Enforce Routes sees to. Now: IPv6 is on for Wi-Fi; a program can go around your VPN over Wi-Fi." ] && echo "ok    in one line for Terminal" || { echo "FAIL  the line for Terminal: $(HOME="$T/home" PATH="$T/bin:$PATH" bash "$W" switches | tail -1)"; bad=1; }
rm -rf "$T"; exit $bad
