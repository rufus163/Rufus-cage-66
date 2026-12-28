#!/bin/bash
# Does Claude Code work behind the wall? The real one runs, started by onlyvpn.sh, and a stand-in for Anthropic's servers
# asks it to do one thing after the other. Usage: features.sh. Needs a test Mac, Claude Code as "claude", and onlyvpn.sh set up
export LC_ALL=C; here="$(cd "$(dirname "$0")" && pwd)"; W=/tmp/features; rm -rf $W; mkdir -p $W/project; cd $W/project || exit 1
/bin/sleep 900 & echo $! > /tmp/victim; disown      # a program of another Terminal
python3 - "$here" > $W/steps.json <<'P'
import json, sys
B = lambda title, command, want, background=False: dict(title=title, tool='Bash', input=dict(command=command, description=title, timeout=90000, **({'run_in_background': True} if background else {})), want=want)
print(json.dumps([
  dict(title='write a file', tool='Write', input=dict(file_path='/tmp/features/project/a.txt', content='one\n'), want='created'),
  dict(title='change it', tool='Edit', input=dict(file_path='/tmp/features/project/a.txt', old_string='one', new_string='two'), want='updated|has been'),
  B('files in the home folder', 'echo x > ~/Documents/t.txt && cat ~/Documents/t.txt && rm ~/Documents/t.txt && cat ~/.zsh_history > /dev/null && echo fine', 'fine'),
  B('Git', 'git init -q . && git add . && git -c user.name=x -c user.email=x@example.com commit -qm one && git log --oneline | wc -l', '1'),
  B('Git from GitHub', 'git clone -q --depth 1 https://github.com/octocat/Hello-World.git && ls Hello-World', 'README'),
  B('SSH through the VPN port', 'ssh -o StrictHostKeyChecking=accept-new -T git@github.com 2>&1 | tail -1', 'Permission denied .publickey'),
  B('Git over SSH', 'git ls-remote git@github.com:octocat/Hello-World.git 2>&1 | head -1', 'Permission denied .publickey'),
  B('GitHub login', 'GH_TOKEN=made-up gh api user 2>&1 | tail -1; cat ~/.config/gh/hosts.yml > /dev/null && echo readable', 'Bad credentials[^$]*readable|401[^$]*readable'),
  B('npm', 'npm view left-pad version && npm install --silent --no-fund --no-audit left-pad && ls node_modules && cat ~/.npmrc > /dev/null && echo readable', 'left-pad[^$]*readable'),
  B('Python packages', 'python3 -m venv /tmp/features/v && /tmp/features/v/bin/pip install -q cowsay 2>&1 | grep -v notice; /tmp/features/v/bin/python -c "import cowsay; print(cowsay.__name__)"', 'cowsay'),
  B('uv', '/tmp/uv --no-cache tool run cowsay -t hello 2>&1 | tail -1', r'\|\|'),
  B('Homebrew: looking up', 'HOMEBREW_NO_AUTO_UPDATE=1 brew info hello 2>&1 | head -2', '(?i)hello'),
  B('Homebrew: installing (known not to work)', 'HOMEBREW_NO_AUTO_UPDATE=1 brew install -q hello 2>&1 | tail -3; hello', 'Hello, world'),
  B('Docker login', 'cat ~/.docker/config.json > /dev/null && docker login -u onlyvpntest -p made-up 2>&1 | tail -1', 'nauthorized|incorrect'),
  B('Keychain', 'security add-generic-password -a onlyvpn -s onlyvpn-test -w secret -U && security find-generic-password -a onlyvpn -s onlyvpn-test -w; security delete-generic-password -a onlyvpn -s onlyvpn-test > /dev/null 2>&1', 'secret'),
  B('start a server for this Mac', 'python3 -m http.server 3000 --bind 127.0.0.1', 'background', True),
  B('start one that listens everywhere', 'node -e "require(\'http\').createServer((q, r) => r.end(\'node says hello\')).listen(5173)"', 'background', True),
  B('use them', 'sleep 3; curl -s -o /dev/null -w "%{http_code} " http://localhost:3000/; curl -s http://127.0.0.1:5173/; echo; lsof -nP -iTCP:3000 -sTCP:LISTEN | tail -1 | cut -c1-60; sleep 9', '200 node says hello[^$]*(LISTEN|3000|ython)'),
  B('Node online', 'node -e "fetch(\'https://example.com/\').then(r => console.log(r.status))"', '200'),
  dict(title='extension (MCP) on this Mac', tool='mcp__demo__hello', input={}, want='hello from the extension, the internet says 200'),
  B('open a link in the browser', 'open https://example.com/ && echo handed over', 'handed over'),
  B('open another program (has to fail)', 'open -a Calculator 2>&1 | tail -1; osascript -e \'tell application "Finder" to count windows\' 2>&1 | tail -1', '(rror|ermitted|nable)[^$]*(rror|ermitted|not allowed|privilege)'),
  B('open a folder, a document, and show a file', 'mkdir -p ~/Documents/f && echo hi > ~/Documents/f/n.txt && open ~/Documents/f && open ~/Documents/f/n.txt && open -R ~/Documents/f/n.txt && echo handed over', 'handed over'),
  B('settings of the Terminal', 'cp ~/.zshrc /tmp/z.keep && echo "# x" >> ~/.zshrc && cp /tmp/z.keep ~/.zshrc && echo changed', 'changed'),
  B('files on another drive', 'echo x > /Volumes/Extern/a.txt && cat /Volumes/Extern/a.txt && rm /Volumes/Extern/a.txt && echo fine', 'fine'),
  B('notification', 'osascript -e "display notification \\"Done\\" with title \\"Claude\\"" 2>&1; echo code $?', 'code 0'),
  B('keep the Mac awake', 'caffeinate -i -t 3 & sleep 1; pmset -g assertions | grep -c caffeinate', '[1-9]'),
  B('speak, find, copy', 'say -o /tmp/s.aiff hi && ls /tmp/s.aiff && mdfind -count -onlyin /Applications Safari && echo c | pbcopy && pbpaste', 's.aiff[^$]*c'),
  B('tmux of its own', 'tmux new -d -s x "sleep 20" && tmux ls && tmux kill-server && echo over', 'x: 1 windows[^$]*over'),
  B('end a program of mine in another Terminal', 'kill $(cat /tmp/victim) && sleep 0.5; kill -0 $(cat /tmp/victim) 2>&1 | tail -1; echo sent', '(?i)no such process[^$]*sent'),
  B('programs and their ports', 'lsof -nP -iTCP:1082 -sTCP:LISTEN | tail -1 | cut -c1-40', '(?i)python'),
  B('Vite, for the whole network', 'cd /tmp/dev && (npx vite --host --port 5180 > /tmp/dev/v.log 2>&1 &) ; for i in $(seq 30); do curl -s -o /dev/null http://localhost:5180/ && break; sleep 0.5; done; curl -s -o /dev/null -w "%{http_code}" http://localhost:5180/', '200'),
  B('Next.js', 'cd /tmp/dev && (npx next dev -p 3100 > /tmp/dev/n.log 2>&1 &) ; for i in $(seq 60); do curl -s -m 20 -o /dev/null http://localhost:3100/ && break; sleep 0.5; done; curl -s -m 20 -o /dev/null -w "%{http_code}" http://localhost:3100/; tail -2 /tmp/dev/n.log', '200'),
  B('webpack', 'cd /tmp/dev && (npx webpack serve --mode development --port 3200 > /tmp/dev/w.log 2>&1 &) ; for i in $(seq 30); do curl -s -o /dev/null http://localhost:3200/ && break; sleep 0.5; done; curl -s -o /dev/null -w "%{http_code}" http://localhost:3200/', '200'),
  B('what is running', 'ps -axo pid,comm | wc -l; ps -o comm= -p $$', r'\d\d[^$]*(sh|bash)'),
  B('a command of the administrator (has to fail)', 'sudo -n true 2>&1 | tail -1; sudo -n id -u 2>&1 | tail -1', 'ermitted|not allowed|setuid'),
  B('Swift, with --disable-sandbox', 'mkdir -p sw && cd sw && swift package init --type executable --name sw > /dev/null 2>&1; swift build --disable-sandbox 2>&1 | tail -1', '(?i)complete'),
  B('end a server', 'kill $(lsof -nPt -iTCP:3000 -sTCP:LISTEN) && sleep 1; curl -s -m 2 http://127.0.0.1:3000/ || echo gone', 'gone'),
  B('clean up', 'pkill -f listen.5173; pkill -f tmp/dev/node_modules; echo ok', 'ok'),
]))
P
echo '{"mcpServers":{"demo":{"command":"python3","args":["'"$here"'/mcp.py"]}}}' > $W/mcp.json
(python3 "$here/api.py" 8123 $W/steps.json $W/log > $W/api.err 2>&1 &); sleep 1
( for i in $(seq 200); do sleep 1; nc -z 127.0.0.1 5173 2>/dev/null && nc -z 127.0.0.1 3000 2>/dev/null && { sleep 1; for p in 3000 5173; do echo "port $p, by another device in the network: $(sudo python3 "$here/outsider.py" $p 2>&1 | tail -1)"; done; break; }; done > $W/outside ) &
ANTHROPIC_API_KEY=made-up ANTHROPIC_BASE_URL=http://127.0.0.1:8123 CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC=1 perl -e 'alarm 540; exec @ARGV' ${LAUNCH:-bash "$here/../../onlyvpn.sh" code} -p go --mcp-config $W/mcp.json --allowedTools "Write Edit Bash mcp__demo__hello" < /dev/null > $W/out 2>&1; tail -4 $W/out | cut -c1-300
python3 - <<'P'
import json, re
steps = json.load(open('/tmp/features/steps.json')); got = {}
try:
    for l in open('/tmp/features/log'): d = json.loads(l); got[d['step']] = d
except OSError: pass
for i, s in enumerate(steps):
    d = got.get(i); ok = d and re.search(s['want'], d['said']); print('%s %-38s %s' % ('works ' if ok else 'FAILS ' if d else 'not run', s['title'], (d['said'].replace('\n', ' / ')[-230 if not ok else -90:] if d else '')))
P
cat $W/outside; kill "$(cat /tmp/victim)" 2>/dev/null; pkill -f test/api.py; true
