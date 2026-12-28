#!/usr/bin/env python3
"""Plays a device on your network. Usage: sudo outsider.py PORT
Makes a cable inside the Mac (feth0 - feth1), and speaks TCP by hand from the far end, as a neighbour at 10.99.0.2 does.
Says how far it gets with a server on this Mac: no answer, refused, open, or answered."""
import fcntl, os, select, socket, struct, subprocess, sys, time
HERE, THERE, MAC = '10.99.0.1', '10.99.0.2', '02:00:00:99:00:02'
def sh(c): return subprocess.run(c, shell=True, capture_output=True, text=True)
def cable():
    if 'feth0' not in sh('ifconfig -l').stdout:
        sh('ifconfig feth0 create; ifconfig feth1 create; ifconfig feth0 peer feth1; ifconfig feth1 up; ifconfig feth0 inet %s netmask 255.255.255.0 up' % HERE); time.sleep(1)
    sh('arp -d %s; arp -s %s %s ifscope feth0; arp -s %s %s' % (THERE, THERE, MAC, THERE, MAC))
    return [l.split()[1] for l in sh('ifconfig feth0').stdout.splitlines() if l.strip().startswith('ether')][0]
def tap():
    for i in range(20):
        try: f = os.open('/dev/bpf%d' % i, os.O_RDWR); break
        except OSError: pass
    fcntl.ioctl(f, 0xC0044266, struct.pack('I', 65536)); fcntl.ioctl(f, 0x8020426C, struct.pack('32s', b'feth1')); fcntl.ioctl(f, 0x80044270, struct.pack('I', 1)); fcntl.ioctl(f, 0x80044275, struct.pack('I', 1))
    return f, struct.unpack('I', fcntl.ioctl(f, 0x40044266, b'\0' * 4))[0]
def add(b):
    b += b'\0' * (len(b) % 2); n = sum(struct.unpack('!%dH' % (len(b) // 2), b))
    while n >> 16: n = (n & 65535) + (n >> 16)
    return ~n & 65535
def packet(to, sport, port, seq, ack, flags, data=b''):
    a, b = socket.inet_aton(THERE), socket.inet_aton(HERE)
    t = struct.pack('!HHIIBBHHH', sport, port, seq, ack, 80, flags, 65535, 0, 0) + data; t = t[:16] + struct.pack('!H', add(a + b + struct.pack('!BBH', 0, 6, len(t)) + t)) + t[18:]
    h = struct.pack('!BBHHHBBH4s4s', 69, 0, 20 + len(t), 7, 0, 64, 6, 0, a, b); h = h[:10] + struct.pack('!H', add(h)) + h[12:]
    return bytes.fromhex((to + MAC).replace(':', '')) + b'\x08\x00' + h + t
def answers(f, room, sport, wait):
    end = time.time() + wait
    while time.time() < end:
        if not select.select([f], [], [], 0.2)[0]: continue
        b, i = os.read(f, room), 0
        while i + 18 <= len(b):
            cap, _, head = struct.unpack('IIH', b[i + 8:i + 18]); p = b[i + head:i + head + cap]; i += (head + cap + 3) & ~3
            if p[12:14] == b'\x08\x00' and p[23] == 6 and p[30:34] == socket.inet_aton(THERE):
                t = p[34:]; 
                if struct.unpack('!H', t[2:4])[0] == sport: yield struct.unpack('!II', t[4:12]) + (t[13], t[(t[12] >> 4) * 4:struct.unpack('!H', p[16:18])[0] - 20])
port, to = int(sys.argv[1]), cable(); f, room = tap(); sport = 20000 + int(time.time() * 10) % 30000; said = 'no answer'
os.write(f, packet(to, sport, port, 1000, 0, 2))
for seq, ack, flags, data in answers(f, room, sport, 3):
    if flags & 4: said = 'refused'; break
    if flags & 18 == 18:
        said = 'open'; os.write(f, packet(to, sport, port, 1001, seq + 1, 16)); os.write(f, packet(to, sport, port, 1001, seq + 1, 24, b'GET / HTTP/1.0\r\n\r\n'))
        for _, _, fl, d in answers(f, room, sport, 3):
            if d: said = 'ANSWERED'; break
            if fl & 4: said = 'open, then cut off'; break
        break
print(said)
