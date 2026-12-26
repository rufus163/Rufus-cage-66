# The names of permissions that Windows' kernel and file system know
import re, sys
found = {}
for f in ("ntoskrnl.exe", r"drivers\ntfs.sys", r"drivers\fltmgr.sys", r"drivers\refs.sys", r"drivers\npfs.sys", r"drivers\ksecdd.sys"):
    try: b = open("C:\\Windows\\System32\\" + f, "rb").read()
    except OSError as e: print(f, e, file=sys.stderr); continue
    for m in re.finditer(rb"(?:[A-Za-z0-9_.]\x00){6,60}\x00\x00", b):
        t = m.group()[:-2].decode("utf-16le")
        if re.fullmatch(r"[a-z]+[A-Z][A-Za-z]*", t) or re.search(r"(?i)lpac|fsctl", t): found.setdefault(t, f)
print(" ".join(found)); print({k: v for k, v in found.items() if re.search(r"(?i)lpac|fsctl|file|volume|registry|disk", k)}, file=sys.stderr)
