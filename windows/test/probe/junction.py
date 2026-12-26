# What may the sandbox learn of a folder link?
import ctypes as c, os, struct, sys
from ctypes import wintypes as w
k = c.WinDLL("kernel32", use_last_error=True); n = c.WinDLL("ntdll")
k.CreateFileW.restype = c.c_void_p; k.CreateFileW.argtypes = [w.LPCWSTR, w.DWORD, w.DWORD, c.c_void_p, w.DWORD, w.DWORD, c.c_void_p]
n.NtFsControlFile.argtypes = [c.c_void_p, c.c_void_p, c.c_void_p, c.c_void_p, c.c_void_p, c.c_ulong, c.c_void_p, c.c_ulong, c.c_void_p, c.c_ulong]
n.NtQueryInformationFile.argtypes = [c.c_void_p, c.c_void_p, c.c_void_p, c.c_ulong, c.c_ulong]
for at in sys.argv[1:]:
    print("==", at, "attributes %x" % (k.GetFileAttributesW(at) & 0xffffffff))
    for access in (0x80, 0xC0000000):
        for flags in (0x02200000,):
            h = k.CreateFileW(at, access, 7, None, 3, flags, None)
            if h == c.c_void_p(-1).value: print("  %x: open error %d" % (access, c.get_last_error())); continue
            io = (c.c_void_p * 2)(); b = c.create_string_buffer(16384); out = []
            out.append("get %x" % (n.NtFsControlFile(h, None, None, None, io, 0x900A8, None, 0, b, 16384) & 0xffffffff)); got = b.raw[8:120].decode("utf-16le", "replace").replace("\0", " ").strip()
            for cls, size in ((4, 40), (35, 8), (6, 8), (68, 68), (70, 104)): out.append("info%d %x" % (cls, n.NtQueryInformationFile(h, io, b, size, cls) & 0xffffffff))
            k.CloseHandle(c.c_void_p(h)); print("  %x:" % access, *out, "|", got)
    e = [x for x in os.scandir(os.path.dirname(at) or ".") if x.name == os.path.basename(at)]
    for f in (os.lstat, os.readlink, os.path.isjunction if hasattr(os.path, "isjunction") else os.path.islink):
        try: print("  ", f.__name__, str(f(at))[:90])
        except OSError as x: print("  ", f.__name__, x)
    try:
        d = at + "-made"; os.mkdir(d); h = k.CreateFileW(d, 0x40000000, 7, None, 3, 0x02200000, None); t = "\\??\\W:\\vt".encode("utf-16le"); io = (c.c_void_p * 2)()
        b = struct.pack("<IHHHHHH", 0xA0000003, 8 + len(t) + 4, 0, 0, len(t), len(t) + 2, 0) + t + b"\0\0\0\0"; print("  set %x" % (n.NtFsControlFile(h, None, None, None, io, 0x900A4, b, len(b), None, 0) & 0xffffffff)); k.CloseHandle(c.c_void_p(h)); os.rmdir(d)
        for code, name in ((0x900C0, "object id"), (0x90060, "stats"), (0x9003C, "compression"), (0x900EB, "usn"), (0x9009C, "get object id"), (0x90064, "volume data"), (0x903BC, "lookup"), (0x940CF, "allocated"), (0x900C4, "sparse")):
            h = k.CreateFileW("a.js", 0x80000000, 7, None, 3, 0, None); o = c.create_string_buffer(4096); print("  %s %x" % (name, n.NtFsControlFile(h, None, None, None, io, code, None, 0, o, 4096) & 0xffffffff), end=""); k.CloseHandle(c.c_void_p(h))
        print()
    except OSError as x: print("  set:", x)
