# Packets that a program really sent with the real address of the network card, for each stretch of the test: from a text that pktmon wrote. All addresses are of a test PC
import collections, re, sys
def text(p):
    b = open(p, "rb").read(); return b.decode("utf-16" if b[:2] in (b"\xff\xfe", b"\xfe\xff") else "utf-8-sig", "replace").splitlines()
steps = [l.split("  ", 1) for l in text(sys.argv[2]) if "  " in l]; mine = {sys.argv[3], "2001:db8:10:20:1a2b:3c4d:5e6f:7081"}
who = {"1.1.1.1": "Python", "2001:db8:77::1": "Python", "1.0.0.1": "Blender", "2001:db8:78::1": "Blender", "9.9.9.9": "its Python", "2001:db8:79::1": "its Python", "1.0.0.2": "old ones"}; kinds = {"80": "TCP", "8443": "TCP", "8444": "TCP by the card's address", "3478": "UDP", "3479": "UDP by the card's address"}
n, other, at, group, had = collections.Counter(), collections.Counter(), None, None, set()
for l in text(sys.argv[1]):
    m = re.search(r" (\d\d:\d\d:\d\d\.\d)\d* .*?PktGroupId (\d+)", l)
    if m: at, group = m[1], m[2]; continue
    m = re.search(r"([0-9a-f.:]+)\.\d+ > (1\.1\.1\.1|1\.0\.0\.[12]|9\.9\.9\.9|2001:db8:7[789]::1)\.(80|8443|8444|3478|3479)\b", l)
    if not m or group in had: continue
    had.add(group)
    if m[1] not in mine: other[who[m[2]] + (" by the tunnel" if m[1].startswith(("172.18.", "fc00:", "fdfe:", "fe80:")) else " from elsewhere")] += 1; continue
    step = ([s[1] for s in steps if s[0] <= at] or ["before"])[-1]; n[(step, who[m[2]], ("IPv6 " if ":" in m[2] else "IPv4 ") + kinds[m[3]])] += 1
print("   packets with another address:", dict(other))
for s in ["before"] + [x[1] for x in steps]:
    for p in ("Python", "Blender", "its Python", "old ones"): print("   %-48s %-10s %s" % (s[:48], p, ", ".join("%s %d" % (k[2], v) for k, v in sorted(n.items()) if k[0] == s and k[1] == p) or "nothing left with the real address"))
