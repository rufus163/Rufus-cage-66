// Runs behind the wall, started by Claude Code. Does what the test writes into do.txt, one line after the other: opens a link the way programs in a terminal do, runs a server, or ends it
const fs = require('fs'), http = require('http'), { spawn } = require('child_process'), servers = {}; let at = 0;
const log = (s) => fs.appendFileSync('did.txt', s + '\n');
process.on('uncaughtException', (e) => log('error ' + e.message));
setInterval(() => {
  let all; try { all = fs.readFileSync('do.txt', 'utf8').split(/\r?\n/).filter(Boolean); } catch { return; }
  while (at < all.length) {
    const [what, of] = all[at++].split(' ');
    if (what === 'open') spawn(process.env.BROWSER, [of], { stdio: 'ignore' }).on('exit', (n) => log('opened ' + of + ' ' + n));
    if (what === 'serve') servers[of] = http.createServer((q, r) => { log('asked ' + of + ' ' + q.url); r.setHeader('content-type', 'text/html'); r.end('<title>made-up-' + of + '</title><h1>made up ' + of); }).listen(+of, 'localhost', () => log('serves ' + of));
    if (what === 'end') { servers[of].close(); servers[of].closeAllConnections(); log('ended ' + of); }
  }
}, 200);
log('ready');
