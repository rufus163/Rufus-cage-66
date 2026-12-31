# Which way each new connection of this program takes, about ten times a second, while v2rayN restarts, breaks or stops. All addresses are of a test PC
import errno, select, socket, sys, threading, time
what = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
real, name, end = what[0], what[1], time.time() + float(what[2]); one = threading.Lock(); seen = []
def way(family, kind, to, port, bind=None):
    s = socket.socket(family, kind); s.setblocking(False)
    try:
        if bind: s.bind((bind, 0))
        code = s.connect_ex((to, port)); here = None; wait = code in (0, 10035, errno.EINPROGRESS)
        r = select.select([], [s], [s], 0.8) if wait and kind == socket.SOCK_STREAM else None; here = s.getsockname()[0]
        card = "THE CARD" if here in (real, "2001:db8:10:20:1a2b:3c4d:5e6f:7081") else "nowhere" if here in ("0.0.0.0", "::") else "the tunnel"
        if not wait: return "refused (%d) from %s" % (code, card)
        if kind == socket.SOCK_DGRAM:
            try: s.send(b"x" * 20); return "sent from " + card
            except OSError as e: return "refused (%s) from %s" % (getattr(e, "winerror", e.errno), card)
        w = r[1]; left = s.getsockopt(socket.SOL_SOCKET, socket.SO_ERROR)
        return ("answered, from " if w and not left else "refused (%d) from " % left if left else "no answer, from ") + card
    except OSError as e: return "refused (%s)" % getattr(e, "winerror", e.errno)
    finally: s.close()
def go(title, *how):
    last, times = None, 0
    while time.time() < end:
        at = time.time(); now = way(*how)
        if now != last:
            with one: seen.append((at, title, now))
            last = now
        time.sleep(0.07 if how[1] == socket.SOCK_STREAM else 0.02)
v4, v6 = what[3], what[4]      # made-up targets of its own for each program, so that packets on the card tell whose they are
all = [("IPv4", socket.AF_INET, socket.SOCK_STREAM, v4, 8443), ("IPv4 by the card's address", socket.AF_INET, socket.SOCK_STREAM, v4, 8444, real), ("UDP", socket.AF_INET, socket.SOCK_DGRAM, v4, 3478), ("UDP by the card's address", socket.AF_INET, socket.SOCK_DGRAM, v4, 3479, real), ("IPv6", socket.AF_INET6, socket.SOCK_STREAM, v6, 8443), ("IPv6 UDP", socket.AF_INET6, socket.SOCK_DGRAM, v6, 3478)]
ts = [threading.Thread(target=go, args=a) for a in all]
for t in ts: t.start()
for t in ts: t.join()
for title in [a[0] for a in all]:
    mine = [(a, n) for a, t, n in seen if t == title]; print("   [%s] %s: %d changes" % (name, title, len(mine) - 1))
    for i, (a, n) in enumerate(mine[:14]): print("      %s.%d  for %5.1f s  %s" % (time.strftime("%H:%M:%S", time.localtime(a)), int(a * 10) % 10, (mine[i + 1][0] if i + 1 < len(mine) else end) - a, n))
