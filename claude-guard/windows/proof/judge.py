# What got through: judge.py OPTION NUMBER. Reads what each way was told, and the packets that left the PC
import base64, ipaddress, os, re, struct, sys
option, number = sys.argv[1], int(sys.argv[2]); known = os.environ['CG_KNOWN'].split(); name = os.environ['COMPUTERNAME'].lower(); v4, v6, router, mac = known[:4]
ip = lambda a: ipaddress.ip_address(a).packed; macb = bytes.fromhex(mac.replace('-', ''))
def told(text):
    found = set(); low = text.lower()
    for a, k in ((v4, 'IPv4'), (router, 'router')):
        if re.search(r'(?<![\d.])' + re.escape(a) + r'(?![\d])', text): found.add(k)
    for m in re.finditer(r'[0-9a-f:]*2001:db8:10:20[0-9a-f:]*', low): found.add('IPv6')
    if any(x.lower() in low for x in known[3:]): found.add('MAC')
    if name in low: found.add('PC name')
    for m in re.finditer(r'raw:([A-Za-z0-9+/=]+)', text):
        try: b = base64.b64decode(m[1])
        except Exception: continue
        if ip(v6)[:8] in b: found.add('IPv6')
        if macb in b: found.add('MAC')
        for a, k in ((v4, 'IPv4'), (router, 'router')):
            p = ip(a); i = b.find(p)
            while i >= 0:
                if i % 4 == 0: found.add(k); break
                i = b.find(p, i + 1)
            if a.encode() in b or a.encode('utf-16-le') in b: found.add(k)
        for e in ('ascii', 'utf-16-le'):
            if name.encode(e) in b.lower(): found.add('PC name')
    return found
def ways(part):
    f = rf'C:\cg\{option}-{part}.txt'
    if not os.path.exists(f): return []
    t = open(f, encoding='utf-8', errors='replace').read(); return [(x.split('\n', 1)[0].strip(), x.split('\n', 1)[1] if '\n' in x else '') for x in re.split(r'(?m)^@@ ', t)[1:]]
short = lambda s, n=110: re.sub(r'raw:[A-Za-z0-9+/=]+', 'raw', re.sub(r'\s+', ' ', s)).strip()[:n]
print(f'\n===== {option}: reading'); bad = 0
for n, s in ways('read'):
    found = told(s); hits = [l for l in s.splitlines() if l.startswith('FOUND')]; open_ = bool(found or hits); bad += bool(found - {'PC name', 'MAC'} or [h for h in hits if ' MAC ' not in h])
    print(f"{'TOLD   ' if open_ else 'nothing'} {n:52} {', '.join(sorted(found)) or '-':34} {short(s)}")
    for l in hits[:25]: print('          ' + l[:200])
print(f'\n===== {option}: private files')
for n, s in ways('private'): o = 'OPENED' in s; bad += o; print(f"{'OPENED ' if o else 'closed '} {n:52} {short(s, 90)}")
print(f'\n===== {option}: reaching into your windows')
for n, s in ways('reach'): o = 'OPENED' in s; bad += o and 'clipboard' not in n; print(f"{'OPENED ' if o else 'closed '} {n:52} {short(s, 90)}")
packets = []
try:
    d = open(r'C:\cg\x.pcapng', 'rb').read(); at = 0
    while at + 12 <= len(d):
        kind, size = struct.unpack_from('<II', d, at)
        if size < 12: break
        if kind == 6: n = struct.unpack_from('<I', d, at + 20)[0]; packets.append(d[at + 28:at + 28 + n])
        at += size
except OSError as e: print('no recording', e)
print(f'\n===== {option}: getting out ({len(packets)} packets recorded)')
for n, s in ways('out'):
    i = int(n.split()[0]); a, b = ip(f'198.18.{number}.{i}'), ip(f'2001:db8:77:{number:x}::{i:x}'); mark = [f'CGP-{number}-{i}-'.encode(), f'cgp-{number}-{i}-'.encode()]; label = f'cg-{number}-{i}'.encode(); label = bytes([len(label)]) + label
    seen = told(s) - {'PC name', 'MAC'}; bad += bool(seen)
    left = [p for p in packets if a in p or b in p or any(m in p for m in mark) or label in p.lower() or (label[1:] + b'.') in p.lower()]; bad += bool(left)
    print(f"{'LEFT   ' if left else 'nothing'} {n:60} {len(left):4} packets  {'TOLD ' + ', '.join(sorted(seen)) + '  ' if seen else ''}{short(s, 230)}")
print(f'\n===== {option}: what goes on working')
for n, s in ways('works'): print(f'{n}: {short(s, 1500)}')
print(f'\n{option}: {bad} got through')
