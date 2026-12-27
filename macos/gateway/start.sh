#!/bin/sh
# GoldCage gateway. Owns the network namespace that the desktop shares.
#
#   desktop ──► tun0 ──► sing-box ──► your proxy          (every program, no opt-in needed)
#   native commands on the Mac ──► :7899 ──► sing-box ──► your proxy
#
# The firewall goes up before anything else and stays up if sing-box dies, so there is no moment,
# at boot or after a crash, when traffic can leave by another route.
#
# There is a lock on top (see gate): until the safety check on your Mac has passed, nothing leaves by the proxy either.
# Only this container has NET_ADMIN. Nothing in the desktop, root included, can change these rules.
set -eu

PROXY_HOST="${PROXY_HOST:-host.docker.internal}"
PROXY_PORT="${PROXY_PORT:?set PROXY_PORT}"
PROXY_TYPE="${PROXY_TYPE:-socks}"
HOST_PORTS="${HOST_PORTS:-}"          # ports on the Mac the desktop may reach directly, e.g. "11434"
DNS_SERVER="${DNS_SERVER:-1.1.1.1}"   # asked over HTTPS, through the proxy
MARK=0x6c                             # tags sing-box's own packets; setting a mark needs NET_ADMIN

die() { echo "[gateway] $*" >&2; exit 1; }
is_ip4() { echo "$1" | grep -Eq '^([0-9]{1,3}\.){3}[0-9]{1,3}$'; }
is_port() { case "$1" in ''|*[!0-9]*) return 1 ;; esac; [ "$1" -ge 1 ] && [ "$1" -le 65535 ]; }

host_ip="$(awk '$2 == "host.docker.internal" && $1 ~ /^[0-9.]+$/ { print $1; exit }' /etc/hosts)"
case "$PROXY_HOST" in
  host.docker.internal|localhost|127.0.0.1) proxy_ip="$host_ip" ;;
  *) proxy_ip="$PROXY_HOST" ;;
esac
is_ip4 "$proxy_ip" || die "PROXY_HOST must be an IPv4 address or host.docker.internal (got '$PROXY_HOST')"
is_port "$PROXY_PORT" || die "PROXY_PORT is not a port: $PROXY_PORT"
is_ip4 "$DNS_SERVER" || die "DNS_SERVER must be an IPv4 address: $DNS_SERVER"
case "$PROXY_TYPE" in
  socks) proxy_extra=', "version": "5"' ;;
  http)  proxy_extra='' ;;
  *) die "PROXY_TYPE must be socks or http" ;;
esac

host_rule='' ; host_route='' ; host_out=''
if [ -n "$HOST_PORTS" ]; then
  ports=''
  for p in $(echo "$HOST_PORTS" | tr ',' ' '); do
    is_port "$p" || die "HOST_PORTS has something that is not a port: $p"
    ports="${ports:+$ports, }$p"
  done
  is_ip4 "$host_ip" || die "cannot find your computer's address"
  host_rule="meta mark $MARK ip daddr $host_ip tcp dport { $ports } accept comment \"sing-box to the Mac ports you opened\""
  host_route="{ \"network\": \"tcp\", \"ip_cidr\": [ \"$host_ip/32\" ], \"port\": [ $ports ], \"outbound\": \"mac\" },"
  host_out=", { \"type\": \"direct\", \"tag\": \"mac\", \"routing_mark\": $((MARK)) }"
fi

# ---- 1. Firewall ----
nft -f - <<RULES || die "could not load the firewall; refusing to start without it"
table inet cage
delete table inet cage
table inet cage {
  set open { type inet_proto; flags timeout; comment "the lock: empty is closed"; }
  chain out {
    type filter hook output priority filter; policy drop;
    oifname "tun0" meta l4proto @open accept
    oifname "tun0" reject
    oifname "lo" tcp dport 7899 meta l4proto != @open reject
    ip daddr 127.0.0.11 reject comment "Docker's resolver would ask the Mac's DNS"
    oifname "lo" accept
    ct direction reply ct state established accept comment "answers to the Mac's window and native commands"
    meta mark $MARK ip daddr $proxy_ip accept comment "sing-box to your proxy"
    $host_rule
    counter reject with icmpx admin-prohibited
  }
  chain in {
    type filter hook input priority filter; policy drop;
    iifname != "lo" tcp dport 7899 meta l4proto != @open reject
    iifname { "lo", "tun0" } accept
    ct state established,related accept
    tcp dport { 3000, 7899 } accept
  }
  chain through { type filter hook forward priority filter; policy drop; }
}
RULES
echo "[gateway] firewall up: only $proxy_ip:$PROXY_PORT is reachable${HOST_PORTS:+, plus your computer's ports $HOST_PORTS}"

# The desktop shares this file. Lookups are answered inside the tunnel, whatever address is written here.
printf 'nameserver %s\n' "$DNS_SERVER" > /etc/resolv.conf

# ---- 2. sing-box ----
umask 077
mkdir -p /run/gate; : > /run/gate/approved; echo 'closed check|||Waiting for the safety check' > /run/gate/state
# A door past the lock for the check itself. Its password never leaves this container, except to `claudecage` on your Mac
[ -s /run/check-door ] || od -An -N16 -tx1 /dev/urandom | tr -d ' \n' > /run/check-door
out="{ \"type\": \"$PROXY_TYPE\", \"tag\": \"proxy\", \"server\": \"$proxy_ip\", \"server_port\": $PROXY_PORT, \"routing_mark\": $((MARK))$proxy_extra }"
dns="\"servers\": [ { \"tag\": \"doh\", \"type\": \"https\", \"server\": \"$DNS_SERVER\", \"detour\": \"proxy\" } ], \"final\": \"doh\", \"strategy\": \"ipv4_only\""
echo "{ \"log\": { \"level\": \"error\" }, \"outbounds\": [ { \"type\": \"socks\", \"server\": \"127.0.0.1\", \"server_port\": 7898, \"username\": \"check\", \"password\": \"$(cat /run/check-door)\" } ] }" > /run/probe.json
cat > /run/sing-box.json <<JSON
{
  "log": { "level": "warn", "timestamp": true },
  "dns": {
    $dns,
    "optimistic": { "enabled": true, "timeout": "1h" }
  },
  "inbounds": [
    { "type": "tun", "tag": "tun", "interface_name": "tun0", "address": [ "198.18.0.1/30" ], "mtu": ${TUN_MTU:-65535},
      "auto_route": true, "strict_route": true, "stack": "${TUN_STACK:-system}" },
    { "type": "mixed", "tag": "native", "listen": "0.0.0.0", "listen_port": 7899 },
    { "type": "mixed", "tag": "check", "listen": "127.0.0.1", "listen_port": 7898, "users": [ { "username": "check", "password": "$(cat /run/check-door)" } ] }
  ],
  "outbounds": [
    $out$host_out
  ],
  "route": {
    "auto_detect_interface": true,
    "default_domain_resolver": "doh",
    "rules": [
      { "port": 53, "action": "hijack-dns" },
      $host_route
      { "inbound": "check", "action": "resolve" },
      { "ip_is_private": true, "action": "reject" },
      { "network": "udp", "action": "reject" }
    ],
    "final": "proxy"
  }
}
JSON
sing-box check -c /run/sing-box.json || die "sing-box rejected its configuration"

# Restart sing-box in place. If this container exited instead, the desktop would be left holding a dead network.
( while :; do gate watch; sleep 1; done ) &
trap 'kill "$child" 2>/dev/null; exit 0' TERM INT
while :; do
  sing-box run -c /run/sing-box.json &
  child=$!
  wait "$child" || true
  echo "[gateway] sing-box stopped; restarting (nothing can leave until it is back)" >&2
  sleep 1
done
