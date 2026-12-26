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
