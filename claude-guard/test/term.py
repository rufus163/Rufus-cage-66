#!/usr/bin/env python3
"""claude, typed in a Terminal window as a person does, with the real Claude Code and a stand-in for its servers. Needs a test Mac made
leaky, with Claude Guard's lines for the Terminal turned on. term.py GUARD OLD, where OLD is an older Claude Code, for the update"""
import json, os, re, subprocess, sys, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); from termwin import Window
here, G, old, bad = os.path.dirname(os.path.abspath(__file__)), sys.argv[1], sys.argv[2], 0
H = os.environ['HOME']; P = '/tmp/term/project'; os.makedirs(P, exist_ok=True); W = os.path.dirname(os.path.dirname(G)) + '/Resources/onlyvpn.sh'
def say(good, what):
    global bad; print(('ok    ' if good else 'FAIL  ') + what, flush=True); bad |= not good; return good
def sh(c): return subprocess.run(['/bin/bash', '-c', c], capture_output=True, text=True).stdout.strip()
def codes(): return [l.split() for l in sh(f'"{G}" --running').splitlines() if ' code ' in l]
def who(c): return [(x, sh(f'ps -o pid=,ppid=,lstart=,command= -p {x[0]} | cut -c1-200')) for x in c if x[1] != 'behind']
def engines(): return sh("pgrep -fl 'onlyvpn.sh code|use Socket qw.:all.; use IO::Select' | grep onlyvpn | cut -c1-120")
def told(): return sh(f'"{G}" --told')
def frozen(): return bool(sh("ps -axo state=,comm= | grep -E '^T.*(claude|/versions/)'"))
def until(f, s, step=0.05):
    t = time.time()
    while time.time() - t < s:
        if f(): return round(time.time() - t, 2)
        time.sleep(step)
    return None
class Tun:
    def __init__(self): self.p = subprocess.Popen(['sudo', 'python3', here + '/tunnel.py'], stdout=subprocess.PIPE); self.p.stdout.readline()
    def off(self): sh('sudo pkill -f test/tunnel.py'); self.p.wait()
try: d = json.load(open(H + '/.claude.json'))
except OSError: d = {}
d.update(hasCompletedOnboarding=True, theme='dark', customApiKeyResponses={'approved': ['made-up'], 'rejected': []}); d.setdefault('projects', {})['/private' + P] = d['projects'][P] = {'hasTrustDialogAccepted': True}; json.dump(d, open(H + '/.claude.json', 'w'))
open('/tmp/term/steps', 'w').write('[]'); api = subprocess.Popen(['python3', here + '/api.py', '8124', '/tmp/term/steps', '/tmp/term/log', '/tmp/term/asked'], stderr=open('/tmp/term/api.err', 'w'))
env = {k: v for k, v in os.environ.items() if k in ('HOME', 'USER', 'LOGNAME', 'TMPDIR', 'SSH_AUTH_SOCK', '__CF_USER_TEXT_ENCODING')}
env.update(PATH='/usr/bin:/bin:/usr/sbin:/sbin', SHELL='/bin/zsh', TERM='xterm-256color', TERM_PROGRAM='Apple_Terminal', LANG='en_US.UTF-8', ANTHROPIC_API_KEY='made-up', ANTHROPIC_BASE_URL='http://127.0.0.1:8124', CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC='1')
def window():
    w = Window(['/bin/zsh', '-il'], env, P); w.see('zzz', 2); w.type("PROMPT='ready> '\r"); w.see('ready> $', 10); return w
def run(w, c, s=90):
    k = w.mark(); w.type(c + '; echo "code=$?="\r'); w.see(r'code=\d+=', s, k); t = w.said(k); m = re.findall(r'code=(\d+)=', t); return t, int(m[-1]) if m else None
ONCE = 'All steps done'; OPEN = r'/effort|for shortcuts|/help|Welcome'      # what stands around the field to type in
def leave(w):      # a first Ctrl-C while it is still busy only stops that. Then it takes two more
    for tries in (1, 2, 3):
        k = w.mark(); w.type('\x03'); time.sleep(.4); w.type('\x03')
        if w.see('ready> $', 8, k): break
        print(f'note  still there after Ctrl-C twice, the {tries}. time: {w.said(k)[-300:]!r}'); tries = 9
    say(tries < 9, 'Ctrl-C twice ends it')
def open_claude(w):
    k, t = w.mark(), time.time(); w.type('claude\r'); good = w.see(OPEN, 90, k); return good, round(time.time() - t, 1), w.said(k)

tun = Tun(); w = window()
if len(sys.argv) > 3:      # only this, so many times: the VPN away, an answer, and out. Every second time at once after the answer, and the second half with the part for local servers
    for i in range(int(sys.argv[3])):
        if i == int(sys.argv[3]) // 2: sh(f"sudo /bin/sh -c \"HOME=/var/root /bin/bash '{W}' guard-setup $(id -un)\"")
        good, took, t = open_claude(w); tun.off(); f = until(frozen, 10); time.sleep(2); tun = Tun(); g = until(lambda: not frozen(), 30); k = w.mark(); w.type('back again\r'); a = w.see(ONCE, 40, k); time.sleep(i % 2 * 3); first = ''
        for tries in range(1, 5):
            k = w.mark(); w.type('\x03'); time.sleep(.4); w.type('\x03')
            if w.see('ready> $', 6, k): break
            first = first or w.said(k)[-300:]
        else: tries = 0
        e = until(lambda: not codes() and not engines(), 20, 0.2); say(good and f and g and a and tries == 1 and e is not None, f'round {i + 1}: open after {took}, frozen after {f}, goes on after {g}, out at try {tries}, nothing left after {e}') or print(repr(first), codes(), engines())
    api.kill(); sys.exit(bad)
print('--- opening it, talking to it'); good, took, t = open_claude(w); say(good, f'typed claude opens Claude Code, after {took} seconds') or print(t[-600:])
c = codes(); say(bool(c) and all(x[1] == 'behind' for x in c), f'{len(c)} programs of it, all behind the wall') or print(who(c))
k = w.mark(); w.type('hello there\r'); say(w.see(ONCE, 30, k), 'it answers')
print('--- a second one in another window'); w2 = window(); good, took, t = open_claude(w2); say(good, f'opens too, after {took} seconds') or print(t[-600:]); time.sleep(12); say(not frozen(), 'and none of the two is frozen because of the other')
ways = lambda: sh('ls ~/Library/Caches/onlyvpn | grep "^links"').split(); before = ways(); w3 = window(); t, c = run(w3, 'claude --version'); say(c == 0 and len(before) == 2 and ways() == before, 'a third one that comes and goes leaves the way for links of the others alone') or print(before, ways(), t[-200:])
print('--- a session that would go on after its window is closed'); t, c = run(w3, 'claude --bg "say hi"'); say(c not in (0, None) and 'disabled' in t and not sh("pgrep -f 'claude daemon run|daemon run'"), 'says that it is switched off, and starts nothing') or print(t[-300:]); w3.close()
print('--- the VPN goes away'); sh(f'"{G}" --told > /dev/null'); tun.off(); t = until(frozen, 10); say(t is not None, f'frozen after {t} seconds'); time.sleep(5); n = told(); print(n); say('Claude Code is paused | Your VPN is not connected.' in n, 'Claude Guard says that it is paused, and why')
k = w.mark(); w.type('are you there\r'); say(not w.see(ONCE, 5, k), 'nothing goes on while it is frozen'); tun = Tun(); t = until(lambda: not frozen(), 30); say(t is not None, f'goes on {t} seconds after the VPN is back'); say(w.see(ONCE, 30, k), 'and answers what was typed meanwhile'); time.sleep(4)
n = told(); print(n); say('Claude Code goes on' in n and 'is paused' not in n, 'Claude Guard says that it goes on, in place of the first message')
print('--- Ctrl-Z and fg'); k = w.mark(); w.type('\x1a'); say(w.see('ready> $', 10, k), 'Ctrl-Z gives the Terminal back') or print(w.said(k)[-300:]); time.sleep(20); k = w.mark(); w.type('fg\r'); time.sleep(3); w.type('once more\r'); say(w.see(ONCE, 40, k), 'and fg brings it back, also after 20 seconds') or print(w.said(k)[-600:])
print('--- the window gets another size'); k = w.mark(); w.size(80, 24); w.see('zzz', 2); say(len(w.raw) > k, 'it draws itself anew')
print('--- ending it'); leave(w)
w2.close(); t = until(lambda: not codes() and not engines(), 20, 0.5); say(t is not None, f'closing the other window ends that one, and nothing is left after {t} seconds') or print(codes(), engines())
print('--- in a script or with a pipe'); t, c = run(w, 'echo "what is in the pipe" | claude -p "say it" 2>/dev/null > /tmp/term/out'); o = open('/tmp/term/out').read(); say(c == 0 and o.strip().rstrip('.') == ONCE, 'a pipe goes in, and only its own words come out') or print(c, repr(o), t[-400:])
say('what is in the pipe' in open('/tmp/term/asked').read(), 'and it was given what came through the pipe')
t, c = run(w, 'claude --no-such-option'); say(c not in (0, None) and 'no-such-option' in t, f'a wrong option gives its own error and code ({c})') or print(t[-400:])
print('--- update'); sh('rm -f ~/.local/bin/claude'); t, c = run(w, f'{old} install 2.1.352', 180); print(t[-300:]); t, c = run(w, 'claude --version'); say('2.1.352' in t, 'the older one runs') or print(t[-300:])
t, c = run(w, 'claude update', 300); print(t[-400:]); say(c == 0 and re.search('pdated from 2.1.352', t), 'claude update, typed in the Terminal, works')
t, c = run(w, 'claude --version'); m = re.findall(r'(2\.\d+\.\d+) \(Claude', t); say(bool(m) and m[-1] != '2.1.352', f'and the new one runs: {m}') or print(t[-300:]); f = os.path.realpath(H + '/.local/bin/claude'); print(f)
say(subprocess.run(['codesign', '--verify', '--strict', '-R=anchor apple generic and certificate leaf[subject.OU] = "Q6L2SF6YDW"', f]).returncode == 0, "it is genuine, from Anthropic")
good, took, t = open_claude(w); c = codes(); say(good and bool(c) and all(x[1] == 'behind' for x in c), f'the new one is behind the wall too, open after {took} seconds') or print(who(c), t[-400:]); w.type('/exit\r'); w.see('ready> $', 15)
print('--- the same with the part for local servers set up'); sh(f"sudo /bin/sh -c \"HOME=/var/root /bin/bash '{W}' guard-setup $(id -un)\""); say('servers' in sh(f'ONLYVPN_GUARD="{G}" bash "{W}" ready'), 'it is set up'); good, took, t = open_claude(w); c = codes(); say(good and bool(c) and all(x[1] == 'behind' for x in c), f'typed claude opens, behind the wall, after {took} seconds') or print(who(c), t[-400:]); say(not sh("ps -axo comm= | grep -x '.*sudo' | head -1") or not sh("ps -axo command= | grep '[s]udo -n -E'"), 'and sudo does not stay above it')
k = w.mark(); w.type('hello\r'); say(w.see(ONCE, 30, k), 'it answers'); k = w.mark(); w.type('\x1a'); say(w.see('ready> $', 10, k), 'Ctrl-Z gives the Terminal back') or print(w.said(k)[-300:]); k = w.mark(); w.type('fg\r'); time.sleep(2); w.type('and now\r'); say(w.see(ONCE, 40, k), 'fg brings it back') or print(w.said(k)[-600:])
tun.off(); t = until(frozen, 10); say(t is not None, f'the VPN goes away: frozen after {t} seconds'); time.sleep(3); tun = Tun(); t = until(lambda: not frozen(), 30); k = w.mark(); w.type('back again\r'); say(t is not None and w.see(ONCE, 40, k), f'and goes on {t} seconds after it is back')
leave(w); t = until(lambda: not codes() and not engines(), 20, 0.5); say(t is not None, 'nothing is left') or print(codes(), engines())
print('--- the button Open Claude Code...'); sh(f'"{G}" --code={P}'); t = until(lambda: any(x[1] == 'behind' for x in codes()), 90, 0.5); c = codes(); say(t is not None and all(x[1] == 'behind' for x in c), f'opens Claude Code in a Terminal window, behind the wall, after {t} seconds') or print(c); time.sleep(4)
print('PICTURE button ' + sh('screencapture -x /tmp/b.png; sips -Z 1300 -s format jpeg -s formatOptions 60 /tmp/b.png --out /tmp/b.jpg > /dev/null; base64 -i /tmp/b.jpg').replace('\n', '')); sh('pkill -x Terminal'); t = until(lambda: not codes(), 20, 0.5); say(t is not None, 'and closing Terminal ends it') or print(codes())
print('--- something else takes over the word claude'); open(H + '/.zshrc', 'a').write('\nalias claude="$HOME/.local/bin/claude"\n'); sh(f'ONLYVPN_GUARD="{G}" bash "{W}" ready'); w3 = window(); t, c = run(w3, 'whence -w claude'); say('claude: function' in t, 'Claude Guard puts its lines last again when it opens') or print(t[-300:]); say(sh("grep -c '^# onlyvpn: claude' ~/.zshrc") == '1', 'and there is only one of them'); w3.close()
print('--- claude after another command, and in a script'); w4 = window(); sh('mkdir -p /tmp/term/s; printf "#!/bin/bash\\nclaude\\n" > /tmp/term/s/mine; chmod +x /tmp/term/s/mine')
for how in ('caffeinate -i claude', 'env A=1 nice claude', '/tmp/term/s/mine'):
    k = w4.mark(); w4.type(how + '\r'); good = w4.see(OPEN, 90, k); c = codes(); say(good and bool(c) and all(x[1] == 'behind' for x in c), f'{how}: behind the wall') or print(who(c), w4.said(k)[-300:]); w4.type('\x03'); time.sleep(.4); w4.type('\x03'); w4.see('ready> $', 20, k + 200)
    until(lambda: not codes(), 20, 0.5)
w4.close()
t = sh(f'ONLYVPN_GUARD="{G}" PATH="{H}/.config/onlyvpn/bin:/usr/bin:/bin" bash "{W}" run /usr/bin/env 2>/dev/null | sed -n "s/^PATH=//p"'); say(t and all(d.startswith('/') and '"' not in d for d in t.split(':')) and '/onlyvpn/bin' not in t, 'where programs are looked for behind the wall is as it should be') or print(t)
t = sh(f'ONLYVPN_GUARD="{G}" bash "{W}" run /usr/bin/env -i HOME="{H}" PATH="{H}/Library/Caches/onlyvpn:/usr/bin:/bin" open https://example.com/from-an-extension 2>&1; echo "code $?"'); say('code 0' in t, 'an extension that is told nothing can open a link too') or print(t[-300:])
print('--- without the VPN'); tun.off(); sh('pkill -f "proxy.py 1082"'); t, c = run(w, 'claude --version', 60); say(c not in (0, None) and '(Claude Code)' not in t, f'claude does not start: {t[-220:]}'); subprocess.Popen(['python3', here + '/proxy.py', '1082', '/tmp/hosts'], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
time.sleep(1); t = until(lambda: not codes() and not engines(), 20, 0.5); say(t is not None, 'nothing is left in the end') or print(codes(), engines()); api.kill(); sys.exit(bad)
