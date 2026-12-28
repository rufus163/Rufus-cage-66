# A network card like the one that a VPN app makes: utun with an address of its own. It is gone when this ends. Needs sudo
import socket, subprocess, sys, time
s = socket.socket(socket.PF_SYSTEM, socket.SOCK_DGRAM, socket.SYSPROTO_CONTROL)
s.connect("com.apple.net.utun_control")
name = s.getsockopt(socket.SYSPROTO_CONTROL, 2, 32).split(b"\0")[0].decode()      # UTUN_OPT_IFNAME
subprocess.run(["ifconfig", name, "inet", *(sys.argv[1:3] or ["10.88.0.1", "10.88.0.2"]), "up"], check=True)
print(name, flush=True)
while True: time.sleep(60)
