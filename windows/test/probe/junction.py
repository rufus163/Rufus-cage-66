# Which way of naming the target does Windows accept for a folder link made in the sandbox?
import ctypes as c, os, struct, sys
from ctypes import wintypes as w
k = c.WinDLL("kernel32", use_last_error=True); n = c.WinDLL("ntdll")
k.CreateFileW.restype = c.c_void_p; k.CreateFileW.argtypes = [w.LPCWSTR, w.DWORD, w.DWORD, c.c_void_p, w.DWORD, w.DWORD, c.c_void_p]
real = sys.argv[1]
class U(c.Structure): _fields_ = [("Length", c.c_ushort), ("Max", c.c_ushort), ("Buffer", c.c_wchar_p)]
class O(c.Structure): _fields_ = [("Length", c.c_ulong), ("Root", c.c_void_p), ("Name", c.POINTER(U)), ("Attributes", c.c_ulong), ("Sd", c.c_void_p), ("Qos", c.c_void_p)]
def opened(name, access, attributes=0x40):
    u = U(len(name) * 2, len(name) * 2 + 2, name); o = O(c.sizeof(O), None, c.pointer(u), attributes, None, None); h = c.c_void_p(); io = (c.c_void_p * 2)()
    rc = n.NtOpenFile(c.byref(h), access, c.byref(o), io, 7, 0x4021) & 0xffffffff
    if rc == 0: k.CloseHandle(h)
    return "%x" % rc
def junction(at, target, access=0x40000000, tag=0xA0000003):
    os.makedirs(at, exist_ok=True); h = k.CreateFileW(at, access, 7, None, 3, 0x02200000, None)
    if h == c.c_void_p(-1).value: return "open %d" % c.get_last_error()
    t = target.encode("utf-16le"); p = b""; b = struct.pack("<IHHHHHH", tag, 8 + len(t) + 2 + len(p) + 2, 0, 0, len(t), len(t) + 2, len(p)) + t + b"\0\0" + p + b"\0\0"
    b = struct.pack("<IHH", tag, 8 + len(t) + 4, 0) + struct.pack("<HHHH", 0, len(t), len(t) + 2, 0) + t + b"\0\0\0\0"
    io = (c.c_void_p * 2)(); rc = n.NtFsControlFile(c.c_void_p(h), None, None, None, io, 0x900A4, b, len(b), None, 0) & 0xffffffff; k.CloseHandle(c.c_void_p(h)); return "%x" % rc
for i, t in enumerate([r"\??\W:\vt", r"\??\W:\vt" + "\\", "\\??\\" + real + r"\vt", r"\??\Global\W:\vt", "\\GLOBAL??\\" + real + r"\vt", r"\Device\HarddiskVolume" + os.environ.get("VOL", "4") + real[2:] + r"\vt"]):
    print(t, "| link:", junction("jj%d" % i, t), "| open for writing:", opened(t, 0x120116), opened(t, 0x120116, 0x440), "reading:", opened(t, 0x120089), "all:", opened(t, 0x1f01ff), "m.js:", os.path.exists("jj%d/m.js" % i))
