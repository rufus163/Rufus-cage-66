#!/usr/bin/env python3
"""Tests app/files.c.   files_test.py PROGRAM [CASE...]      or, for test/ui.sh, as the other end of the pipe:   files_test.py --cage FILE
A made-up home folder stands for the Mac. The cage's Linux is played by this script: it speaks FUSE to the program by itself, so
that it runs on a Mac too, and can ask for things that a well-behaved Linux never would."""
import errno, json, os, random, shutil, struct, subprocess, sys, tempfile, threading, time, unicodedata
from pathlib import Path

PROGRAM, MAC, HERE = os.path.abspath(sys.argv[-1] if sys.argv[1] == "--cage" else sys.argv[1]), sys.platform == "darwin", Path(__file__).resolve().parent
SERIAL = subprocess.run("ioreg -rd1 -c IOPlatformExpertDevice | awk -F'\"' '/IOPlatformSerialNumber/{print $4}'", shell=True, capture_output=True, text=True).stdout.strip() if MAC else "C02XQ1Z9TEST"
class Refused(Exception): pass
class Cage:
    """The other end of the pipe"""
    def __init__(self, home, state):
        self.home, self.news, self.n, self.lock = home, [], 0, threading.Lock(); r1, w1 = os.pipe(); r2, w2 = os.pipe()      # requests; answers
        relay = f"cat <&{r1} & exec cat >&{w2}"
        self.p = subprocess.Popen([PROGRAM, str(state), "501", "1000", "/bin/bash", "-c", relay], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, pass_fds=(r1, w2),
            env={"HOME": str(home), "PATH": "/usr/bin:/bin", "TEST_SERIAL": SERIAL, "ASAN_OPTIONS": "detect_leaks=0"})
        os.close(r1); os.close(w2); self.err = ""
        threading.Thread(target=self._hear, daemon=True).start(); threading.Thread(target=self._err, daemon=True).start(); self.begin(w1, r2); self.until(lambda: self.said("mounted"))
    def begin(self, to, of): self.to, self.of = to, of; self.ask(26, 0, struct.pack("<IIII", 7, 41, 1 << 20, 0xffffffff))
    def _hear(self):
        for l in self.p.stdout: self.news.append(json.loads(l))
    def _err(self): self.err = self.p.stderr.read()
    def said(self, k): return [n for n in self.news if k in n]
    def until(self, f, t=6):
        end = time.time() + t
        while time.time() < end:
            if v := f(): return v
            time.sleep(0.02)
        raise AssertionError("waited too long: " + json.dumps(self.news[-4:]))
    def cmd(self, *w): self.p.stdin.write("\t".join(w) + "\n"); self.p.stdin.flush()
    def _read(self, n):
        b = b""
        while len(b) < n:
            c = os.read(self.of, n - len(b))
            if not c and not hasattr(self, "p"): sys.exit()
            if not c: raise SystemExit(f"CRASH, or it ended: {self.p.wait(5)} {self.err[-3000:]}")
            b += c
        return b
    def ask(self, op, node, body=b""):
        with self.lock:
            self.n += 2; b = struct.pack("<IIQQIIII", 40 + len(body), op, self.n, node, 501, 1000, 1, 0) + body
            while b: b = b[os.write(self.to, b):]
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
    def up(self, path): a, _, b = path.rpartition("/"); return self.node(a), b
    def ls(self, path=""):
        n = self.node(path); fh = struct.unpack_from("<Q", self.ask(27, n, struct.pack("<II", 0, 0)))[0]; out, at = [], 0
        while d := self.ask(28, n, struct.pack("<QQIIQII", fh, at, 4096, 0, 0, 0, 0)):
            i = 0
            while i < len(d): ino, at, l, kind = struct.unpack_from("<QQII", d, i); out.append(d[i + 24:i + 24 + l].decode()); i += (24 + l + 7) // 8 * 8
        self.ask(29, n, struct.pack("<QIIQ", fh, 0, 0, 0)); return sorted(set(out) - {".", ".."})
    def read(self, path):
        n = self.node(path); fh = struct.unpack_from("<Q", self.ask(14, n, struct.pack("<II", 0, 0)))[0]; out = b""
        while d := self.ask(15, n, struct.pack("<QQIIQII", fh, len(out), 65536, 0, 0, 0, 0)): out += d
        self.ask(18, n, struct.pack("<QIIQ", fh, 0, 0, 0)); return out
    def _put(self, n, fh, b, off=0): self.ask(16, n, struct.pack("<QQIIQII", fh, off, len(b), 0, 0, 1, 0) + b); self.ask(18, n, struct.pack("<QIIQ", fh, 0, 0, 0))
    def write(self, path, b, off=0, trunc=True):
        n = self.node(path); fh = struct.unpack_from("<Q", self.ask(14, n, struct.pack("<II", 1 | (0o1000 if trunc else 0), 0)))[0]; self._put(n, fh, b, off)
    def create(self, path, b=b"new", mode=0o644):
        n, name = self.up(path); d = self.ask(35, n, struct.pack("<IIII", 0o102, 0o100000 | mode, 0, 0) + name.encode() + b"\0"); self._put(struct.unpack_from("<Q", d)[0], struct.unpack_from("<Q", d, 128)[0], b)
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
    def end(self): self.p.stdin.close(); assert self.p.wait(5) == 0, self.err; os.close(self.to); os.close(self.of); assert "Sanitizer" not in self.err and "runtime error" not in self.err, self.err
def no(f, *a, why=None):
    try: r = f(*a)
    except Refused as e: assert why is None or e.args[0] in (why if isinstance(why, tuple) else (why,)), f"refused with {e.args[0]}, not {why}"; return
    raise AssertionError(f"{a} was allowed: {str(r)[:80]}")
CASES = []
def case(f): CASES.append(f); return f
def write(p, b, mode=0o644): p.parent.mkdir(parents=True, exist_ok=True); p.write_bytes(b if isinstance(b, bytes) else b.encode()); p.chmod(mode)
def a_home():
    top = Path(os.path.realpath(tempfile.mkdtemp(prefix="files-"))); h = top / "Users/someone"
    for f, t in {"Desktop/note.txt": "note", "Documents/site/index.html": "<h1>hi</h1>", "Documents/site/.env": "KEY=1", "Documents/site/.git/HEAD": "ref", "Documents/site/.git/config": "[core]", "Documents/site/.vscode/tasks.json": "{}", "Documents/site/node_modules/x/a.js": "1",
        "Documents/.DS_Store": "x", "Downloads/old.pdf": "%PDF", "Library/Preferences/a.plist": "plist", "Library/Mobile Documents/com~apple~CloudDocs/Cloudy/c.txt": "cloud", ".ssh/id_rsa": "secret", ".zshrc": "z", "Applications/x": "x", "Documents/about.txt": f"Serial Number: {SERIAL}\n",
        "Pictures/Photos Library.photoslibrary/database/p.sqlite": "x", "Documents/keys.txt": "my key is ghp_" + "aB3dE5fG7h" * 3 + "iJ9kLm\n"}.items(): write(h / f, t)
    return top, h

@case
def what_is_there(c, h):
    assert c.ls() == ["Desktop", "Documents", "Downloads", "Pictures", "iCloud Drive"], c.ls(); assert c.ls("Documents") == ["about.txt", "keys.txt", "site"], c.ls("Documents"); assert c.ls("Pictures") == []
    assert c.ls("Documents/site") == [".env", ".git", ".vscode", "index.html"]; assert c.read("iCloud Drive/Cloudy/c.txt") == b"cloud"; assert c.read("Documents/site/.vscode/tasks.json") == b"{}"
    for n in ("Library", "library", "LIBRARY", "Applications", ".ssh", ".SSH", ".\u017f\u017fh", ".zshrc", ".zsh\u200brc", "Lib\u200brary", ".Trash", unicodedata.normalize("NFD", "L\u0131brary")): assert not c.exists(n), n
    assert not c.exists("Documents/site/node_modules") and not c.exists("Documents/.DS_Store") and not c.exists("Pictures/Photos Library.photoslibrary")
@case
def locked_until_you_say_so(c, h):
    for f in ("Documents/site/.env", "Documents/site/.git", "Documents/about.txt", "Documents/keys.txt"): c.look(f.rpartition("/")[2], c.node(f.rpartition("/")[0]))
    no(c.read, "Documents/site/.env", why=errno.EACCES); no(c.ls, "Documents/site/.git", why=errno.EACCES); no(c.read, "Documents/site/.git/HEAD", why=errno.EACCES); no(c.read, "Documents/about.txt", why=errno.EACCES); no(c.read, "Documents/keys.txt", why=errno.EACCES)
    no(c.write, "Documents/site/.env", b"x"); no(c.rm, "Documents/site/.env"); no(c.mv, "Documents/site/.env", "Documents/site/env.txt"); assert (h / "Documents/site/.env").read_text() == "KEY=1"
    c.until(lambda: {"Documents/site/.env", "Documents/site/.git", "Documents/about.txt", "Documents/keys.txt"} <= set(c.held())); assert "serial" in c.held()["Documents/about.txt"]["why"]
    c.cmd("share", "My Mac", "Documents/site/.env"); c.until(lambda: "Documents/site/.env" in c.said("held")[-1]["shared"]); assert c.read("Documents/site/.env") == b"KEY=1"; c.cmd("unshare", "Documents/site/.env"); c.until(lambda: not c.said("held")[-1]["shared"]); no(c.read, "Documents/site/.env")
@case
def straight_into_your_files(c, h):
    c.write("Documents/site/index.html", b"<h1>new</h1>"); assert (h / "Documents/site/index.html").read_bytes() == b"<h1>new</h1>"; c.create("Documents/site/a.txt", b"made"); assert (h / "Documents/site/a.txt").read_text() == "made" and (h / "Documents/site/a.txt").stat().st_mode & 0o777 == 0o644
    c.mkdir("Documents/site/x"); c.create("Documents/site/x/b", b"1", 0o777); assert (h / "Documents/site/x/b").stat().st_mode & 0o777 == 0o755; c.mv("Documents/site/x/b", "Desktop/b"); assert (h / "Desktop/b").read_text() == "1"
    c.create("iCloud Drive/Cloudy/d.txt", b"d"); assert (h / "Library/Mobile Documents/com~apple~CloudDocs/Cloudy/d.txt").read_text() == "d"; write(h / "Desktop/yours.txt", "yours"); assert c.read("Desktop/yours.txt") == b"yours"
    c.create("Downloads/report.pdf.crdownload", b"%PDF-1"); c.mv("Downloads/report.pdf.crdownload", "Downloads/report.pdf"); assert c.until(lambda: c.said("saved"))[-1]["saved"] == str(h / "Downloads/report.pdf") and len(c.said("saved")) == 1
    if MAC: q = subprocess.run(["xattr", "-p", "com.apple.quarantine", str(h / "Downloads/report.pdf")], capture_output=True, text=True).stdout; assert "Claude Cage" in q, q
@case
def undo(c, h):
    c.write("Documents/site/index.html", b"one"); c.write("Documents/site/index.html", b"two"); c.rm("Desktop/note.txt"); c.rm("Downloads/old.pdf"); log = c.changes(); assert [x["what"] for x in log] == ["deleted", "deleted", "changed"], log
    for x in log: c.cmd("undo", "My Mac", str(x["id"]))
    c.until(lambda: (h / "Documents/site/index.html").read_text() == "<h1>hi</h1>" and (h / "Desktop/note.txt").exists() and (h / "Downloads/old.pdf").exists()); t = str(int(time.time() * 1000)); time.sleep(0.01)
    write(h / "Desktop/dir/.DS_Store", "x"); write(h / "Desktop/dir/in.txt", "in"); c.rm("Desktop/dir/in.txt"); c.rmdir("Desktop/dir"); assert not (h / "Desktop/dir").exists(); c.mv("Desktop/note.txt", "Documents/note2.txt"); c.cmd("undo-since", "My Mac", t)
    c.until(lambda: (h / "Desktop/dir/in.txt").exists() and (h / "Desktop/dir/.DS_Store").exists() and (h / "Desktop/note.txt").exists() and not (h / "Documents/note2.txt").exists()); assert not c.said("error"), c.said("error")
    c.create("Desktop/both.txt", b"from Claude"); time.sleep(0.02); write(h / "Desktop/both.txt", "and then yours"); c.rm("Desktop/both.txt"); c.rm("Desktop/note.txt"); x = c.changes()[:2]; assert [i["file"] for i in x] == ["Desktop/note.txt", "Desktop/both.txt"], x      # you worked on it in between
    for i in x: c.cmd("undo", str(i["id"]))
    c.until(lambda: (h / "Desktop/both.txt").exists() and (h / "Desktop/both.txt").read_text() == "and then yours" and (h / "Desktop/note.txt").exists())
@case
def its_own_versions(c, h):
    c.mkdir("Documents/site/node_modules"); c.create("Documents/site/node_modules/l.js", b"linux"); assert c.ls("Documents/site/node_modules") == ["l.js"] and os.listdir(h / "Documents/site/node_modules") == ["x"]
    c.create("Documents/site/.vscode/settings.json", b"{1}"); c.write("Documents/site/.vscode/tasks.json", b"run"); assert c.read("Documents/site/.vscode/tasks.json") == b"run" and (h / "Documents/site/.vscode/tasks.json").read_text() == "{}" and not (h / "Documents/site/.vscode/settings.json").exists()
    c.until(lambda: c.held().get("Documents/site/.vscode/tasks.json", {}).get("claude")); c.cmd("apply", "My Mac", "Documents/site/.vscode/tasks.json"); c.until(lambda: (h / "Documents/site/.vscode/tasks.json").read_text() == "run")
    c.create(".claude-thing", b"x"); assert not (h / ".claude-thing").exists() and c.read(".claude-thing") == b"x"
    c.create("Documents/.env", b"A=1"); assert (h / "Documents/.env").read_text() == "A=1" and c.read("Documents/.env") == b"A=1"; write(h / "Documents/.env", "A=mine"); no(c.read, "Documents/.env", why=errno.EACCES)
@case
def no_way_around(c, h):
    out = h.parent.parent / "outside"; write(out / "s.txt", "outside"); os.symlink(out, h / "Documents/way"); os.symlink(h / ".ssh", h / "Documents/keys"); os.symlink(h / "Library/Preferences/a.plist", h / "Desktop/p"); os.symlink(h / "Documents/site", h / "Desktop/site")
    for n in ("..", ".", "a/b", "", "../Library", "x" * 300): no(c.look, n)
    for p in ("Documents/way/s.txt", "Documents/keys/id_rsa", "Desktop/site/index.html"): no(c.node, p)      # through a link: only Linux follows them, inside the cage
    no(c.read, "Desktop/p"); assert c.link("Desktop/site") == "/home/me/Documents/site"; assert c.link("Documents/keys") == "/home/me/.ssh"
    for to in ("/etc/passwd", "../.ssh/id_rsa", "../../../etc", "/home/me/Library", "../Library/Preferences"): no(c.ln, to, "Desktop/evil", why=errno.EPERM); assert not os.path.lexists(h / "Desktop/evil"), to
    c.ln("../Documents/site", "Desktop/fine"); assert os.readlink(h / "Desktop/fine") == "../Documents/site"; no(lambda: c.ask(13, 1, struct.pack("<Q", c.node("Desktop/note.txt")) + b"x\0"), why=errno.EPERM); no(lambda: c.ask(22, 1, struct.pack("<II", 100, 0) + b"user.x\0"), why=38)
    write(h / "Documents/sub/deep/f", "f"); n = c.node("Documents/sub/deep"); shutil.rmtree(h / "Documents/sub/deep"); os.symlink(h / ".ssh", h / "Documents/sub/deep"); no(c.look, "id_rsa", n)      # a folder that turned into a link
    for bad in (struct.pack("<QQIIQII", 99999, 0, 4096, 0, 0, 0, 0), struct.pack("<QQIIQII", 2 ** 64 - 1, 0, 2 ** 31, 0, 0, 0, 0)): no(lambda: c.ask(15, 1, bad)); no(lambda: c.ask(28, 1, bad))
    r = random.Random(5)
    for _ in range(3000):      # nonsense must not bring it down
        op = r.choice([1, 3, 4, 5, 6, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 20, 21, 22, 23, 25, 27, 28, 29, 35, 37, 39, 40, 43, 44, 45, 46, 99]); body = bytes(r.choice([0, 0, 0, 1, 255, 47, 46, r.randrange(256)]) for _ in range(r.choice([0, 1, 7, 8, 16, 24, 40, 88, 200])))
        try: c.ask(op, r.choice([0, 1, 2, 3, r.randrange(1 << 40)]), body)
        except Refused: pass
    assert (out / "s.txt").read_text() == "outside" and (h / ".ssh/id_rsa").read_text() == "secret" and (h / ".zshrc").read_text() == "z"
@case
def photos(c, h):
    b = (HERE / "photo.jpg").read_bytes(); write(h / "Pictures/p.jpg", b); d = c.read("Pictures/p.jpg"); assert len(d) == len(b) and d != b
    i = d.find(b"Exif\0\0") + 6; big = d[i:i + 1] == b"M"; o = ">" if big else "<"; at = i + struct.unpack_from(o + "I", d, i + 4)[0]; tags = {struct.unpack_from(o + "HHII", d, at + 2 + k * 12)[0]: struct.unpack_from(o + "HHII", d, at + 2 + k * 12)[3] for k in range(struct.unpack_from(o + "H", d, at)[0])}
    g = i + tags[0x8825]; assert struct.unpack_from(o + "H", d, g)[0] == 0 and struct.unpack_from(o + "H", b, g)[0] > 0; assert (h / "Pictures/p.jpg").read_bytes() == b
@case
def where_files_are(c, h):
    assert c.where(h / "Desktop/note.txt") == "/home/me/Desktop/note.txt" and c.where(h) == "/home/me" and c.where(h / "Library/Mobile Documents/com~apple~CloudDocs/Cloudy") == "/home/me/iCloud Drive/Cloudy"
    for p in ("Library", ".ssh", ".ssh/id_rsa", "Documents/site/.env", "Documents/about.txt", "nothing"): assert c.where(h / p) is None, p
    assert c.where("/etc/hosts") is None and c.where(str(h) + "/Desktop/../../../x") is None
@case
def one_after_the_other(c, h):
    state = h.parent.parent / "state"; p = lambda: subprocess.run([PROGRAM, str(state), "1", "1", "/bin/cat"], stdin=subprocess.DEVNULL, capture_output=True, text=True, env={"HOME": str(h), "PATH": "/usr/bin:/bin", "ASAN_OPTIONS": "detect_leaks=0"}); r = p(); assert r.returncode == 1 and "Another" in r.stderr
    c.cmd("stay"); time.sleep(0.2); c.p.stdin.close(); time.sleep(0.3); assert c.p.poll() is None and c.read("Desktop/note.txt") == b"note"; d = Cage(h, state); assert c.p.wait(3) == 0 and d.read("Desktop/note.txt") == b"note"; d.end(); os.close(c.to); os.close(c.of); c.over = True
@case
def ends_with_the_cage(c, h): os.close(c.to); assert c.p.wait(5) == 0; os.close(c.of); c.over = True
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

if sys.argv[1] == "--cage":      # does what is written to FILE, a line each: read PATH | write PATH TEXT | rm PATH, and says in FILE.out how it went
    c = Cage.__new__(Cage); c.n, c.lock = 0, threading.Lock(); c.begin(1, 0); f = open(sys.argv[2]); f.seek(0, 2); parent = os.getppid()
    while os.getppid() == parent:
        if not (l := f.readline()): time.sleep(0.05); continue
        w = l.rstrip("\n").split("\t")
        try: r = c.read(w[1]).decode() if w[0] == "read" else c.rm(w[1]) if w[0] == "rm" else (c.write if c.exists(w[1]) else c.create)(w[1], w[2].encode())
        except Refused as e: r = f"refused {e.args[0]}"
        with open(sys.argv[2] + ".out", "a") as o: o.write(f"{w[0]} {w[1]}: {r}\n")
    sys.exit()
bad = 0
for f in CASES:
    if len(sys.argv) > 2 and f.__name__ not in sys.argv[2:]: continue
    top, h = a_home(); c = Cage(h, top / "state"); t = time.time()
    try: f(c, h); hasattr(c, "over") or c.end(); print(f"PASS  {f.__name__.replace('_', ' ')}  {time.time() - t:.1f} s", flush=True)
    except (AssertionError, Refused, OSError, SystemExit) as e:
        import traceback; bad = 1; print(f"FAIL  {f.__name__}", flush=True); traceback.print_exc(limit=-3); c.p.kill()
    shutil.rmtree(top, ignore_errors=True)
sys.exit(bad)
