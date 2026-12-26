import ctypes as c, ctypes.wintypes as w
K = c.WinDLL("crypt32", use_last_error=True); P = c.c_void_p
K.CertOpenStore.restype = P; K.CertOpenStore.argtypes = [P, w.DWORD, P, w.DWORD, c.c_wchar_p]
K.CertEnumCertificatesInStore.restype = P; K.CertEnumCertificatesInStore.argtypes = [P, P]
K.CertDuplicateCertificateContext.restype = P; K.CertDuplicateCertificateContext.argtypes = [P]
some = None
for where, flag in (("user", 1), ("machine", 2), ("user policy", 7), ("machine policy", 8), ("enterprise", 9)):
    out = []
    for s in ("ROOT", "CA", "AuthRoot", "Disallowed", "trust", "TrustedPeople", "MY"):
        c.set_last_error(0); h = K.CertOpenStore(10, 0, None, flag << 16 | 0x8000 | 0x4000, s); e = c.get_last_error(); n = 0; x = None
        while h:
            x = K.CertEnumCertificatesInStore(h, x)
            if not x: break
            n += 1
            if s == "CA" and some is None: some = K.CertDuplicateCertificateContext(x)
        out.append("%s %s" % (s, n if h else "error %d" % e))
    print(where + ": " + ", ".join(out))
class Para(c.Structure): _fields_ = [("cb", w.DWORD), ("type", w.DWORD), ("n", w.DWORD), ("ids", P)]
K.CertGetCertificateChain.argtypes = [P, P, P, P, P, w.DWORD, P, c.POINTER(P)]
for name, engine in (("user's engine", None), ("machine's engine", 1)):
    for flags in (0, 0x80000000):
        p = Para(c.sizeof(Para), 0, 0, None); chain = P(); c.set_last_error(0); ok = K.CertGetCertificateChain(engine, some, None, None, c.byref(p), flags, None, c.byref(chain)); e = c.get_last_error()
        print(name, hex(flags), "ok" if ok else "error %x" % (e & 0xffffffff), "trust %x" % c.cast(chain, c.POINTER(w.DWORD))[1] if ok else "")
