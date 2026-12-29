#!/bin/bash
# Makes a test Mac leak like an ordinary one at home, with a stand-in for the VPN app at port 1082. leaky.sh, or leaky.sh tight:
# as with IPv6 off and Enforce Routes on. For throwaway Macs only
en=$(route -n get default | awk '/interface:/{print $2}'); svc="$(networksetup -listnetworkserviceorder | awk -v d="Device: $en)" '/^\([0-9*]+\) /{n = $0; sub(/^\([0-9*]+\) /, "", n)} index($0, d) {print n; exit}')"
if [ "$1" = tight ]; then
  sudo ifconfig $en inet6 2001:db8:77:88::1234 -alias; sudo networksetup -setv6off "$svc"
  printf 'block drop out quick on %s proto tcp from any to { 1.1.1.1 9.9.9.9 223.5.5.5 } port 443\n' $en | sudo pfctl -a com.apple/enforce -f - 2>&1 | grep -v ALTQ | grep -i error; sudo pfctl -E > /dev/null 2>&1; exit; fi
sudo pfctl -a com.apple/enforce -F rules > /dev/null 2>&1
sudo ifconfig $en inet6 2001:db8:77:88::1234 prefixlen 64 alias; sudo route -n add -inet6 default fe80::a2b3:c4ff:fed5:e6f7%$en
[ ! -d "/Applications/Claude Guard.app" ] || /System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -f "/Applications/Claude Guard.app"      # as Finder does when you drag it there
sudo sed -i '' "/$(hostname -s)/d" /etc/hosts      # an ordinary Mac does not have its own address in there
cd ~; for f in .zsh_history .bash_history .zshrc .netrc .npmrc Library/Preferences/MobileMeAccounts.plist Library/Preferences/com.apple.LaunchServices.QuarantineEventsV2; do touch $f; done
mkdir -p .ssh .aws .gnupg .kube .config/gcloud .config/gh .docker .zsh_sessions Documents Library/LaunchAgents Library/Cookies "Library/Application Support/"{Google,"Microsoft Edge",BraveSoftware,Arc,Vivaldi,Firefox,MobileSync}; touch .config/gh/hosts.yml; [ -s .docker/config.json ] || echo '{}' > .docker/config.json; cd - > /dev/null
echo "wifi card says 2001:db8:77:88::1234" | sudo tee /private/var/log/made-up.log > /dev/null
# a page of the "router", and AirPlay, which tells the hardware address
mkdir -p /tmp/router; echo '<title>My router, Wi-Fi Example Home</title>' > /tmp/router/index.html; (cd /tmp/router; python3 -m http.server 8081 --bind 127.0.0.1 > /dev/null 2>&1 &)
mkdir -p /tmp/airplay; echo '<key>deviceID</key><string>'"$(ifconfig $en | awk '/ether/{print toupper($2)}')"'</string>' > /tmp/airplay/info; nc -z 127.0.0.1 7000 || (cd /tmp/airplay; python3 -m http.server 7000 --bind 127.0.0.1 > /dev/null 2>&1 &)
(python3 "$(dirname "$0")/proxy.py" 1082 /tmp/hosts > /dev/null 2>&1 &); (python3 "$(dirname "$0")/proxy.py" 1099 /tmp/hosts2 > /dev/null 2>&1 &); sleep 1; mkdir -p ~/.config/onlyvpn; echo 1082 > ~/.config/onlyvpn/port
# The addresses of GitHub's Macs change, also from one minute to the next. So before each step, the present ones and their neighbours are confirmed
printf 'for i in 1 2 3 4 5 6; do curl -s -m 5 --noproxy "" -x http://127.0.0.1:1082 https://claude.ai/cdn-cgi/trace | sed -n "s/^ip=//p" | cut -d. -f1-3; done | sort -u | while read -r n; do grep -q "^$n[.]7$" ~/.config/onlyvpn/addresses 2>/dev/null || for k in $(seq 0 255); do echo "$n.$k"; done; done >> ~/.config/onlyvpn/addresses\n' > /tmp/confirm
for i in $(seq 12); do bash /tmp/confirm; [ -s ~/.config/onlyvpn/addresses ] && exit; sleep 5; done; echo "claude.ai did not answer through the stand-in for a minute" >&2; exit 1
