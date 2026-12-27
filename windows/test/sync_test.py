#!/usr/bin/env python3
"""Tests app/Sync.cs; the twin of ../../macos/test/sync_test.py.   sync_test.py PROGRAM [cases | fuzz SECONDS SEED | all]
A home folder with a project stands for yours, SHARED/Projects/NAME for what Claude sees."""
import hashlib, json, os, random, shutil, subprocess, sys, tempfile, time
from pathlib import Path

PROGRAM, WINDOWS = os.path.abspath(sys.argv[1]), os.name == "nt"
BEGIN = [PROGRAM, "layer"] if WINDOWS else [PROGRAM]
class PC:
    def __init__(self, name="App"):
        self.top = Path(os.path.realpath(tempfile.mkdtemp(prefix="sync-"))); self.home = self.top / "Users/someone"; self.shared = self.top / "Shared/cage"; self.state = self.top / "state"
        self.mine = self.home / "Code" / name; self.copy = self.shared / "Projects" / name; self.name = name
        for d in (self.mine, self.shared): d.mkdir(parents=True)
    def run(self, *a, ok=True):
        p = subprocess.run([*BEGIN, str(self.state), str(self.shared), *map(str, a)], capture_output=True, encoding="utf-8", env=self.env(), timeout=60)
        if "Exception" in p.stderr or p.returncode < 0 or p.returncode > 9: raise SystemExit(f"CRASH {a}: {p.returncode} {p.stderr[-3000:]}")
        if ok and p.returncode: raise AssertionError(f"{a}: {p.stderr}")
        return p
    def env(self): return {**os.environ, "CAGE_TEST_HOME": str(self.home)}
    def add(self): self.run("add", self.mine); return self
    def sync(self): self.run("sync")
    def info(self): return next(j for l in self.run("list").stdout.splitlines() if (j := json.loads(l)).get("project") == self.name)
    def log(self): return json.loads(self.run("log", self.name).stdout)["changes"]
    def held(self): return {h["file"]: h["why"] for h in self.info()["held"]}
    def done(self): shutil.rmtree(self.top, ignore_errors=True)
def write(p, text, x=False): p.parent.mkdir(parents=True, exist_ok=True); p.write_bytes(text if isinstance(text, bytes) else text.encode()); p.chmod(0o755 if x else 0o644)
def link(at, to): at.symlink_to(to, target_is_directory=(at.parent / to).is_dir())
def tree(p): return {str(f.relative_to(p)): (os.readlink(f) if f.is_symlink() else f.read_bytes()) for f in sorted(p.rglob("*")) if f.is_symlink() or f.is_file()}
CASES = []
def case(f): CASES.append(f); return f

@case
def both_ways(m):
    write(m.mine / "a.txt", "one"); write(m.mine / "src/b é.py", "two"); write(m.mine / "run.sh", "#!/bin/sh\n", x=True); (m.mine / "empty").mkdir(); m.add()
    assert tree(m.copy) == tree(m.mine) and (m.copy / "empty").is_dir()
    write(m.copy / "a.txt", "one, by Claude"); write(m.copy / "new/deep/c.txt", "three"); m.sync(); assert (m.mine / "a.txt").read_text() == "one, by Claude" and (m.mine / "new/deep/c.txt").read_text() == "three"
    write(m.mine / "a.txt", "mine again"); (m.mine / "src/b é.py").unlink(); m.sync(); assert (m.copy / "a.txt").read_text() == "mine again" and not (m.copy / "src/b é.py").exists()
    (m.copy / "run.sh").unlink(); shutil.rmtree(m.copy / "new"); m.sync(); assert not (m.mine / "run.sh").exists() and not (m.mine / "new").exists(); assert tree(m.copy) == tree(m.mine)
@case
def times_and_rights(m):
    write(m.mine / "a", "x"); os.utime(m.mine / "a", ns=(10**18, 10**18)); m.add(); assert (m.copy / "a").stat().st_mtime_ns == 10**18
    n = len(m.log()); m.sync(); os.utime(m.mine / "a"); m.sync(); assert len(m.log()) == n, "touching is not a change"
@case
def secrets_by_name(m):
    secret = [".env", ".env.local", "prod.env", "sub/.ENV", "id_rsa", "deploy.pem", "x/credentials.json", ".git/config", ".ssh/known", ".aws/credentials", "terraform.tfstate", ".npmrc", ".zsh_history", "cert.P12"]
    fine = [".env.example", "environment.py", "keyboard.js", "src/env.ts", "monkey.txt", "gitignore", ".gitignore", "secrets.md", "public.pub"]
    if WINDOWS: secret += ["office.rdp"]
    for f in secret + fine: write(m.mine / f, "plain " + f)
    m.add(); assert set(tree(m.copy)) == set(fine), set(tree(m.copy)) ^ set(fine); held = m.held(); assert ".env" in held and ".git" in held and ".ssh" in held and "deploy.pem" in held, held
@case
def secrets_inside(m):
    A = "abcDEF0123456789" * 4
    bad = {"a.py": f'KEY = "{"AKIA" + "ABCDEFGHIJ234567"}"', "b.txt": "x\n-----BEGIN RSA PRIVATE KEY-----\nabc", "c.json": '{"private_key": "-----BEGIN PRIVATE KEY-----\\nMII"}', "d": "ghp_" + A[:36], "e.js": f"const k = 'sk-ant-api03-{A}'", "f.yml": "url: postgres://bob:hunter22x@db.host/x", "g": "AIza" + A[:35],
           "h.py": f"api_key = '{'q8Zr4TnB' * 3}1kX'", "i.txt": "x" * 1048570 + " ghp_" + A[:36], "j": "-----BEGIN PGP PRIVATE KEY BLOCK-----\n" + "x" * 80, "app.config": '<add connectionString="Server=db;User Id=app;Password=hunter22x;" />'}
    ok = {"1.py": "AKIAIOSFODNN7EXAMPLE", "2.md": "set sk-ant-... here, or sk-ant-xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx", "3.yml": "postgres://postgres:postgres@localhost/db", "4.js": "token = getToken(); password = 'changeme-changeme-changeme'", "5.txt": "-----BEGIN PUBLIC KEY-----\nabc\n-----BEGIN CERTIFICATE-----", "6.sh": 'curl "https://$USER:$PASS@host/x"; curl https://x:${TOKEN}@github.com',
          "7.css": "a:hover{color:red}", "8.py": "password = input('Your password, at least twenty characters: ')", "9.lock": '"integrity": "sha512-' + A + '=="', "10.js": "const tokenizer='abcdefghijklmnopqrstuvwxyz'"}
    for f, t in {**bad, **ok}.items(): write(m.mine / f, t)
    m.add(); got = set(tree(m.copy)); assert got == set(ok), (got - set(ok), set(ok) - got); assert set(m.held()) == set(bad)
@case
def secret_arrives_later(m):
    write(m.mine / "config.py", "KEY = os.environ['KEY']"); m.add(); write(m.mine / "config.py", "KEY = 'ghp_" + "a1B2" * 9 + "'"); m.sync(); assert "ghp_" not in (m.copy / "config.py").read_text() and "config.py" in m.held()
    write(m.copy / "config.py", "Claude's idea"); m.sync(); assert "ghp_" in (m.mine / "config.py").read_text(), "yours stays"
    both = b"".join(v if isinstance(v, bytes) else v.encode() for v in tree(m.copy).values()); assert b"ghp_" not in both and b"Claude's idea" in b"".join(tree(m.mine).values())
    write(m.mine / "config.py", "clean now"); m.sync(); assert (m.copy / "config.py").read_text() == "clean now" and "config.py" not in m.held()
@case
def share_and_unshare(m):
    write(m.mine / ".env", "A=1"); write(m.mine / "k.txt", "ghp_" + "a1B2" * 9); m.add(); m.run("share", m.name, ".env"); m.run("share", m.name, "k.txt"); assert (m.copy / ".env").read_text() == "A=1" and (m.copy / "k.txt").exists() and set(m.info()["shared"]) == {".env", "k.txt"}
    write(m.mine / ".env", "A=2"); m.sync(); assert (m.copy / ".env").read_text() == "A=2"; write(m.copy / ".env", "A=3"); m.sync(); assert (m.mine / ".env").read_text() == "A=3"
    m.run("unshare", m.name, ".env"); assert not (m.copy / ".env").exists() and (m.mine / ".env").read_text() == "A=3"; m.sync(); assert not (m.copy / ".env").exists()
@case
def tool_folders_stay_apart(m):
    write(m.mine / "node_modules/x/index.js", "mac"); write(m.mine / "target/CACHEDIR.TAG", "Signature"); write(m.mine / "target/debug/a.o", "o"); write(m.mine / "docs/target/page.md", "real"); write(m.mine / "package.json", "{}"); m.add(); assert set(tree(m.copy)) == {"package.json", "docs/target/page.md"}
    write(m.copy / "node_modules/x/index.js", "linux"); m.sync(); assert (m.mine / "node_modules/x/index.js").read_text() == "mac"
    write(m.mine / "web/a.js", "a"); m.sync(); write(m.copy / "web/node_modules/y.js", "y"); shutil.rmtree(m.mine / "web"); m.sync(); m.sync(); assert not (m.copy / "web").exists() and not (m.mine / "web").exists()
@case
def runs_by_itself(m):
    write(m.mine / ".vscode/tasks.json", "mine"); write(m.mine / ".envrc", "mine"); m.add(); assert (m.copy / ".vscode/tasks.json").read_text() == "mine"
    write(m.copy / ".vscode/tasks.json", "evil"); write(m.copy / ".envrc", "evil"); write(m.copy / "sub/.husky/pre-commit", "evil"); m.sync(); assert (m.mine / ".vscode/tasks.json").read_text() == "mine" and (m.mine / ".envrc").read_text() == "mine" and not (m.mine / "sub/.husky/pre-commit").exists(); assert ".envrc" in m.held()
    m.run("apply", m.name, ".vscode/tasks.json"); assert (m.mine / ".vscode/tasks.json").read_text() == "evil" and ".vscode/tasks.json" not in m.held(); m.run("undo", m.name, m.log()[0]["id"]); assert (m.mine / ".vscode/tasks.json").read_text() == "mine"
@case
def both_changed(m):
    write(m.mine / "a.txt", "0"); write(m.mine / "Makefile", "0"); m.add(); write(m.mine / "a.txt", "mine"); write(m.copy / "a.txt", "claude"); write(m.mine / "Makefile", "m"); write(m.copy / "Makefile", "c"); m.sync()
    want = {"a.txt": b"mine", "a (Claude’s version).txt": b"claude", "Makefile": b"m", "Makefile (Claude’s version)": b"c"}; assert tree(m.mine) == want == tree(m.copy), tree(m.mine)
    write(m.mine / "a.txt", "same"); write(m.copy / "a.txt", "same"); n = len(m.log()); m.sync(); assert len(m.log()) == n
@case
def changed_here_deleted_there(m):
    for f in "abcd": write(m.mine / f, f)
    write(m.mine / "dir/x", "x"); write(m.mine / "dir/.env", "s"); m.add(); write(m.mine / "a", "new"); (m.copy / "a").unlink(); write(m.copy / "b", "new"); (m.mine / "b").unlink(); shutil.rmtree(m.copy / "dir"); m.sync()
    assert (m.copy / "a").read_text() == "new" and (m.mine / "b").read_text() == "new" and (m.mine / "dir/.env").read_text() == "s" and not (m.mine / "dir/x").exists()
@case
def undo(m):
    write(m.mine / "a", "1"); write(m.mine / "gone", "g"); m.add(); write(m.copy / "a", "2"); m.sync(); first = m.log()[0]["id"]; write(m.copy / "a", "3"); write(m.copy / "made", "x"); (m.copy / "gone").unlink(); m.sync()
    assert [e["what"] for e in m.log()].count("changed") == 2 and all(e["undo"] for e in m.log()); m.run("undo-since", m.name, first); assert tree(m.mine) == {"a": b"1", "gone": b"g"} == tree(m.copy)
    m.run("undo", m.name, next(e["id"] for e in m.log() if e["file"] == "made")); assert (m.mine / "made").read_text() == "x", "undo can be undone"
@case
def many_deletions_wait(m):
    for i in range(60): write(m.mine / f"d{i % 5}/f{i}", str(i))
    m.add(); 
    for i in range(5): shutil.rmtree(m.copy / f"d{i}")
    m.sync(); assert len(tree(m.mine)) == 60 and m.info()["trouble"].startswith("delete\t60"); m.sync(); m.run("delete", m.name, "no"); assert len(tree(m.copy)) == 60 and not m.info()["trouble"]
    for i in range(5): shutil.rmtree(m.copy / f"d{i}")
    m.sync(); m.run("delete", m.name, "yes"); assert not tree(m.mine) and len([e for e in m.log() if e["what"] == "deleted"]) == 60
    m.run("undo-since", m.name, 0); assert len(tree(m.mine)) == 60
    for f in list(tree(m.mine))[:30]: (m.mine / f).unlink()
    m.sync(); assert len(tree(m.copy)) == 30, "your own deletions need no question"
@case
def root_gone(m):
    write(m.mine / "a", "a"); m.add(); away = m.home / "away"; m.mine.rename(away); m.sync(); assert (m.copy / "a").exists() and m.info()["trouble"] == "missing"; m.mine.mkdir(); m.sync(); assert (m.copy / "a").exists() and not (m.mine / "a").exists(), "an empty folder in its place is not it"
    m.mine.rmdir(); away.rename(m.mine); m.sync(); assert not m.info()["trouble"]; shutil.rmtree(m.copy); m.sync(); assert (m.mine / "a").exists() and m.info()["trouble"] == "copy"; m.run("copy-again", m.name); assert (m.copy / "a").exists()
@case
def links_out(m):
    treasure = m.home / "AppData/treasure"; write(treasure / "key", "top secret"); write(m.mine / "real.txt", "r"); link(m.mine / "in", "real.txt"); link(m.mine / "out", treasure); link(m.mine / "up", "../../AppData/treasure/key"); (m.mine / "d").mkdir(); link(m.mine / "d/ok", "../real.txt"); m.add()
    assert not any(os.path.lexists(m.copy / x) for x in ("in", "out", "up", "d/ok")); assert "out" in m.held()
    # the cage tries to be led out: links where folders and files were, and a link in place of the whole copy
    write(m.mine / "sub/f.txt", "f"); m.sync(); shutil.rmtree(m.copy / "sub"); link(m.copy / "sub", treasure); link(m.copy / "grab", treasure / "key"); (m.copy / "real.txt").unlink(); link(m.copy / "real.txt", treasure / "key"); m.sync(); write(m.mine / "sub/planted.txt", "p"); m.sync(); m.sync()
    assert sorted(os.listdir(treasure)) == ["key"] and (treasure / "key").read_text() == "top secret"; assert not any(b"top secret" in (v if isinstance(v, bytes) else b"") for k, v in tree(m.mine).items()) and not os.path.lexists(m.mine / "grab"); assert (m.mine / "real.txt").read_text() == "r"
    away = m.shared / "elsewhere"; m.copy.rename(away); link(m.copy, treasure); m.sync(); assert sorted(os.listdir(treasure)) == ["key"] and m.info()["trouble"] == "copy" and (m.mine / "real.txt").exists()
@case
def projects_is_a_link(m):
    write(m.mine / "a", "a"); m.add(); target = m.home / "AppData/Startup"; target.mkdir(parents=True); shutil.rmtree(m.shared / "Projects"); link(m.shared / "Projects", target); m.sync(); m.run("copy-again", m.name, ok=False); assert not os.listdir(target) and (m.mine / "a").exists()
    link(m.shared / "Uploads", target); p = m.run("put", m.mine / "a", ok=False); assert p.returncode and not os.listdir(target); link(m.shared / "Downloads", m.home / "AppData"); write(m.home / "AppData/keys", "k"); (m.home / "Downloads").mkdir(); assert m.run("take", "Downloads/keys", m.home / "Downloads", ok=False).returncode and not os.listdir(m.home / "Downloads")
@case
def refuses(m):
    write(m.home / "Documents/x/a", "a"); write(m.home / ".ssh/id", "a"); write(m.home / "AppData/Local/x", "a"); (m.home / "Code/rep/.git").mkdir(parents=True)
    for p in (m.home, m.home.parent, *(("C:\\", "C:\\Windows", "C:\\Windows\\System32\\drivers", "C:\\Program Files", "C:\\ProgramData\\x", "C:\\Users\\Public", r"\\localhost\C$\Users") if WINDOWS else ("/",)), m.home / "Documents", m.home / ".ssh", m.home / "AppData", m.home / "AppData/Local", m.shared, m.shared / "Projects", m.shared.parent, m.home / "Code/rep/.git", m.home / "nothing"): assert m.run("add", p, ok=False).returncode, p
    m.run("add", m.home / "Documents/x"); m.add(); assert m.run("add", m.home / "Code", ok=False).returncode and m.run("add", m.mine, ok=False).returncode; assert m.run("add", m.home / "Documents/x/", ok=False).returncode
@case
def same_name_twice_and_disconnect(m):
    write(m.mine / "a", "1"); m.add(); other = m.home / "Old/App"; write(other / "b", "2"); m.run("add", other); assert (m.shared / "Projects/App 2/b").exists(); write(m.copy / "claudes", "c"); m.run("remove", "App"); assert (m.mine / "a").exists() and not m.copy.exists() and len(list((m.shared / "Disconnected Projects").iterdir())) == 1
    m.add(); assert (m.copy / "a").exists()
@case
def odd_files(m):
    WINDOWS or os.mkfifo(m.mine / "pipe"); write(m.mine / "big", os.urandom(5_000_000)); write(m.mine / "zero", ""); write(m.mine / "100% ünd wéird 名", "w"); write(m.mine / ".DS_Store", "x"); write(m.mine / "._x", "x"); m.add(); assert set(tree(m.copy)) == {"big", "zero", "100% ünd wéird 名"} and tree(m.copy)["big"] == tree(m.mine)["big"]
    m.sync(); write(m.copy / "100% ünd wéird 名", "w2"); m.sync(); assert tree(m.mine)["100% ünd wéird 名"] == b"w2"; 
    if not WINDOWS:
        os.mkfifo(m.copy / "trap"); (m.copy / "big").unlink(); os.mkfifo(m.copy / "big"); m.sync(); assert (m.mine / "big").is_file()
@case
def file_becomes_folder(m):
    write(m.mine / "x", "file"); write(m.mine / "y/in", "in"); m.add(); (m.mine / "x").unlink(); write(m.mine / "x/inside", "i"); shutil.rmtree(m.mine / "y"); write(m.mine / "y", "now a file"); m.sync(); m.sync(); m.sync()
    assert (m.mine / "x/inside").read_text() == "i" and (m.mine / "y").read_text() == "now a file"
@case
def put_and_take(m):
    write(m.home / "Pictures/ä b.png", "pic"); p = m.run("put", m.home / "Pictures/ä b.png").stdout.strip(); assert p.startswith("/workspace/Uploads/") and (m.shared / p[len("/workspace/"):]).read_text() == "pic"
    write(m.shared / "Downloads/report.pdf", "r"); (m.home / "Downloads").mkdir(); a = m.run("take", "Downloads/report.pdf", m.home / "Downloads").stdout.strip(); b = m.run("take", "Downloads/report.pdf", m.home / "Downloads").stdout.strip(); assert a.endswith("/report.pdf") and b.endswith("/report 2.pdf") and Path(b).read_text() == "r"; assert m.run("take", "../../state/x", m.home / "Downloads", ok=False).returncode
@case
def serve(m):
    write(m.mine / "a", "1"); m.add(); p = subprocess.Popen([*BEGIN, str(m.state), str(m.shared), "serve"], stdin=subprocess.PIPE, stdout=subprocess.PIPE, encoding="utf-8", env=m.env()); seen = []
    def until(f, t=5):
        end = time.time() + t
        while time.time() < end:
            if f(): return True
            time.sleep(0.02)
        return False
    assert until(lambda: (seen.append(json.loads(p.stdout.readline())), "ready" in seen[-1])[1]); write(m.copy / "b", "2"); assert until(lambda: (m.mine / "b").exists()); assert not WINDOWS or m.run("sync", ok=False).returncode == 4, "one at a time"
    write(m.mine / "c", "3"); assert until(lambda: (m.copy / "c").exists()); other = m.home / "Zwei"; write(other / "z", "z"); p.stdin.write(f"add\t{other}\nadd\t{m.home}\nlog\tApp\n"); p.stdin.flush(); assert until(lambda: (m.shared / "Projects/Zwei/z").exists())
    p.stdin.close(); assert p.wait(5) == 0; out = [json.loads(l) for l in p.stdout.read().splitlines()]; assert any(j.get("added") == "Zwei" for j in out) and any("home folder" in j.get("error", "") for j in out) and any(j.get("log") for j in out) and any(j.get("what") == "created" for j in out); m.sync(); assert tree(m.mine) == tree(m.copy)

def fuzz(seconds, seed):
    """Random edits on both sides between and without syncs. Afterwards: both alike, nothing you wrote is lost, no secret is in the copy."""
    r, end, rounds = random.Random(seed), time.time() + seconds, 0
    names = ["a", "b.txt", "c.py", "Ü.md", "d", "e", ".env", "node_modules", "f.key", ".vscode"]
    while time.time() < end:
        m = PC(); stamp, settled = [0], set()
        texts = lambda root: {f.read_text(errors="replace") for f in root.rglob("*") if f.is_file() and not f.is_symlink() and (root != m.copy or "node_modules" not in f.relative_to(root).parent.parts)}      # tools make those again
        def sync():
            mine, copy = texts(m.mine), texts(m.copy); before = sorted(str(f.relative_to(m.shared)) + " " + (f.read_text() if f.is_file() and not f.is_symlink() else "") for f in m.copy.rglob("*")), sorted(str(f.relative_to(m.mine)) for f in m.mine.rglob("*")); m.sync(); now, old, there = texts(m.mine), texts(m.state / "App/old"), texts(m.copy)
            assert not (lost := mine - now - old), f"seed {seed} round {rounds}: lost from your folder: {lost}  {m.top}"
            assert not (lost := copy - settled - now - there), f"seed {seed} round {rounds}: lost from Claude's work: {lost}  {m.top}\ncopy before {before[0]}\nyours before {before[1]}"
            settled.update(now & there)
        def text(mine):
            stamp[0] += 1; t = f"{'mine' if mine else 'claude'} {stamp[0]}"
            if mine and r.random() < 0.1: t += " ghp_" + "a1B2" * 9
            return t
        def edit(root, mine):
            dirs = [root] + [d for d in root.rglob("*") if d.is_dir() and not d.is_symlink()]; d = r.choice(dirs); files = [f for f in root.rglob("*") if f.is_file() and not f.is_symlink()]; k = r.random()
            try:
                if k < 0.45: p = d / r.choice(names[:9]); p.is_dir() or write(p, text(mine))
                elif k < 0.6 and files: p = r.choice(files); write(p, text(mine))
                elif k < 0.7: (d / r.choice(names)).mkdir(exist_ok=True)
                elif k < 0.8 and files: r.choice(files).unlink()
                elif k < 0.85 and len(dirs) > 1: shutil.rmtree(r.choice(dirs[1:]))
                elif k < 0.92 and files: r.choice(files).rename(d / r.choice(names[:6]))
                elif k < 0.96 and files: os.utime(r.choice(files))
                elif not mine: link(d / f"l{r.randint(0, 3)}", r.choice(["a", "../a", "/etc/passwd", str(m.home), "../../../.."]))
            except (FileExistsError, NotADirectoryError, IsADirectoryError, FileNotFoundError, OSError): pass
        for _ in range(8): edit(m.mine, True)
        m.add(); settled.update(texts(m.mine) & texts(m.copy))
        for _ in range(r.randint(2, 6)):
            for _ in range(r.randint(1, 10)): side = r.random() < 0.5; edit(m.mine if side else m.copy, side)
            sync()
        for _ in range(4): sync()
        info = m.info(); held = set(h["file"] for h in info["held"]); copy, mine = tree(m.copy), tree(m.mine)
        assert not any(b"ghp_" in v for v in copy.values() if isinstance(v, bytes)), f"seed {seed} round {rounds}: a secret got across"
        assert not any(Path(f).name in (".env", "f.key") and b"mine" in (v if isinstance(v, bytes) else b"") and m.mine.joinpath(f).exists() and m.mine.joinpath(f).read_bytes() == v for f, v in copy.items()), "a secret name got across"
        skip = lambda f: any(f == h or f.startswith(h + "/") for h in held) or "node_modules" in f.split("/")
        a, b = {f: v for f, v in mine.items() if not skip(f)}, {f: v for f, v in copy.items() if not skip(f)}
        if not info["trouble"]: assert a == b, f"seed {seed} round {rounds}: not alike\nonly yours {[(f, v) for f, v in a.items() if b.get(f) != v][:5]}\nonly copy {[(f, v) for f, v in b.items() if a.get(f) != v][:5]}\nheld {held}\n{m.top}"
        assert not any(isinstance(v, str) and (v.startswith("/") or v == "../../../..") for v in mine.values()), "a link out of the project got to the Mac"
        rounds += 1; m.done()
    return rounds

def main():
    what = sys.argv[2] if len(sys.argv) > 2 else "all"; bad = 0
    if what in ("cases", "all"):
        for f in CASES:
            m = PC()
            try: f(m); print("PASS ", f.__name__.replace("_", " "))
            except Exception as e: bad += 1; import traceback; t = traceback.extract_tb(e.__traceback__)[-1]; print("FAIL ", f.__name__.replace("_", " "), "|", (t.line or "")[:300], "|", str(e)[:600])
            m.done()
    if what in ("fuzz", "all"):
        s, seed = float(sys.argv[3]) if len(sys.argv) > 3 else 20, int(sys.argv[4]) if len(sys.argv) > 4 else 1
        try: print("PASS ", fuzz(s, seed), "random stories, seed", seed)
        except AssertionError as e: bad += 1; print("FAIL ", str(e)[:1500])
    sys.exit(bad > 0)
main()
