// A program behind the wall that never stops asking: a new connection to one website all the time, and one that it keeps. node loop.js SECONDS. Part of watch.ps1
// It writes down when it got an answer and when not, and why
const net = require('net'), tls = require('tls'), end = Date.now() + 1000 * process.argv[2]; let n = 0;
process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0'; const say = (...a) => console.log(Date.now(), ...a);
function ask(kind, again) {
  const id = kind + ++n, from = Date.now(), s = net.connect(7171, '127.0.0.1'); let head = '', over = false; const done = why => { if (!over) { over = true; say(id, why); s.destroy(); if (again) again(); } };
  s.setTimeout(20000, () => done('nothing')); s.on('error', e => done('error ' + e.code)); s.on('close', () => done('closed')); s.on('connect', () => s.write('CONNECT www.example.org:443 HTTP/1.1\r\nHost: www.example.org:443\r\n\r\n'));
  s.on('data', function first(d) {
    head += d; if (!head.includes('\r\n\r\n')) return; s.removeListener('data', first); if (!/^HTTP\/1\.\d 200/.test(head)) return done('refused: ' + head.split('Claude Guard: ').pop().trim().slice(0, 90));
    const t = tls.connect({ socket: s, servername: 'www.example.org', rejectUnauthorized: false }, () => t.write(`GET /${id} HTTP/1.1\r\nHost: www.example.org\r\n\r\n`)); t.on('error', e => done('error ' + e.code)); t.on('close', () => done('closed'));
    let k = 0; t.on('data', () => { if (kind == 'n') return done('answered ' + (Date.now() - from)); if (!k++) say(id, 'keeps'); setTimeout(() => { if (!over) t.write(`GET /${id}-${k} HTTP/1.1\r\nHost: www.example.org\r\n\r\n`); }, 1000); });
  });
}
const keep = () => { if (Date.now() < end) setTimeout(() => ask('k', keep), 500); }; keep();
const many = setInterval(() => { if (Date.now() < end) ask('n'); else { clearInterval(many); setTimeout(() => process.exit(), 3000); } }, 250);
