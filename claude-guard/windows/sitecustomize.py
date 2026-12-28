# Behind Claude Guard's wall Windows does not answer for the name "localhost", as what it needs for that also has the address of your router in it.
# So Python gets the answer here, for this one name. All other names go the usual way.
def _claude_guard():
    import _socket, socket
    ask, one, more = socket.getaddrinfo, socket.gethostbyname, socket.gethostbyname_ex
    def mine(host):
        if isinstance(host, (bytes, bytearray)):
            host = bytes(host).decode("ascii", "replace")
        return isinstance(host, str) and (host.lower().rstrip(".") == "localhost" or host.lower().rstrip(".").endswith(".localhost"))
    def getaddrinfo(host, port, family=0, type=0, proto=0, flags=0):
        if not mine(host):
            return ask(host, port, family, type, proto, flags)
        found = []
        for f, a in ((socket.AF_INET6, "::1"), (socket.AF_INET, "127.0.0.1")):
            if family in (0, f):
                found += ask(a, port, f, type, proto, flags)
        if not found:
            raise socket.gaierror(socket.EAI_FAMILY, "ai_family not supported")
        return found
    socket.getaddrinfo = getaddrinfo
    socket.gethostbyname = lambda host: "127.0.0.1" if mine(host) else one(host)
    socket.gethostbyname_ex = lambda host: ("localhost", [], ["127.0.0.1"]) if mine(host) else more(host)

# only once a program asks for the network, so that all others start as fast as ever
def _claude_guard_wait():
    import sys
    class Finder:
        def find_spec(self, name, path=None, target=None):
            if name != "socket" or getattr(self, "busy", False):
                return None
            import importlib.util
            self.busy = True
            try:
                spec = importlib.util.find_spec("socket")
            finally:
                self.busy = False
            if spec is None or spec.loader is None:
                return spec
            load, run = spec.loader, spec.loader.exec_module
            class Loader:
                def create_module(self, spec): return load.create_module(spec) if hasattr(load, "create_module") else None
                def exec_module(self, module):
                    run(module)
                    sys.modules["socket"] = module
                    try: _claude_guard()
                    except Exception: pass
                def __getattr__(self, name): return getattr(load, name)
            spec.loader = Loader()
            return spec
    if "socket" in sys.modules: _claude_guard()
    else: sys.meta_path.insert(0, Finder())
try:
    _claude_guard_wait()
except Exception:
    pass

# another file of this name, further down the way, still gets its turn
def _claude_guard_next():
    import os, sys
    here = os.path.normcase(os.path.dirname(os.path.abspath(__file__)))
    for p in sys.path:
        f = os.path.join(p or ".", "sitecustomize.py")
        if os.path.normcase(os.path.abspath(p or ".")) != here and os.path.isfile(f):
            with open(f, encoding="utf-8") as text: exec(compile(text.read(), f, "exec"), {"__name__": "sitecustomize", "__file__": f})
            return
_claude_guard_next()
