#!/bin/bash
# Experiments on a test Mac: which part of the wall stops a program from starting, and what each rule really closes
export LC_ALL=C; cd "$(dirname "$0")/../.."; C=/Applications/Claude.app/Contents/MacOS/Claude; en=$(route -n get default | awk '/interface:/{print $2}'); me=$(ipconfig getifaddr $en)
say() { printf '\n=== %s\n' "$*"; }
box() { sandbox-exec -f "$1" -D HOME="$HOME" -D FOLDER="$PWD" -D SELF="$PWD/onlyvpn.sh" "${@:2}"; }
printf '#!/bin/bash\n[ "$1" = -p ] && printf "%%s" "$2" > /tmp/wall.sb; echo works\n' > /tmp/dump; chmod +x /tmp/dump; SANDBOX_EXEC=/tmp/dump bash onlyvpn.sh check claude >/dev/null 2>&1; wc /tmp/wall.sb; printf '(version 1)\n(allow default)\n' > /tmp/open.sb; sw_vers

say "names that this macOS knows"
for op in necp-client-open socket-ioctl socket-option-get process-info-pidfdinfo syscall-unix syscall-mach lsopen job-creation system-socket network-bind; do printf "(version 1)(if (defined? '$op) (allow default) (deny default))" > /tmp/d.sb; sandbox-exec -f /tmp/d.sb /usr/bin/true 2>/dev/null && echo "$op known" || echo "$op unknown"; done
plutil -p /System/Library/LaunchDaemons/com.apple.locationd.plist | grep -o '"com.apple[^"]*"' | tr '\n' ' '

say "node"
for p in open wall; do echo "$p: $(box /tmp/$p.sb $(which node) -e 'console.log("runs", process.version)' 2>&1 | head -4)"; done

say "the Claude app"
try() { : > /tmp/c.log; (box "$1" $C --no-sandbox --proxy-server=http://127.0.0.1:1082 </dev/null 2>&1 | cat > /tmp/c.log) & sleep "${2:-6}"; if pgrep -f "$C" >/dev/null; then echo runs; else echo "ended: $(grep -m3 -vE '^ *[0-9]+: 0x|^$|stack trace' /tmp/c.log | cut -c1-160 | tr '\n' '|') $(grep -m4 -oE '^ *[0-9]+: 0x[0-9a-f]+ [^ (]*' /tmp/c.log | awk '{print $3}' | tr '\n' ' ')"; fi; pkill -9 -f "/Applications/Claude.app"; sleep 1; }
echo "no wall: $( ($C --no-sandbox </dev/null >/tmp/c.log 2>&1 &) ; sleep 6; pgrep -f "$C" >/dev/null && echo runs || head -5 /tmp/c.log; pkill -9 -f /Applications/Claude.app)"
echo "empty wall: $(try /tmp/open.sb)"; full=$(try /tmp/wall.sb); echo "whole wall: $full"
case "$full" in runs) ;; *) python3 - <<'P'
import re
s=open('/tmp/wall.sb').read(); out=[]; depth=0; cur=''; q=c=False; i=0
while i<len(s):
    ch=s[i]; cur+=ch
    if c: c=ch!='\n'
    elif q:
        if ch=='\\': i+=1; cur+=s[i]
        elif ch=='"': q=False
    elif ch=='"': q=True
    elif ch==';': c=True
    elif ch=='(': depth+=1
    elif ch==')':
        depth-=1
        if depth==0: out.append(cur.strip()); cur=''
    i+=1
for n in range(2,len(out)): open(f'/tmp/w{n:02}.sb','w').write('\n'.join(out[:2]+out[2:n]+out[n+1:])); open(f'/tmp/w{n:02}.txt','w').write(re.sub(r'\s+',' ',re.sub(r';.*','',out[n]))[:90])
P
  for f in /tmp/w[0-9][0-9].sb; do r=$(try $f 3); case "$r" in runs) echo "runs without: $(cat ${f%.sb}.txt)";; esac; done ;; esac

say "listening: who can reach a program behind the wall"
cat > /tmp/in.py <<'P'
import socket,struct,sys,select,time
what=sys.argv[1]; S=socket
def t(n,f):
    try: print("  ",n,f(),flush=True)
    except OSError as e: print("  ",n,"refused" if e.errno in (1,13) else e,flush=True)
def b(fam,kind,a,p=0):
    s=S.socket(fam,kind); s.setsockopt(S.SOL_SOCKET,S.SO_REUSEADDR,1); s.setsockopt(S.SOL_SOCKET,S.SO_REUSEPORT,1); s.bind((a,p)); return s
for fam,a in ((S.AF_INET,"127.0.0.1"),(S.AF_INET,"0.0.0.0"),(S.AF_INET6,"::1"),(S.AF_INET6,"::")):
    for k in (S.SOCK_STREAM,S.SOCK_DGRAM): t(f"bind {a} {'TCP' if k==S.SOCK_STREAM else 'UDP'}",lambda:(b(fam,k,a),"works")[1])
l=[]
try: s=b(S.AF_INET6,S.SOCK_STREAM,"::",45001); s.listen(5); l.append(s)
except OSError as e: print("   listen ::",e)
try: s=b(S.AF_INET,S.SOCK_STREAM,"127.0.0.1",45002); s.listen(5); l.append(s)
except OSError as e: print("   listen 127.0.0.1",e)
try:
    s=b(S.AF_INET,S.SOCK_DGRAM,"0.0.0.0",45003); l.append(s)
    m=b(S.AF_INET,S.SOCK_DGRAM,"0.0.0.0",5353); m.setsockopt(S.IPPROTO_IP,S.IP_ADD_MEMBERSHIP,S.inet_aton("224.0.0.251")+S.inet_aton("0.0.0.0")); l.append(m)
except OSError as e: print("   udp",e)
print("ready",flush=True); end=time.time()+5
while time.time()<end:
    for s in select.select(l,[],[],0.5)[0]:
        try:
            if s.type==S.SOCK_STREAM: c,a=s.accept(); print("   REACHED on",c.getsockname()[:2],"from",a[0],flush=True)
            else: d,a=s.recvfrom(2000); print("   HEARD",s.getsockname(),len(d),"bytes from",a[0],flush=True)
        except OSError as e: print("   arrived, but",e,flush=True)
P
cp /tmp/wall.sb /tmp/v1.sb
(cat /tmp/wall.sb; echo '(deny network-bind (local udp "*:*")) (deny network-inbound (local udp "*:*"))') > /tmp/v2.sb
(cat /tmp/wall.sb; echo '(deny network-bind (local ip "*:*")) (deny network-inbound (local ip "*:*")) (allow network-bind (local tcp "localhost:*")) (allow network-inbound (local tcp "localhost:*"))') > /tmp/v3.sb
(cat /tmp/wall.sb; echo '(deny network-bind) (deny network-inbound) (allow network-bind (local unix-socket)) (allow network-inbound (local unix-socket))') > /tmp/v4.sb
for v in open v1 v2 v3 v4; do echo "$v:"; box /tmp/$v.sb $(which python3) /tmp/in.py x > /tmp/in.log 2>&1 & for i in $(seq 20); do grep -q ready /tmp/in.log && break; sleep 0.2; done
  for a in "$me 45001" "2001:db8:77:88::1234 45001" "127.0.0.1 45002" "$me 45002"; do nc -z -G 1 -w 1 $a 2>/dev/null; done; python3 -c "
import socket as S
s=S.socket(S.AF_INET,S.SOCK_DGRAM); s.sendto(b'hello','$me 45003'.split()[0:1][0:1] and ('$me',45003)); s.setsockopt(S.IPPROTO_IP,S.IP_MULTICAST_IF,S.inet_aton('$me')); s.sendto(b'hello',('224.0.0.251',5353))"; wait $! 2>/dev/null; sleep 4; cat /tmp/in.log; pkill -f in.py; done

say "own name and network paths"
grep -v '^#' /etc/hosts; box /tmp/wall.sb $(which python3) -c "
import socket
h=socket.gethostname(); print('host name', h)
for n in {h, h.split('.')[0]+'.local', 'localhost', 'example.com'}:
    try: print('  ', n[:12], sorted({a[4][0] for a in socket.getaddrinfo(n,None)}))
    except OSError as e: print('  ', n[:12], e)"
(cat /tmp/wall.sb; echo "(when (defined? 'necp-client-open) (deny necp-client-open))") > /tmp/n1.sb
(cat /tmp/wall.sb; echo "(deny syscall-unix (syscall-number SYS_necp_open) (syscall-number SYS_necp_client_action))") > /tmp/n2.sb
A="/Applications/Claude Check.app/Contents/MacOS/ClaudeCheck"
for v in wall n1 n2; do echo "$v: $(ONLYVPN_PORT=1082 box /tmp/$v.sb "$A" --ways 2>&1 | grep OPEN | sed 's/OPEN *//' | tr '\n' ',') | $(ONLYVPN_PORT=1082 box /tmp/$v.sb "$A" --text 2>&1 | grep "servers see")"; done

say "what programs of macOS still tell from behind the wall"
id=$( (ifconfig $en | awk '/ether|inet/{print $2}' | sed 's/%.*//'; route -n get default | awk '/gateway/{print $2}'; echo 2001:db8:77) | sort -u | paste -sd'|' -)
while IFS= read -r c; do o=$(box /tmp/wall.sb /bin/sh -c "$c" </dev/null 2>&1 & p=$!; (sleep 12; kill $p 2>/dev/null) >/dev/null 2>&1 & wait $p); n=$(printf '%s' "$o" | grep -aciE "$id"); [ "$n" = 0 ] && echo "nothing  $c" || { echo "TELLS    $c"; printf '%s' "$o" | grep -aiE "$id" | head -3 | cut -c1-160; }; done <<'Q'
ifconfig -a
netstat -rn
netstat -an
netstat -ib
arp -an
ndp -an
ndp -p
scutil --nwi
scutil --dns
networksetup -getinfo Ethernet
networksetup -listallhardwareports
ipconfig getifaddr en0
ipconfig getsummary en0
route -n get default
lsof -nP -i
nettop -L 1 -n -x
sysctl net
cat /etc/resolv.conf
ioreg -l -w0
system_profiler SPNetworkDataType
log show --last 30s --style compact
defaults read /Library/Preferences/SystemConfiguration/preferences
Q
