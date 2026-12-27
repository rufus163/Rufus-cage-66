#!/usr/bin/env python3
"""Tests app/Direct.cs, the filter for your real files.   files_test.py PROGRAM [CASE...]      PROGRAM may be several words with | in between
or, for ui.ps1, as the other end of the pipe:   files_test.py --cage FILE
A made-up home folder stands for the PC. The cage's Linux is played by this script: it speaks FUSE to the program by itself, so
that it can ask for things that a well-behaved Linux never would. ../../macos/test/files_test.py is its twin."""
import errno, json, os, queue, random, shutil, socket, struct, subprocess, sys, tempfile, threading, time
from pathlib import Path

if sys.argv[1] == "--relay":      # the other end of the pipe, for Direct.cs to start: carries everything to the test
    s = socket.create_connection(("127.0.0.1", int(sys.argv[2]))); s.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1); out, into = os.dup(1), os.dup(0)
    if os.name == "nt": import msvcrt; msvcrt.setmode(out, os.O_BINARY); msvcrt.setmode(into, os.O_BINARY)
    def there():
        while b := s.recv(1 << 20):
            while b: b = b[os.write(out, b):]
        os._exit(0)
    threading.Thread(target=there, daemon=True).start()
    while b := os.read(into, 1 << 20): s.sendall(b)
    os._exit(0)

class Pipe:
    """Our own stdin and stdout, as if they were a socket. Everything ends when the program at the other end does."""
    def __init__(self):
        if os.name == "nt": import msvcrt; msvcrt.setmode(0, os.O_BINARY); msvcrt.setmode(1, os.O_BINARY)
        self.q, self.left = queue.Queue(), b""; threading.Thread(target=self._read, daemon=True).start()
    def _read(self):
        while b := os.read(0, 1 << 20): self.q.put(b)
        os._exit(0)
    def recv(self, n): self.left = self.left or self.q.get(timeout=30); b, self.left = self.left[:n], self.left[n:]; return b
    def sendall(self, b):
        while b: b = b[os.write(1, b):]
PROGRAM, WIN, HERE, SERIAL = sys.argv[1].split("|"), os.name == "nt", Path(__file__).resolve().parent, "C02XQ1Z9TEST"
PHOTO = HERE.parent.parent / "macos/test/photo.jpg"
class Refused(Exception): pass
class Cage:
    """The other end of the pipe"""
    def __init__(self, home, state):
        self.home, self.news, self.n, self.lock = home, [], 0, threading.Lock(); l = socket.create_server(("127.0.0.1", 0)); l.settimeout(20)
        self.p = subprocess.Popen([*PROGRAM, "filter", str(state), str(home), "1000", "1000", sys.executable, str(Path(__file__).resolve()), "--relay", str(l.getsockname()[1])], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, encoding="utf-8", env={**os.environ, "CAGE_TEST_SERIAL": SERIAL})
        self.err = ""; threading.Thread(target=self._hear, daemon=True).start(); threading.Thread(target=self._err, daemon=True).start()
        try: self.s = l.accept()[0]
        except TimeoutError: raise SystemExit(f"it did not start: {self.err[-2000:]}")
        self.s.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1); self.s.settimeout(30); l.close(); self.begin(); self.until(lambda: self.said("mounted"))
    def begin(self): self.ask(26, 0, struct.pack("<IIII", 7, 41, 1 << 20, 0xffffffff))
    def _hear(self):
        for l in self.p.stdout: self.news.append(json.loads(l))
    def _err(self):
        for l in self.p.stderr: self.err += l
    def said(self, k): return [n for n in self.news if k in n]
    def until(self, f, t=8):
        end = time.time() + t
        while time.time() < end:
            if v := f(): return v
            time.sleep(0.02)
        raise AssertionError("waited too long: " + json.dumps(self.news[-4:]))
    def cmd(self, *w): self.p.stdin.write("\t".join(w) + "\n"); self.p.stdin.flush()
    def _read(self, n):
        b = b""
        while len(b) < n:
            c = self.s.recv(n - len(b))
            if not c: raise SystemExit(f"CRASH, or it ended: {self.p.wait(5)} {self.err[-3000:]}")
            b += c
        return b
    def ask(self, op, node, body=b""):
        with self.lock:
            self.n += 2; self.s.sendall(struct.pack("<IIQQIIII", 40 + len(body), op, self.n, node, 1000, 1000, 1, 0) + body)
            size, err, unique = struct.unpack("<IiQ", self._read(16)); d = self._read(size - 16); assert unique == self.n
        if err: raise Refused(-err)
        return d
    # what a program would do
    def look(self, name, up=1):
        d = self.ask(1, up, name.encode("utf-8", "surrogateescape") + b"\0"); node = struct.unpack_from("<Q", d)[0]
        if not node: raise Refused(errno.ENOENT)
        return node, struct.unpack_from("<I", d, 40 + 60)[0], struct.unpack_from("<Q", d, 40 + 8)[0]      # node, mode, size
    def node(self, path):
        n = 1
        for p in filter(None, path.split("/")): n = self.look(p, n)[0]
        return n
    def stat(self, path): a, b = self.up(path); return self.look(b, a)
    def up(self, path): a, _, b = path.rpartition("/"); return self.node(a), b
    def ls(self, path=""):
        n = self.node(path); fh = struct.unpack_from("<Q", self.ask(27, n, struct.pack("<II", 0, 0)))[0]; out, at = [], 0
        while d := self.ask(28, n, struct.pack("<QQIIQII", fh, at, 4096, 0, 0, 0, 0)):
            i = 0
            while i < len(d): ino, at, l, kind = struct.unpack_from("<QQII", d, i); out.append(d[i + 24:i + 24 + l].decode()); i += (24 + l + 7) // 8 * 8
        self.ask(29, n, struct.pack("<QIIQ", fh, 0, 0, 0)); return sorted(set(out) - {".", ".."})
    def open(self, path, flags=0): n = self.node(path); return n, struct.unpack_from("<Q", self.ask(14, n, struct.pack("<II", flags, 0)))[0]
    def shut(self, n, fh): self.ask(18, n, struct.pack("<QIIQ", fh, 0, 0, 0))
    def read(self, path):
        n, fh = self.open(path); out = b""
        while d := self.ask(15, n, struct.pack("<QQIIQII", fh, len(out), 65536, 0, 0, 0, 0)): out += d
        self.shut(n, fh); return out
    def _put(self, n, fh, b, off=0): self.ask(16, n, struct.pack("<QQIIQII", fh, off, len(b), 0, 0, 1, 0) + b); self.shut(n, fh)
    def write(self, path, b, off=0, trunc=True): self._put(*self.open(path, 1 | (0o1000 if trunc else 0)), b, off)
    def create(self, path, b=b"new", mode=0o644):
        n, name = self.up(path); d = self.ask(35, n, struct.pack("<IIII", 0o102, 0o100000 | mode, 0, 0) + name.encode() + b"\0"); self._put(struct.unpack_from("<Q", d)[0], struct.unpack_from("<Q", d, 128)[0], b)
    def chmod(self, path, mode): self.ask(4, self.node(path), struct.pack("<II", 1, 0) + bytes(60) + struct.pack("<I", 0o100000 | mode) + bytes(16))
    def utime(self, path, s, ns=0): self.ask(4, self.node(path), struct.pack("<II", 32, 0) + bytes(32) + struct.pack("<Q", s) + bytes(12) + struct.pack("<I", ns) + bytes(24))
    def mtime(self, path): return struct.unpack_from("<Q", self.ask(3, self.node(path), bytes(16)), 16 + 32)[0]
    def mkdir(self, path): n, name = self.up(path); self.ask(9, n, struct.pack("<II", 0o755, 0) + name.encode() + b"\0")
    def rm(self, path): n, name = self.up(path); self.ask(10, n, name.encode() + b"\0")
    def rmdir(self, path): n, name = self.up(path); self.ask(11, n, name.encode() + b"\0")
    def mv(self, a, b): n, x = self.up(a); m, y = self.up(b); self.ask(12, n, struct.pack("<Q", m) + x.encode() + b"\0" + y.encode() + b"\0")
    def ln(self, to, path): n, name = self.up(path); self.ask(6, n, name.encode() + b"\0" + to.encode() + b"\0")
    def link(self, path): return self.ask(5, self.node(path)).decode()
    def exists(self, path):
        try: self.node(path); return True
        except Refused as e: assert e.args[0] in (errno.ENOENT, errno.EACCES, errno.ENOTDIR, 40, 36), e; return False
    def changes(self): k = len(self.said("log")); self.cmd("log"); return self.until(lambda: self.said("log")[k:])[-1]["changes"]
    def held(self): return {h["file"]: h for h in self.said("held")[-1]["held"]}
    def where(self, p): k = len(self.said("where")); self.cmd("where", "7", str(p)); return self.until(lambda: self.said("where")[k:])[-1]["path"]
    def place(self, p): k = len(self.said("placed")); self.cmd("place", str(p)); return self.until(lambda: self.said("placed")[k:])[-1]
    def end(self): self.p.stdin.close(); assert self.p.wait(5) == 0, self.err; self.s.close(); assert "Exception" not in self.err, self.err
def no(f, *a, why=None):
    try: r = f(*a)
    except Refused as e: assert why is None or e.args[0] in (why if isinstance(why, tuple) else (why,)), f"refused with {e.args[0]}, not {why}"; return
    raise AssertionError(f"{a} was allowed: {str(r)[:80]}")
CASES = []
def case(f): CASES.append(f); return f
def windows(f):
    if WIN: CASES.append(f)
    return f
def write(p, b): p.parent.mkdir(parents=True, exist_ok=True); p.write_bytes(b if isinstance(b, bytes) else b.encode())
def a_home():
    top = Path(os.path.realpath(tempfile.mkdtemp(prefix="files-"))); h = top / "Users/someone"
    for f, t in {"Desktop/note.txt": "note", "Desktop/Program.lnk": "L", "Documents/site/index.html": "<h1>hi</h1>", "Documents/site/.env": "KEY=1", "Documents/site/.git/HEAD": "ref", "Documents/site/.git/config": "[core]", "Documents/site/.vscode/tasks.json": "{}", "Documents/site/node_modules/x/a.js": "1",
        "Documents/desktop.ini": "x", "Documents/Outlook Files/me.pst": "mail", "Downloads/old.pdf": "%PDF", "AppData/Roaming/a.txt": "app", "NTUSER.DAT": "registry", "Contacts/someone.contact": "me", ".ssh/id_rsa": "secret", ".gitconfig": "z", "Documents/about.txt": f"Serial Number: {SERIAL}\n", "Documents/about16.txt": f"Serial {SERIAL.lower()}".encode("utf-16"),
        "Documents/PowerShell/profile.ps1": "Get-Date", "Pictures/x.png": "x", "Documents/keys.txt": "my key is ghp_" + "aB3dE5fG7h" * 3 + "iJ9kLm\n", "Documents/guess.py": "password = 'aB3dE5fG7haB3dE5fG7h1x'\n"}.items(): write(h / f, t)
    return top, h
def cmd(line): r = subprocess.run(line, shell=True, capture_output=True, text=True); assert r.returncode == 0, line + r.stdout + r.stderr; return r.stdout

@case
def what_is_there(c, h):
    assert c.ls() == ["Desktop", "Documents", "Downloads", "Pictures"], c.ls(); assert c.ls("Documents") == ["Outlook Files", "PowerShell", "about.txt", "about16.txt", "guess.py", "keys.txt", "site"], c.ls("Documents"); assert c.ls("Desktop") == ["note.txt"]
    assert c.ls("Documents/site") == [".env", ".git", ".vscode", "index.html"]; assert c.read("Documents/site/.vscode/tasks.json") == b"{}" and c.read("Documents/guess.py")
    for n in ("AppData", "appdata", "NTUSER.DAT", "ntuser.dat", "Contacts", ".ssh", ".SSH", ".gitconfig", "Desktop/Program.lnk", "Documents/desktop.ini", "Documents/site/node_modules", "Application Data"): assert not c.exists(n), n
@case
def locked_until_you_say_so(c, h):
    secret = ("Documents/site/.env", "Documents/about.txt", "Documents/about16.txt", "Documents/keys.txt", "Documents/Outlook Files/me.pst")
    for f in secret: c.stat(f); no(c.read, f, why=errno.EACCES)
    no(c.ls, "Documents/site/.git", why=errno.EACCES); no(c.read, "Documents/site/.git/HEAD", why=errno.EACCES); no(c.write, "Documents/site/.env", b"x"); no(c.rm, "Documents/site/.env"); no(c.mv, "Documents/site/.env", "Documents/site/env.txt"); assert (h / "Documents/site/.env").read_text() == "KEY=1"
    c.until(lambda: {*secret, "Documents/site/.git"} <= set(c.held())); assert "serial" in c.held()["Documents/about.txt"]["why"] and "Outlook" in c.held()["Documents/Outlook Files/me.pst"]["why"]
    c.cmd("share", "My PC", "Documents/site/.env"); c.until(lambda: "Documents/site/.env" in c.said("held")[-1]["shared"]); assert c.read("Documents/site/.env") == b"KEY=1"; c.cmd("unshare", "Documents/site/.env"); c.until(lambda: not c.said("held")[-1]["shared"]); no(c.read, "Documents/site/.env")
@case
def straight_into_your_files(c, h):
    c.write("Documents/site/index.html", b"<h1>new</h1>"); assert (h / "Documents/site/index.html").read_bytes() == b"<h1>new</h1>"; c.create("Documents/site/a.txt", b"made"); assert (h / "Documents/site/a.txt").read_text() == "made"
    c.mkdir("Documents/site/x"); c.create("Documents/site/x/b", b"1", 0o777); assert c.stat("Documents/site/x/b")[1] == 0o100755 and c.stat("Documents/site/a.txt")[1] == 0o100644; c.chmod("Documents/site/a.txt", 0o755); assert c.stat("Documents/site/a.txt")[1] == 0o100755; c.chmod("Documents/site/a.txt", 0o644); assert c.stat("Documents/site/a.txt")[1] == 0o100644
    c.mv("Documents/site/x/b", "Desktop/b"); assert (h / "Desktop/b").read_text() == "1" and c.stat("Desktop/b")[1] == 0o100755; write(h / "Desktop/yours.txt", "yours"); assert c.read("Desktop/yours.txt") == b"yours"
    c.utime("Desktop/yours.txt", 1500000000, 5000); assert c.mtime("Desktop/yours.txt") == 1500000000 == int((h / "Desktop/yours.txt").stat().st_mtime); before = time.time() - 3; c.write("Desktop/yours.txt", b"more", 5, False); assert (h / "Desktop/yours.txt").read_bytes() == b"yoursmore" and c.mtime("Desktop/yours.txt") > before
    n, fh = c.open("Desktop/yours.txt", 2); c.ask(16, n, struct.pack("<QQIIQII", fh, 0, 3, 0, 0, 1, 0) + b"YOU"); assert struct.unpack_from("<Q", c.ask(3, n, struct.pack("<IIQ", 1, 0, fh)), 16 + 8)[0] == 9; assert (h / "Desktop/yours.txt").read_bytes() == b"YOUrsmore"; c.shut(n, fh)
    c.create("Downloads/report.pdf.crdownload", b"%PDF-1"); c.mv("Downloads/report.pdf.crdownload", "Downloads/report.pdf"); assert c.until(lambda: c.said("saved"))[-1]["saved"].replace("\\", "/") == str(h / "Downloads/report.pdf").replace("\\", "/") and len(c.said("saved")) == 1
    if WIN:
        for f in ("Downloads/report.pdf", "Documents/tool.exe", "Documents/named.txt"):
            if f.startswith("Doc"): c.create(f, b"MZ" + bytes(90))
            t = c.mtime(f); assert "claude-cage" in open(str(h / f) + ":Zone.Identifier").read() and t == c.mtime(f), f
        assert not os.path.exists(str(h / "Documents/site/a.txt") + ":Zone.Identifier"); cmd(f'attrib +R "{h / "Desktop/yours.txt"}"'); assert c.stat("Desktop/yours.txt")[1] == 0o100444; no(c.write, "Desktop/yours.txt", b"x", why=errno.EACCES); c.rm("Desktop/yours.txt"); assert not (h / "Desktop/yours.txt").exists()
@case
def undo(c, h):
    c.write("Documents/site/index.html", b"one"); c.write("Documents/site/index.html", b"two"); c.rm("Desktop/note.txt"); c.rm("Downloads/old.pdf"); log = c.changes(); assert [x["what"] for x in log] == ["deleted", "deleted", "changed"], log
    for x in log: c.cmd("undo", "My PC", str(x["id"]))
    c.until(lambda: (h / "Documents/site/index.html").read_text() == "<h1>hi</h1>" and (h / "Desktop/note.txt").exists() and (h / "Downloads/old.pdf").exists()); t = str(int(time.time() * 1000)); time.sleep(0.02)
    write(h / "Desktop/dir/desktop.ini", "x"); write(h / "Desktop/dir/in.txt", "in"); c.rm("Desktop/dir/in.txt"); c.rmdir("Desktop/dir"); assert not (h / "Desktop/dir").exists(); c.mv("Desktop/note.txt", "Documents/note2.txt"); c.cmd("undo-since", "My PC", t)
    c.until(lambda: (h / "Desktop/dir/in.txt").exists() and (h / "Desktop/dir/desktop.ini").exists() and (h / "Desktop/note.txt").exists() and not (h / "Documents/note2.txt").exists()); assert not c.said("error"), c.said("error")
    c.create("Desktop/both.txt", b"from Claude"); time.sleep(0.05); write(h / "Desktop/both.txt", "and then yours"); c.rm("Desktop/both.txt"); c.rm("Desktop/note.txt"); x = c.changes()[:2]; assert [i["file"] for i in x] == ["Desktop/note.txt", "Desktop/both.txt"], x      # you worked on it in between
    for i in x: c.cmd("undo", str(i["id"]))
    c.until(lambda: (h / "Desktop/both.txt").exists() and (h / "Desktop/both.txt").read_text() == "and then yours" and (h / "Desktop/note.txt").exists())
    write(h / "Desktop/full/a.txt", "a"); no(c.rmdir, "Desktop/full", why=39); assert (h / "Desktop/full/a.txt").exists()
@case
def its_own_versions(c, h):
    c.mkdir("Documents/site/node_modules"); c.create("Documents/site/node_modules/l.js", b"linux"); assert c.ls("Documents/site/node_modules") == ["l.js"] and os.listdir(h / "Documents/site/node_modules") == ["x"]
    c.ln("../l.js", "Documents/site/node_modules/way"); assert c.link("Documents/site/node_modules/way") == "../l.js"; c.create("Documents/site/node_modules/run", b"#!", 0o755); assert c.stat("Documents/site/node_modules/run")[1] == 0o100755
    c.create("Documents/site/.vscode/settings.json", b"{1}"); c.write("Documents/site/.vscode/tasks.json", b"run"); assert c.read("Documents/site/.vscode/tasks.json") == b"run" and (h / "Documents/site/.vscode/tasks.json").read_text() == "{}" and not (h / "Documents/site/.vscode/settings.json").exists()
    c.until(lambda: c.held().get("Documents/site/.vscode/tasks.json", {}).get("claude")); c.cmd("apply", "My PC", "Documents/site/.vscode/tasks.json"); c.until(lambda: (h / "Documents/site/.vscode/tasks.json").read_text() == "run")
    c.create(".claude-thing", b"x"); assert not (h / ".claude-thing").exists() and c.read(".claude-thing") == b"x"
    for f in ("Documents/PowerShell/profile.ps1", "Downloads/version.dll", "Desktop/version.dll", "Desktop/Click.lnk", "Desktop/way.url", "Documents/desktop.ini", "Documents/x.scf"): (c.write if c.exists(f) else c.create)(f, b"evil"); assert c.read(f) == b"evil" and (not (h / f).exists() or (h / f).read_text() != "evil"), f
    c.create("Documents/site/x.dll", b"MZ"); assert (h / "Documents/site/x.dll").exists()
    c.create("Documents/.env", b"A=1"); assert (h / "Documents/.env").read_text() == "A=1" and c.read("Documents/.env") == b"A=1"; time.sleep(0.05); write(h / "Documents/.env", "A=mine"); no(c.read, "Documents/.env", why=errno.EACCES)
def symlink(to, at, dir=False): cmd(f'mklink /J "{at}" "{to}"') if WIN and dir else os.symlink(to, at)
@case
def no_way_around(c, h):
    out = h.parent.parent / "outside"; write(out / "s.txt", "outside"); symlink(out, h / "Documents/way", True); symlink(h / ".ssh", h / "Documents/keys", True); symlink(h / "AppData/Roaming/a.txt", h / "Desktop/p"); symlink(h / "Documents/site", h / "Desktop/site", True)
    for n in ("..", ".", "a/b", "", "../AppData", "x" * 300, "note.txt:Zone.Identifier", "a\\b", "AppData::$INDEX_ALLOCATION"): no(c.look, n)
    for p in ("Documents/way/s.txt", "Documents/keys/id_rsa", "Desktop/site/index.html"): no(c.node, p)      # through a link: only Linux follows them, inside the cage
    no(c.read, "Desktop/p"); assert "outside" not in c.link("Documents/way"), c.link("Documents/way"); assert not WIN or c.link("Documents/keys") == "/home/me/.ssh" and c.link("Desktop/site") == "/home/me/Documents/site"
    for to in ("/etc/passwd", "../.ssh/id_rsa", "../../../etc", "/home/me/AppData", "../AppData/Roaming"): no(c.ln, to, "Desktop/evil", why=errno.EPERM); assert not os.path.lexists(h / "Desktop/evil"), to
    c.ln("../Documents/site", "Desktop/fine"); assert c.link("Desktop/fine") == "../Documents/site"; no(lambda: c.ask(13, 1, struct.pack("<Q", c.node("Desktop/note.txt")) + b"x\0"), why=errno.EPERM); no(lambda: c.ask(22, 1, struct.pack("<II", 100, 0) + b"user.x\0"), why=38)
    write(h / "Documents/sub/deep/f", "f"); n = c.node("Documents/sub/deep"); shutil.rmtree(h / "Documents/sub/deep"); symlink(h / ".ssh", h / "Documents/sub/deep", True); no(c.look, "id_rsa", n)      # a folder that turned into a link
    for bad in (struct.pack("<QQIIQII", 99999, 0, 4096, 0, 0, 0, 0), struct.pack("<QQIIQII", 2 ** 64 - 1, 0, 2 ** 31, 0, 0, 0, 0)): no(lambda: c.ask(15, 1, bad)); no(lambda: c.ask(28, 1, bad))
    r = random.Random(5); t = c.node("Desktop/note.txt")
    for _ in range(3000):      # nonsense must not bring it down
        op = r.choice([1, 3, 4, 5, 6, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 20, 21, 22, 23, 25, 27, 28, 29, 35, 37, 39, 40, 43, 44, 45, 46, 99]); body = bytes(r.choice([0, 0, 0, 1, 255, 47, 46, r.randrange(256)]) for _ in range(r.choice([0, 1, 7, 8, 16, 24, 40, 88, 200])))
        try: c.ask(op, r.choice([0, 1, 2, 3, t, r.randrange(1 << 40)]), body)
        except Refused: pass
    assert (out / "s.txt").read_text() == "outside" and (h / ".ssh/id_rsa").read_text() == "secret" and (h / ".gitconfig").read_text() == "z" and (h / "AppData/Roaming/a.txt").read_text() == "app"
@windows
def windows_own_ways(c, h):
    short = lambda p: cmd(f'for %I in ("{p}") do @echo %~snxI').strip()
    for p in (".ssh", ".gitconfig", "Documents/site/.git", "Documents/site/.env", "Documents/Outlook Files", "Desktop/Program.lnk"):
        s = short(h / p)
        if "~" not in s: print("      (no short names on this disk)"); break
        up = p.rpartition("/")[0]; at = f"{up}/{s}".strip("/"); no(c.node, at); no(c.create, at, b"evil"); c.create("Desktop/evil.txt", b"evil"); no(c.mv, "Desktop/evil.txt", at); c.rm("Desktop/evil.txt"); assert (h / p).exists(), p
    for n in ("NUL", "aux.txt", "a.", "a ", "a?b", "a*b", "x\x01"): no(c.create, "Desktop/" + n, why=errno.EINVAL); assert not c.exists("Desktop/" + n), n
    c.create("Desktop/ünï çødé 日本.txt", b"u"); assert (h / "Desktop/ünï çødé 日本.txt").read_text() == "u" and c.read("Desktop/ÜNÏ çødé 日本.TXT") == b"u"; c.mv("Desktop/note.txt", "Desktop/NOTE.txt"); assert "NOTE.txt" in os.listdir(h / "Desktop") and c.read("Desktop/NOTE.txt") == b"note"
    c.create("Desktop/desktop.\u0131n\u0131", b"evil"); assert not any(x.lower() == "desktop.ini" for x in os.listdir(h / "Desktop"))
    import ctypes; k = ctypes.windll.kernel32; k.CreateFileW.restype = ctypes.c_void_p; k.CreateFileW.argtypes = [ctypes.c_wchar_p] + [ctypes.c_uint32] * 2 + [ctypes.c_void_p] + [ctypes.c_uint32] * 2 + [ctypes.c_void_p]; k.CloseHandle.argtypes = [ctypes.c_void_p]
    f = k.CreateFileW(str(h / "Documents/site/index.html"), 0xC0000000, 0, None, 3, 0, None); no(c.read, "Documents/site/index.html", why=errno.EBUSY); no(c.rm, "Documents/site/index.html", why=errno.EBUSY); k.CloseHandle(f); assert c.read("Documents/site/index.html") == b"<h1>hi</h1>"      # a program on the PC has it to itself
    n, fh = c.open("Documents/site/index.html"); c.mv("Documents/site/index.html", "Documents/site/other.html"); c.create("Documents/site/index.html", b"2"); assert c.ask(15, n, struct.pack("<QQIIQII", fh, 0, 100, 0, 0, 0, 0)) == b"<h1>hi</h1>"; c.rm("Documents/site/other.html"); c.shut(n, fh)
    c.mkdir("Documents/a"); c.create("Documents/a/x", b"x"); n, fh = c.open("Documents/a/x"); threading.Timer(0.1, lambda: c.p.poll()).start(); c.shut(n, fh); c.mv("Documents/a", "Documents/b"); assert (h / "Documents/b/x").read_text() == "x"
@windows
def other_folders(c, h):
    top = Path(tempfile.mkdtemp(prefix="files-", dir="C:/")); away = top / "Projects"; write(away / "p.txt", "p"); write(away / ".env", "K=1"); r = c.place(away); assert r["placed"] == "/home/me/Projects", r; assert "Projects" in c.ls() and c.read("Projects/p.txt") == b"p"; no(c.read, "Projects/.env", why=errno.EACCES)
    c.write("Projects/p.txt", b"q"); c.create("Projects/n.txt", b"n"); assert (away / "p.txt").read_text() == "q" and (away / "n.txt").read_text() == "n"; c.mv("Projects/n.txt", "Desktop/n.txt"); assert (h / "Desktop/n.txt").read_text() == "n" and not (away / "n.txt").exists(); assert c.where(away / "p.txt") == "/home/me/Projects/p.txt"
    no(c.rmdir, "Projects"); no(c.mv, "Projects", "Desktop/x"); c.rm("Projects/p.txt"); x = c.changes()[0]; c.cmd("undo", str(x["id"])); c.until(lambda: (away / "p.txt").exists()); assert c.place(away)["placed"] == "/home/me/Projects"
    for bad in (h / "AppData", h / "AppData/Roaming", h, h.parent, h.parent / "other", Path("C:/Windows"), Path("C:/"), Path("C:/Program Files"), h / "nothing"): assert c.place(bad)["placed"] is None, bad
    c.cmd("unplace", "Projects"); c.until(lambda: not c.said("places")[-1]["places"]); assert not c.exists("Projects") and (away / "p.txt").exists(); shutil.rmtree(top, ignore_errors=True)
@case
def photos(c, h):
    b = PHOTO.read_bytes(); write(h / "Pictures/p.jpg", b); write(h / "Pictures/p.dat", b); d = c.read("Pictures/p.jpg"); assert len(d) == len(b) and d != b and c.read("Pictures/p.dat") == d
    i = d.find(b"Exif\0\0") + 6; o = ">" if d[i:i + 1] == b"M" else "<"; at = i + struct.unpack_from(o + "I", d, i + 4)[0]; tags = [struct.unpack_from(o + "H", d, at + 2 + k * 12)[0] for k in range(struct.unpack_from(o + "H", d, at)[0])]; assert 0x8825 not in tags and tags
    i = b.find(b"Exif\0\0") + 6; at = i + struct.unpack_from(o + "I", b, i + 4)[0]; g = {struct.unpack_from(o + "H", b, at + 2 + k * 12)[0]: struct.unpack_from(o + "I", b, at + 10 + k * 12)[0] for k in range(struct.unpack_from(o + "H", b, at)[0])}[0x8825] + i; assert b[g:g + 60].strip(b"\0") and not d[g:g + 60].strip(b"\0"); assert (h / "Pictures/p.jpg").read_bytes() == b
@windows
def where_files_are(c, h):
    assert c.where(h / "Desktop/note.txt") == "/home/me/Desktop/note.txt" and c.where(h) == "/home/me"
    for p in ("AppData", ".ssh", ".ssh/id_rsa", "Documents/site/.env", "Documents/about.txt", "nothing"): assert c.where(h / p) is None, p
    assert c.where("C:\\Windows\\win.ini" if WIN else "/etc/hosts") is None and c.where(str(h) + "/Desktop/../../../x") is None
@windows
def one_after_the_other(c, h):
    state = h.parent.parent / "state"; r = subprocess.run([*PROGRAM, "filter", str(state), str(h), "1", "1", sys.executable, "-c", "0"], stdin=subprocess.DEVNULL, capture_output=True, text=True); assert r.returncode == 1 and "Another" in r.stderr, r
    c.cmd("stay"); time.sleep(0.2); c.p.stdin.close(); time.sleep(0.3); assert c.p.poll() is None and c.read("Desktop/note.txt") == b"note"; d = Cage(h, state); assert c.p.wait(5) == 0 and d.read("Desktop/note.txt") == b"note"; d.end(); c.over = True
@case
def ends_with_the_cage(c, h): c.s.close(); assert c.p.wait(8) == 0; c.over = True
@case
def many_at_once(c, h):
    r = random.Random(1); there = {}; c.mkdir("Documents/work")
    for i in range(1200):
        n = f"Documents/work/f{r.randrange(40)}"; b = bytes(r.randrange(256) for _ in range(r.randrange(200))); k = r.random()
        if n not in there: c.create(n, b); there[n] = b
        elif k < 0.4: c.write(n, b); there[n] = b
        elif k < 0.6: c.rm(n); del there[n]
        elif k < 0.8: m = f"Documents/work/f{r.randrange(40)}"; c.mv(n, m); there[m] = there.pop(n) if m != n else there[n]
        else: assert c.read(n) == there[n]
    assert {f"Documents/work/{f.name}": f.read_bytes() for f in (h / "Documents/work").iterdir()} == there and c.ls("Documents/work") == sorted(k.rpartition("/")[2] for k in there)
@case
def how_fast(c, h):
    d = h / "Documents/many"; d.mkdir()
    for i in range(1500): (d / f"f{i}.txt").write_text(f"line {i}\n" * 40)
    def timed(f, n): t = time.perf_counter(); f(); return (time.perf_counter() - t) / n * 1e6
    up = c.node("Documents/many"); print(f"      a question that needs no disk {timed(lambda: [no(c.ask, 20, 1, bytes(16)) for i in range(1500)], 1500):.0f} us; a name looked up {timed(lambda: [c.look(f'f{i}.txt', up) for i in range(1500)], 1500):.0f} us; not there {timed(lambda: [no(c.look, f'g{i}', up) for i in range(1500)], 1500):.0f} us; opened, read and closed {timed(lambda: [c.read(f'Documents/many/f{i}.txt') for i in range(500)], 500):.0f} us; and again {timed(lambda: [c.read(f'Documents/many/f{i}.txt') for i in range(500)], 500):.0f} us; listed {timed(lambda: c.ls('Documents/many'), 1500):.1f} us a name")
    c.create("Documents/big", b"x" * (1 << 20)); n, fh = c.open("Documents/big", 2); mb = b"y" * (1 << 20)
    print(f"      writes {200 / (timed(lambda: [c.ask(16, n, struct.pack('<QQIIQII', fh, i << 20, 1 << 20, 0, 0, 1, 0) + mb) for i in range(200)], 1) / 1e6):.0f} MB/s, reads {200 / (timed(lambda: [c.ask(15, n, struct.pack('<QQIIQII', fh, i << 20, 1 << 20, 0, 0, 0, 0)) for i in range(200)], 1) / 1e6):.0f} MB/s (with this test's own share)"); c.shut(n, fh)

if sys.argv[1] == "--cage":      # does what is written to FILE, a line each: read PATH | write PATH TEXT | rm PATH | mv PATH PATH | end, and says in FILE.out how it went
    c = Cage.__new__(Cage); c.n, c.lock, c.s = 0, threading.Lock(), Pipe(); open(sys.argv[2], "a").close(); f = open(sys.argv[2], encoding="utf-8"); f.seek(0, 2); c.begin()
    while True:
        if not (l := f.readline()): time.sleep(0.05); continue
        w = l.rstrip("\n").split("\t")
        if w[0] == "end": os._exit(0)
        try: r = c.read(w[1]).decode() if w[0] == "read" else c.rm(w[1]) if w[0] == "rm" else c.mv(w[1], w[2]) if w[0] == "mv" else (c.write if c.exists(w[1]) else c.create)(w[1], w[2].encode())
        except Refused as e: r = f"refused {e.args[0]}"
        with open(sys.argv[2] + ".out", "a", encoding="utf-8") as o: o.write(f"{w[0]} {w[1]}: {r}\n")
bad = 0
for f in CASES:
    if len(sys.argv) > 2 and f.__name__ not in sys.argv[2:]: continue
    top, h = a_home(); t = time.time(); c = None
    try: c = Cage(h, top / "state"); f(c, h); hasattr(c, "over") or c.end(); print(f"PASS  {f.__name__.replace('_', ' ')}  {time.time() - t:.1f} s", flush=True)
    except (AssertionError, Refused, OSError, SystemExit, subprocess.TimeoutExpired) as e:
        import traceback; bad = 1; print(f"FAIL  {f.__name__}", flush=True); traceback.print_exc(limit=-3); c and (print(c.err[-1500:]), c.p.kill())
    shutil.rmtree(top, ignore_errors=True)
sys.exit(bad)
