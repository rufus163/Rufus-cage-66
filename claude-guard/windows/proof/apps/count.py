# Packets that a program really sent by the network card, for each stretch of the test: from a text that pktmon wrote. All addresses are of a test PC
import collections, re, sys
steps = [l.rstrip("\n").split("  ", 1) for l in open(sys.argv[2], encoding="utf-8-sig")]; cards = set(sys.argv[3].split(",")); who = {"1.1.1.1": "Python", "2001:db8:77::1": "Python", "1.0.0.1": "Blender", "2001:db8:78::1": "Blender"}; kinds = {"8443": "TCP", "8444": "TCP by the card", "3478": "UDP", "3479": "UDP by the card"}
n, at, comp, skipped = collections.Counter(), None, None, collections.Counter()
for l in open(sys.argv[1], encoding="utf-8", errors="replace"):
    m = re.search(r" (\d\d:\d\d:\d\d\.\d)\d*.*?Component (\d+)", l)
    if m: at, comp = m[1], m[2]
    m = re.search(r"> (1\.1\.1\.1|1\.0\.0\.1|2001:db8:7[78]::1)\.(8443|8444|3478|3479)\b", l)
    if not m: continue
    if comp not in cards: skipped[comp] += 1; continue
    step = [s[1] for s in steps if s[0] <= at][-1:] or ["before"]; n[(step[0], who[m[1]], ("IPv6 " if ":" in m[1] else "IPv4 ") + kinds[m[2]])] += 1
print("   packets on other components, such as the tunnel itself:", dict(skipped))
for s in ["before"] + [x[1] for x in steps]:
    for p in ("Python", "Blender"): print("   %-46s %-8s %s" % (s[:46], p, ", ".join("%s %d" % (k[2], v) for k, v in sorted(n.items()) if k[0] == s and k[1] == p) or "nothing"))
