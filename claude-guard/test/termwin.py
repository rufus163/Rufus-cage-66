"""A Terminal window for tests: Window(SHELL, ENV, FOLDER) starts a shell in it, type() types, see() waits until words are there, close() closes it"""
import os, pty, re, select, signal, struct, fcntl, termios, time
class Window:
    def __init__(self, shell, env, cwd):
        self.pid, self.fd = pty.fork()
        if self.pid == 0: os.chdir(cwd); os.execve(shell[0], shell, env)
        self.raw = b''; self.size(120, 36)
    def size(self, w, h): fcntl.ioctl(self.fd, termios.TIOCSWINSZ, struct.pack('HHHH', h, w, 0, 0))
    def read(self, wait):
        if select.select([self.fd], [], [], wait)[0]:
            try: some = os.read(self.fd, 65536)
            except OSError: return False
            self.raw += some
            if b'\x1b[6n' in some: os.write(self.fd, b'\x1b[1;1R')      # some programs ask where the cursor is
            if b'\x1b[c' in some: os.write(self.fd, b'\x1b[?62;c')
            return bool(some)
        return True
    def said(self, since=0):
        t = self.raw[since:].decode('utf-8', 'replace')
        t = re.sub(r'\x1b\][^\x07\x1b]*(\x07|\x1b\\)', '', t); t = re.sub(r'\x1b\[[0-9;?<>=]*[ -/]*[@-~]|\x1b[()][A-Z0-9]|\x1b.', ' ', t)
        return re.sub(r'\s+', ' ', t)
    def see(self, words, seconds=60, since=0):
        end = time.time() + seconds
        while time.time() < end:
            if re.search(words, self.said(since)): return True
            if not self.read(0.2): break
        return bool(re.search(words, self.said(since)))
    def type(self, text, slow=0.02):
        for c in text: os.write(self.fd, c.encode()); time.sleep(slow); self.read(0)
    def mark(self): self.read(0); return len(self.raw)
    def close(self): os.close(self.fd)
