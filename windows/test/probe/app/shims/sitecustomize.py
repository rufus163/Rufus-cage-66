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


# Where a path really leads, past links. Windows does not name the drive in here, as the same answer gives away the numbers of the drives.
# It does say which of its devices it is, so what W: and C: are on the way there tells which drive is meant.
def _wrap_final(real):
    drives, busy = {}, []

    def device(path):
        import ctypes
        from ctypes import wintypes
        k = ctypes.WinDLL("kernel32", use_last_error=True)
        k.CreateFileW.restype = wintypes.HANDLE
        k.CreateFileW.argtypes = [wintypes.LPCWSTR, wintypes.DWORD, wintypes.DWORD, ctypes.c_void_p, wintypes.DWORD, wintypes.DWORD, wintypes.HANDLE]
        k.GetFinalPathNameByHandleW.argtypes = [wintypes.HANDLE, wintypes.LPWSTR, wintypes.DWORD, wintypes.DWORD]
        k.CloseHandle.argtypes = [wintypes.HANDLE]
        h = k.CreateFileW(path, 0, 7, None, 3, 0x02000000, None)
        if h is None or h == wintypes.HANDLE(-1).value:
            raise ctypes.WinError(ctypes.get_last_error())
        try:
            text = ctypes.create_unicode_buffer(32768)
            if not k.GetFinalPathNameByHandleW(h, text, 32768, 2):
                raise ctypes.WinError(ctypes.get_last_error())
            return text.value
        finally:
            k.CloseHandle(h)

    def _getfinalpathname(path):
        try:
            return real(path)
        except PermissionError as refused:
            if refused.winerror != 5 or busy:       # busy: ctypes asks this too while it is loaded
                raise
            busy.append(path)
            try:
                where = device(path)
            except (ImportError, AttributeError):       # ctypes itself is being loaded right now
                raise refused from None
            finally:
                busy.clear()
            if not drives:
                system = os.environ.get("SystemRoot", "C:\\Windows")
                for drive, known in (("W:", "W:\\"), (system[:2], system)):       # W: first, as it is a folder on another
                    try:
                        found = device(known)
                        drives[drive] = found[:len(found) - len(known.rstrip("\\")) + 2].rstrip("\\")
                    except OSError:
                        pass
            for drive, start in drives.items():
                if (where + "\\").lower().startswith(start.lower() + "\\"):
                    return "\\\\?\\" + drive + (where[len(start):] or "\\")
            raise
    return _getfinalpathname


if os.name == "nt":
    os.mkdir = _wrap_mkdir(os.mkdir)
    import nt
    import ntpath
    if hasattr(nt, "_getfinalpathname") and hasattr(ntpath, "_getfinalpathname"):
        nt._getfinalpathname = ntpath._getfinalpathname = _wrap_final(nt._getfinalpathname)

# Another file of this name may be there, of the Python in use. It has its turn now.
_mine = os.path.normcase(os.path.dirname(os.path.abspath(__file__)))
_path = sys.path[:]
sys.path[:] = [d for d in _path if os.path.normcase(os.path.abspath(d or ".")) != _mine]
_this = sys.modules.pop("sitecustomize", None)
try:
    import sitecustomize
except ImportError:
    sys.modules["sitecustomize"] = _this
