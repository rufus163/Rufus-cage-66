// Behind Claude Guard's wall Windows does not answer for the name "localhost", as what it needs for that also has the address of your router in it.
// So Node gets the answer here, for this one name and those that end with it. All other names go the usual way.
'use strict';
(function () {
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
