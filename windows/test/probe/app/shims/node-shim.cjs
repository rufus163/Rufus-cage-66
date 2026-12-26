// In the sandbox around native commands Windows does not answer two things that Node programs ask, so this does.
// The network cards are hidden, and Node takes that for a crash.
const os = require('os'), cards = os.networkInterfaces;
os.networkInterfaces = () => {
  try { return cards.call(os); } catch {
    return { lo: [{ address: '127.0.0.1', netmask: '255.0.0.0', family: 'IPv4', mac: '00:00:00:00:00:00', internal: true, cidr: '127.0.0.1/8' }] };
  }
};
// That Node uses the proxy it is told to is a trial, and it says so each time.
const emit = process.emit;
process.emit = function (name, w) { return name === 'warning' && w && w.code === 'UNDICI-EHPA' ? false : emit.apply(this, arguments); };
// Windows looks "localhost" up only for programs that may also read this PC's name and what your provider or company calls your network.
const dns = require('dns'), here = /^(.+\.)?localhost\.?$/i;
const answer = o => {
  const family = typeof o === 'number' ? o : ({ IPv4: 4, IPv6: 6 })[o && o.family] || (o && o.family) || 0;
  const all = [{ address: '127.0.0.1', family: 4 }, { address: '::1', family: 6 }].filter(x => !family || x.family === family);
  return o && o.all ? all : all[0];
};
const lookup = dns.lookup, promised = dns.promises.lookup;
dns.lookup = function (name, o, done) {
  if (typeof o === 'function') { done = o; o = {}; }
  if (typeof name !== 'string' || !here.test(name) || typeof done !== 'function') return lookup.apply(this, arguments);
  const a = answer(o); process.nextTick(() => Array.isArray(a) ? done(null, a) : done(null, a.address, a.family)); return {};
};
dns.promises.lookup = function (name, o) { return typeof name === 'string' && here.test(name) ? Promise.resolve(answer(o)) : promised.apply(this, arguments); };
// Where a drive letter leads is not told either, as the same answer gives away the numbers of the drives. Node can also find it out link by link.
const fs = require('fs'), refused = e => e && (e.code === 'EPERM' || e.code === 'EACCES'), slow = fs.realpathSync, slowly = fs.realpath, real = slow.native, really = slowly.native, promise = fs.promises.realpath;
slow.native = (path, o) => { try { return real(path, o); } catch (e) { if (!refused(e)) throw e; return slow(path, o); } };
slowly.native = (path, o, done) => { if (typeof o === 'function') { done = o; o = undefined; } really(path, o, (e, x) => refused(e) ? slowly(path, o, done) : done(e, x)); };
fs.promises.realpath = (path, o) => promise(path, o).catch(e => { if (!refused(e)) throw e; return new Promise((yes, no) => slowly(path, o, (e, x) => e ? no(e) : yes(x))); });
// Windows lets no program in a sandbox make a link to a folder, and npm, pnpm and Yarn need them. goldcage.exe makes them, if both ends are in the shared folder.
const path = require('path'), { symlinkSync, symlink } = fs, promised2 = fs.promises.symlink, far = (to, at) => path.resolve(String(at), '..', String(to)), junction = (type, e) => type === 'junction' && e && e.code === 'EPERM' && process.env.CLAUDE_CAGE_LINKS;
const link = async (to, at, refusal) => {
  await fs.promises.mkdir(at);
  const said = await new Promise(done => {
    const text = Buffer.from(path.resolve(String(at)) + '\0' + far(to, at)), head = Buffer.alloc(5); head.write('L'); head.writeInt32BE(text.length, 1);
    let got = ''; require('net').connect(+process.env.CLAUDE_CAGE_LINKS, '127.0.0.1').on('connect', function () { this.write(Buffer.concat([head, text])); }).on('data', d => { got += d; }).on('error', () => {}).on('close', () => done(got));
  });
  if (said !== 'ok') { await fs.promises.rmdir(at).catch(() => {}); throw refusal; }
};
fs.promises.symlink = (to, at, type) => promised2(to, at, type).catch(e => { if (!junction(type, e)) throw e; return link(to, at, e); });
fs.symlink = (to, at, type, done) => { if (typeof type === 'function') { done = type; type = undefined; } symlink(to, at, type, e => junction(type, e) ? link(to, at, e).then(() => done(null), done) : done(e)); };
fs.symlinkSync = (to, at, type) => {
  try { symlinkSync(to, at, type); } catch (e) {
    if (!junction(type, e)) throw e;
    fs.mkdirSync(at);
    if (require('child_process').spawnSync(path.join(__dirname, '..', 'inside.exe'), ['link', path.resolve(String(at)), far(to, at)], { stdio: 'ignore', windowsHide: true }).status !== 0) { fs.rmdirSync(at); throw e; }
  }
};
// A least-privileged sandbox may make a folder link but not read where it leads. Node's module loader turns each found path into its real
// one, link by link, and gives up when it may not read one. The host reads it instead (see Resolve in Native.cs); failing that, the name
// as written stands in, since going through the link works.
const cannot = e => e && (e.code === 'EPERM' || e.code === 'EACCES' || e.code === 'ELOOP'), slowSync = fs.realpathSync, slowSyncNative = fs.realpathSync.native, slowCb = fs.realpath, slowCbNative = fs.realpath.native, slowProm = fs.promises.realpath, asked = new Map();
// The host reads the link for us and answers with a W: path; only names inside the shared folder are answered. Cached, as a path leads to one place.
const viaHost = p => {
  const key = path.resolve(String(p)); if (asked.has(key)) return asked.get(key);
  let got = key;
  if (process.env.CLAUDE_CAGE_LINKS) { const r = require('child_process').spawnSync(path.join(__dirname, '..', 'inside.exe'), ['resolve', key], { encoding: 'utf8', windowsHide: true }); if (r.status === 0 && r.stdout && /^[A-Za-z]:\\/.test(r.stdout.trim())) got = r.stdout.trim(); }
  asked.set(key, got); return got;
};
fs.realpathSync = (p, o) => { try { return slowSync(p, o); } catch (e) { if (!cannot(e)) throw e; return viaHost(p); } };
fs.realpathSync.native = (p, o) => { try { return slowSyncNative(p, o); } catch (e) { if (!cannot(e)) throw e; try { return slowSync(p, o); } catch (e2) { if (!cannot(e2)) throw e2; return viaHost(p); } } };
fs.realpath = (p, o, done) => { if (typeof o === 'function') { done = o; o = undefined; } slowCb(p, o, (e, x) => cannot(e) ? done(null, viaHost(p)) : done(e, x)); };
fs.realpath.native = (p, o, done) => { if (typeof o === 'function') { done = o; o = undefined; } slowCbNative(p, o, (e, x) => !cannot(e) ? done(e, x) : slowCb(p, o, (e2, y) => cannot(e2) ? done(null, viaHost(p)) : done(e2, y))); };
fs.promises.realpath = (p, o) => slowProm(p, o).catch(e => { if (!cannot(e)) throw e; return viaHost(p); });
require('module').syncBuiltinESMExports();
