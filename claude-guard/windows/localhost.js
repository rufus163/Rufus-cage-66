// Behind Claude Guard's wall Windows does not answer for the name "localhost", as what it needs for that also has the address of your router in it.
// So Node gets the answer here, for this one name and those that end with it. All other names go the usual way.
// Nor does Windows say there where a file really is, if it is asked in one step. Node also knows how to find out step by step, so that is what it does then.
'use strict';
// The time zone that Claude Guard shows, by the name that Git's programs know (see zone.sh): Node knows it by its real one
if (process.env.TZ === 'PST8PDT') process.env.TZ = 'America/Los_Angeles';
(function () {
  if (process.env.CLAUDE_GUARD_LOCALHOST === 'windows') return;      // Windows answers for the name, as you switched it
  try {
    const dns = require('dns'), usual = dns.lookup, promised = dns.promises.lookup;
    const mine = (name) => typeof name === 'string' && /^(?:.+\.)?localhost\.?$/i.test(name);
    const answer = (options) => {
      const o = typeof options === 'number' ? { family: options } : options || {};
      const family = o.family === 'IPv4' ? 4 : o.family === 'IPv6' ? 6 : o.family || 0;
      let all = [{ address: '::1', family: 6 }, { address: '127.0.0.1', family: 4 }];
      if (o.order === 'ipv4first' || !o.order && dns.getDefaultResultOrder && dns.getDefaultResultOrder() === 'ipv4first') all.reverse();
      if (family) all = all.filter((a) => a.family === family);
      return o.all ? all : all[0];
    };
    const lookup = function (name, options, done) {
      if (typeof options === 'function') { done = options; options = {}; }
      if (!mine(name) || typeof done !== 'function') return usual.apply(this, arguments);
      const a = answer(options);
      process.nextTick(() => Array.isArray(a) ? done(null, a) : done(null, a.address, a.family));
      return {};
    };
    Object.defineProperty(lookup, 'name', { value: 'lookup' });
    for (const s of Object.getOwnPropertySymbols(usual)) Object.defineProperty(lookup, s, { value: typeof usual[s] === 'function' ? (name, options) => mine(name) ? Promise.resolve(answer(options)) : usual[s](name, options) : usual[s] });
    dns.lookup = lookup;
    dns.promises.lookup = function (name, options) { return mine(name) ? Promise.resolve(answer(options)) : promised.apply(this, arguments); };
  } catch (e) { /* a program without network functions goes on without */ }
})();
(function () {
  try {
    const fs = require('fs'), refused = (e) => e && (e.code === 'EPERM' || e.code === 'EACCES'), quick = fs.realpathSync.native, later = fs.realpath.native, promised = fs.promises.realpath;
    const steps = (path, options) => { const p = fs.realpathSync(path); const as = typeof options === 'string' ? options : options && options.encoding; return !as || as === 'utf8' || as === 'utf-8' ? p : as === 'buffer' ? Buffer.from(p) : Buffer.from(p).toString(as); };
    fs.realpathSync.native = function (path, options) { try { return quick(path, options); } catch (e) { if (!refused(e)) throw e; return steps(path, options); } };
    fs.realpath.native = function (path, options, done) {
      if (typeof options === 'function') { done = options; options = undefined; }
      return later(path, options, (e, p) => { if (!refused(e)) return done(e, p); let s; try { s = steps(path, options); } catch (x) { return done(x); } done(null, s); });
    };
    fs.promises.realpath = async function (path, options) { try { return await promised(path, options); } catch (e) { if (!refused(e)) throw e; return steps(path, options); } };
    require('module').syncBuiltinESMExports();
  } catch (e) { /* as above */ }
})();
