# Which way out a program of this PC gets, and which address it would show: run by any Python, also the one in Blender. All addresses that it prints are of a test PC
import socket, subprocess, sys, time, urllib.request, os
def own(family, kind, to, port, bind=None, card=None, say=b"x"):
    s = socket.socket(family, kind)
    try:
        s.settimeout(4)
        if card is not None: s.setsockopt(socket.IPPROTO_IP if family == socket.AF_INET else socket.IPPROTO_IPV6, 31, socket.htonl(card) if family == socket.AF_INET else card)
        if bind: s.bind((bind, 0))
        s.connect((to, port)); here = s.getsockname()[0]
        if kind == socket.SOCK_DGRAM:
            s.send(say)
            try: s.recv(512); return "answer, from " + here
            except socket.timeout: return "sent, no answer, from " + here
        return "connected, from " + here
    except OSError as e: return "no: " + str(e)[:70]
    finally: s.close()
def seen(url):
    try: return urllib.request.build_opener(urllib.request.ProxyHandler({})).open(urllib.request.Request(url, headers={"User-Agent": "curl/8"}), timeout=8).read(300).decode("utf-8", "replace").strip().split("\n")
    except Exception as e: return ["no: " + str(e)[:80]]
four, six, i4, i6 = socket.AF_INET, socket.AF_INET6, socket.SOCK_STREAM, socket.SOCK_DGRAM
what = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
real, card, name = what[0], int(what[1]), what[2]
ask = b"\x12\x34\x01\x00\x00\x01\x00\x00\x00\x00\x00\x00\x07example\x03com\x00\x00\x01\x00\x01"
print("== " + name + ", program: " + os.path.basename(sys.executable))
print("   IPv4            " + own(four, i4, "1.1.1.1", 443))
print("   IPv4, own card  " + own(four, i4, "1.1.1.1", 443, bind=real))
print("   IPv4, by number " + own(four, i4, "1.1.1.1", 443, card=card))
print("   UDP             " + own(four, i6, "1.1.1.1", 53, say=ask))
print("   UDP, own card   " + own(four, i6, "1.1.1.1", 53, bind=real, say=ask))
print("   UDP other port  " + own(four, i6, "1.1.1.1", 3478, bind=real))
print("   IPv6            " + own(six, i4, "2001:db8:77::1", 443))
print("   IPv6 UDP        " + own(six, i6, "2001:db8:77::1", 443))
if "short" not in what:
    print("   website sees    " + " ".join(l for l in seen("https://www.cloudflare.com/cdn-cgi/trace") if l[:3] in ("ip=", "no:")))
    r = subprocess.run(["ipconfig"], capture_output=True, text=True, errors="replace").stdout
    print("   can read its own addresses: " + str(real in r))
