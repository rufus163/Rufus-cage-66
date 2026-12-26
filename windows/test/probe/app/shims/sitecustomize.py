# In the sandbox around native commands Windows does not look "localhost" up: it does that only for programs that may also read this
# PC's name and what your provider or company calls your network. So Python answers it itself, everywhere it takes a name.
import socket, sys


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


# pip and many others ask Windows where to keep things with "platformdirs", and take "you may not know that" for a crash. The
# environment variables say it as well, and platformdirs can use those. So whenever a copy of it is loaded, it does.
class _Folders:
    def find_spec(self, name, path=None, target=None):
        if name != "platformdirs.windows" and not name.endswith(".platformdirs.windows"):
            return None
        for finder in sys.meta_path:
            spec = None if finder is self or not hasattr(finder, "find_spec") else finder.find_spec(name, path, target)
            if spec and spec.loader and hasattr(spec.loader, "exec_module"):
                load = spec.loader.exec_module

                def exec_module(module):
                    load(module)
                    if hasattr(module, "get_win_folder_from_env_vars"):
                        module.get_win_folder = module.get_win_folder_from_env_vars
                spec.loader.exec_module = exec_module
                return spec
        return None


sys.meta_path.insert(0, _Folders())

# Another file of this name may be there, of the Python in use. It has its turn now.
import os
_mine = os.path.normcase(os.path.dirname(os.path.abspath(__file__)))
_path = sys.path[:]
sys.path[:] = [d for d in _path if os.path.normcase(os.path.abspath(d or ".")) != _mine]
_this = sys.modules.pop("sitecustomize", None)
try:
    import sitecustomize
except ImportError:
    sys.modules["sitecustomize"] = _this
