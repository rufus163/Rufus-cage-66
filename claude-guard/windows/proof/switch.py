# A stand-in for a VPN app that can lose its VPN without anybody noticing: python switch.py PORT LOG MODE CERT. Part of watch.ps1
# MODE is a file with one word, read for each connection as such an app decides anew for each one where it goes:
#   vpn      websites see the made-up address of a VPN     direct   the app goes on without the VPN: websites see the real address
#   claude   only Claude's websites go around the VPN      china    only websites in China do
#   dead     the VPN's server is gone                      hang     it takes everything and never answers
# Websites that tell the address they see are answered here with the made-up address, with a certificate that the test PC trusts.
import socket, ssl, sys, threading, time
VPN = "203.0.113.7"; CLAUDE = ("claude.ai", "claude.com", "api.anthropic.com")
CHINA = ("myip.ipip.net", "api.bilibili.com", "www.taobao.com", "ip.3322.net", "whois.pconline.com.cn", "r.inews.qq.com")
TELL = CLAUDE + CHINA + ("checkip.amazonaws.com", "www.cloudflare.com", "one.one.one.one", "api.ipify.org", "ipinfo.io", "icanhazip.com", "ifconfig.me")
port, mode = int(sys.argv[1]), sys.argv[3]; log = open(sys.argv[2], "a"); lock = threading.Lock(); tls = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER); tls.load_cert_chain(sys.argv[4]); out = ssl.create_default_context()
def say(*a):
    with lock: print(int(time.time() * 1000), *a, file=log, flush=True)
def now():
    for _ in range(20):
        try:
            if (m := open(mode).read().strip()): return m
        except OSError: pass
        time.sleep(0.01)
    return "dead"
def pipe(a, b):
    try:
        while (d := a.recv(65536)): b.sendall(d)
    except OSError: pass
    for s in (a, b):
        try: s.shutdown(socket.SHUT_RDWR)
        except OSError: pass
def both(c, s): threading.Thread(target=pipe, args=(c, s), daemon=True).start(); pipe(s, c)
def head(c):
    h = b""
    while b"\r\n\r\n" not in h:
        d = c.recv(65536)
        if not d: return None
        h += d
    return h
def serve(c):
    try:
        h = head(c)
        if not h: return c.close()
        verb, target = h.split(b" ")[:2]; target = target.decode(); how = now()
        if verb != b"CONNECT":          # only Anthropic's stand-in is asked this way (model.py)
            rest = target.split("://", 1)[1]; host, _, path = rest.partition("/"); say(how, "plain", host)
            if host != "example.org" or how in ("dead", "hang"): return c.close()
            s = socket.create_connection(("127.0.0.1", 8899), 15); first, body = h.split(b"\r\n\r\n", 1)
            lines = [l for l in first.split(b"\r\n")[1:] if not l.lower().startswith((b"proxy-", b"connection:"))]
            s.sendall(b"\r\n".join([verb + b" /" + path.encode() + b" HTTP/1.1", *lines, b"Connection: close", b"", b""]) + body); return both(c, s)
        host, to = target.rsplit(":", 1); route = "direct" if how == "direct" or how == "claude" and host in CLAUDE or how == "china" and host in CHINA else "vpn"
        if how not in ("dead", "hang"): c.sendall(b"HTTP/1.1 200 OK\r\n\r\n")
        say(how if how in ("dead", "hang") else route, "open", host)
        if how == "hang": time.sleep(120); return c.close()
        if how == "dead": time.sleep(0.5); return c.close()
        if host == "www.example.org":       # the website that the program behind the wall asks for. It ends here, so what was sent is known
            if c.recv(1, socket.MSG_PEEK): say(route, "hello", host)
            t = tls.wrap_socket(c, server_side=True); say(route, "tls", host)
            while (r := head(t)): say(route, "data", host, r.split(b" ")[1].decode()); t.sendall(b"HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nok")
            say(route, "end", host); return t.close()
        if route == "direct" and host in CLAUDE and c.recv(1, socket.MSG_PEEK): say(route, "hello", host)      # not only begun: something is said to them
        if route == "direct" or host not in TELL: return both(c, socket.create_connection((host, int(to)), 15))
        t = tls.wrap_socket(c, server_side=True); r = head(t)
        if not r: return t.close()
        path = r.split(b" ")[1].decode()
        if host in CLAUDE and not path.startswith("/cdn-cgi/trace"):
            s = out.wrap_socket(socket.create_connection((host, 443), 15), server_hostname=host); s.sendall(r); return both(t, s)
        body = f"ip={VPN}\nloc=NL\n" if "/cdn-cgi/trace" in path else '{"code":0,"data":{"addr":"%s","country":"NL"}}' % VPN if host == "api.bilibili.com" else VPN + "\n"
        t.sendall(f"HTTP/1.1 200 OK\r\nContent-Length: {len(body)}\r\nConnection: close\r\n\r\n{body}".encode()); t.close()
    except (OSError, ValueError, IndexError):
        try: c.close()
        except OSError: pass
l = socket.socket(); l.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1); l.bind(("127.0.0.1", port)); l.listen(200); say("up", "up", "up")
while True: threading.Thread(target=serve, args=(l.accept()[0],), daemon=True).start()
