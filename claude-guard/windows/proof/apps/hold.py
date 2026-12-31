# A connection and a UDP way that were open by the network card before the rule came: whether they go on. All addresses are of a test PC
import socket, sys, time
real, end = sys.argv[1], time.time() + float(sys.argv[2]); t = socket.socket(); t.settimeout(3); t.bind((real, 0)); t.connect(("1.0.0.2", 80)); u = socket.socket(socket.AF_INET, socket.SOCK_DGRAM); u.bind((real, 0)); u.connect(("1.0.0.2", 3478)); last = None
while time.time() < end:
    try: t.sendall(b"HEAD / HTTP/1.1\r\nHost: 1.0.0.2\r\n\r\n"); now = "answered" if t.recv(4000) else "ended"
    except OSError as e: now = "no: " + str(getattr(e, "winerror", None) or e)
    try: u.send(b"x" * 20)
    except OSError as e: now += ", UDP no: " + str(getattr(e, "winerror", None) or e)
    if now != last: print("   %s  an old connection by the card: %s" % (time.strftime("%H:%M:%S"), now), flush=True); last = now
    time.sleep(0.2)
