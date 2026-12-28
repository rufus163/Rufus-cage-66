# A stand-in for a VPN app's local port: python3 proxy.py PORT LOG. Writes down every host that is asked for.
import socket, sys, threading
def pipe(a, b):
    try:
        while (d := a.recv(65536)): b.sendall(d)
    except OSError: pass
    for s in (a, b):
        try: s.shutdown(socket.SHUT_RDWR)
        except OSError: pass
def serve(c):
    try:
        head = b""
        while b"\r\n\r\n" not in head:
            d = c.recv(65536)
            if not d: return c.close()
            head += d
        head, rest = head.split(b"\r\n\r\n", 1); verb, target = head.split(b" ")[:2]; target = target.decode()
        if verb == b"CONNECT": host, port = target.rsplit(":", 1); first = rest
        else:
            host, _, path = target.split("://", 1)[1].partition("/"); host, _, port = host.partition(":"); port = port or 80
            lines = [l for l in head.split(b"\r\n")[1:] if not l.lower().startswith((b"proxy-", b"connection:"))]
            first = b"\r\n".join([verb + b" /" + path.encode() + b" HTTP/1.1", *lines, b"Connection: close", b"", b""]) + rest
        print(host, port, file=log, flush=True)
        if host == "192.168.1.1": host, port = "127.0.0.1", 8081      # a router's page: a VPN app hands on what is meant for the home network
        s = socket.create_connection((host, int(port)), 15)
        if verb == b"CONNECT": c.sendall(b"HTTP/1.1 200 OK\r\n\r\n")
        if first: s.sendall(first)
        threading.Thread(target=pipe, args=(c, s), daemon=True).start(); pipe(s, c)
    except (OSError, ValueError):
        try: c.close()
        except OSError: pass
log = open(sys.argv[2], "a"); l = socket.socket(); l.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1); l.bind(("127.0.0.1", int(sys.argv[1]))); l.listen(200)
while True: threading.Thread(target=serve, args=(l.accept()[0],), daemon=True).start()
