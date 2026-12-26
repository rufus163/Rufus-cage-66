# What may the sandbox learn of a folder link?
import ctypes as c, os, sys
from ctypes import wintypes as w
k = c.WinDLL("kernel32", use_last_error=True); n = c.WinDLL("ntdll")
k.CreateFileW.restype = c.c_void_p; k.CreateFileW.argtypes = [w.LPCWSTR, w.DWORD, w.DWORD, c.c_void_p, w.DWORD, w.DWORD, c.c_void_p]
n.NtFsControlFile.argtypes = [c.c_void_p, c.c_void_p, c.c_void_p, c.c_void_p, c.c_void_p, c.c_ulong, c.c_void_p, c.c_ulong, c.c_void_p, c.c_ulong]
n.NtQueryInformationFile.argtypes = [c.c_void_p, c.c_void_p, c.c_void_p, c.c_ulong, c.c_ulong]
for at in sys.argv[1:]:
    print("==", at, "attributes %x" % (k.GetFileAttributesW(at) & 0xffffffff))
    for access in (0, 0x80, 0x100080, 0x80000000, 0x8, 0x1, 0x40000000, 0xC0000000, 0x10080):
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
