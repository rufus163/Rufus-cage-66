# In the sandbox around native commands Windows does not look "localhost" up: it does that only for programs that may also read this
# PC's name and what your provider or company calls your network. So Python answers it itself, everywhere it takes a name.
import os, socket, sys


def _here(host):
    name = host.decode("ascii", "replace") if isinstance(host, (bytes, bytearray)) else host
    name = name.lower().rstrip(".") if isinstance(name, str) else ""
    return name == "localhost" or name.endswith(".localhost")


def _wrap(real):
    def getaddrinfo(host, port, family=0, type=0, proto=0, flags=0):
        if not _here(host):
            return real(host, port, family, type, proto, flags)
        found = []
        for f, address in ((socket.AF_INET, "127.0.0.1"), (socket.AF_INET6, "::1")):
            if family in (0, f):
                found += real(address, port, f, type, proto, flags)
        return found or real(host, port, family, type, proto, flags)
    return getaddrinfo


def _wrap_name(real):
    return lambda host: "127.0.0.1" if _here(host) else real(host)


def _wrap_method(name):
    real = getattr(socket.socket, name)

    def method(self, *a):
        if a and isinstance(a[-1], tuple) and a[-1] and _here(a[-1][0]) and self.family in (socket.AF_INET, socket.AF_INET6):
            a = a[:-1] + (("127.0.0.1" if self.family == socket.AF_INET else "::1",) + a[-1][1:],)
        return real(self, *a)
    method.__name__ = name
    setattr(socket.socket, name, method)


socket.getaddrinfo = _wrap(socket.getaddrinfo)
socket.gethostbyname = _wrap_name(socket.gethostbyname)
for _name in ("connect", "connect_ex", "bind", "sendto"):
    _wrap_method(_name)


# Some modules take "you may not know that" for a crash. Whenever one of them is loaded, that is put right.
def _folders(module):       # pip and many others ask Windows where to keep things. The environment variables say it as well
    if hasattr(module, "get_win_folder_from_env_vars"):
        module.get_win_folder = module.get_win_folder_from_env_vars


def _types(module):         # Python's own web server asks Windows' settings which kinds of files there are. It knows the usual ones itself
    real = module.MimeTypes.read_windows_registry

    def read_windows_registry(self, strict=True):
        try:
            real(self, strict)
        except OSError:
            pass
    module.MimeTypes.read_windows_registry = read_windows_registry


def _pip(module):           # pip asks Windows whether a certificate is good. It also brings its own list, and uses that without this
    if hasattr(module, "_create_truststore_ssl_context"):
        module._create_truststore_ssl_context = lambda: None


def _starter(module):       # venv, and pip when it builds something, start another Python and clear PYTHONPATH first, and with it this file
    real = module.Popen.__init__

    def start(self, args, *a, **more):
        if len(a) < 10:     # the eleventh would be env itself
            env = os.environ if more.get("env") is None else more["env"]
            path = env.get("PYTHONPATH") or ""
            if _mine not in [os.path.normcase(d) for d in path.split(os.pathsep)]:
                more["env"] = dict(env, PYTHONPATH=os.pathsep.join(d for d in (_mine, path) if d))
        if isinstance(args, (list, tuple)) and list(args[1:3]) == ["-Im", "ensurepip"]:     # older ones say it this way
            args = [args[0], "-sm"] + list(args[2:])
        return real(self, args, *a, **more)
    module.Popen.__init__ = start


class _Repairs:
    names = {"subprocess": _starter, "platformdirs.windows": _folders, "mimetypes": _types, "pip._internal.cli.index_command": _pip, "pip._internal.cli.req_command": _pip}

    def find_spec(self, name, path=None, target=None):
        repair = self.names.get(name) or (_folders if name.endswith(".platformdirs.windows") else None)
        if not repair:
            return None
        for finder in sys.meta_path:
            spec = None if finder is self or not hasattr(finder, "find_spec") else finder.find_spec(name, path, target)
            if spec and spec.loader and hasattr(spec.loader, "exec_module"):
                load = spec.loader.exec_module

                def exec_module(module):
                    load(module)
                    try:
                        repair(module)
                    except AttributeError:      # another version of it
                        pass
                spec.loader.exec_module = exec_module
                return spec
        return None


sys.meta_path.insert(0, _Repairs())


# "For me alone" (0o700, as every temporary folder has it) is a rule that lets your account in, and not the sandbox it runs in. In here
# nobody else is around, so these folders get the rules of the one they are in.
def _wrap_mkdir(real):
    def mkdir(path, mode=0o777, **more):
        return real(path, 0o777 if mode == 0o700 else mode, **more)
    return mkdir


if os.name == "nt":
    os.mkdir = _wrap_mkdir(os.mkdir)

# Another file of this name may be there, of the Python in use. It has its turn now.
_mine = os.path.normcase(os.path.dirname(os.path.abspath(__file__)))
_path = sys.path[:]
sys.path[:] = [d for d in _path if os.path.normcase(os.path.abspath(d or ".")) != _mine]
_this = sys.modules.pop("sitecustomize", None)
try:
    import sitecustomize
except ImportError:
    sys.modules["sitecustomize"] = _this
