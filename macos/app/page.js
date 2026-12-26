// Runs in the desktop's page before its own code. SCALE and WAYLAND are filled in by the app.
(() => {
  // The desktop draws at a fixed scale, so keep it when the window moves to a monitor with another one.
  Object.defineProperty(window, 'devicePixelRatio', { get: () => SCALE, configurable: true });
  for (const name of ['RTCPeerConnection', 'webkitRTCPeerConnection'])
    try { Object.defineProperty(window, name, { value: undefined, writable: false, configurable: false }); } catch { /* already gone */ }

  // As many pictures a second as the screen shows, so 120 on a 120 Hz one, unless you chose a number yourself
  const rate = `${(location.origin + location.pathname).replace(/[^\w.-]/g, '_')}_framerate`;
  try { if (localStorage.getItem(rate) === null) localStorage.setItem(rate, 'display'); } catch { /* a frame without storage */ }

  // Chrome's engine cuts an emoji typed as a single key in half. Type it the way Linux programs share instead: Ctrl+Shift+U, its number, Space.
  let line;
  if (WAYLAND) Object.defineProperty(window, 'selkiesTransport', { configurable: true, get: () => line, set: (to) => {
    line = to; const send = to?.send; if (!send) return;
    const press = (sym) => { send.call(to, `kd,${sym}`); send.call(to, `ku,${sym}`); };
    const type = (c) => {
      if (c < 0x10000) { press(c < 0x100 ? c : 0x1000000 + c); return; }
      send.call(to, 'kd,65507'); send.call(to, 'kd,65505'); press(85); send.call(to, 'ku,65505'); send.call(to, 'ku,65507');
      for (const digit of c.toString(16)) press(digit.charCodeAt(0));
      press(32);
    };
    to.send = (m, ...more) => {
      const key = typeof m === 'string' && /^k([du]),(\d+)$/.exec(m);
      if (key && key[2] > 0x100ffff) { if (key[1] === 'd') type(key[2] - 0x1000000); return; }
      if (typeof m === 'string' && m.startsWith('co,end,') && /[\u{10000}-\u{10ffff}]/u.test(m)) { for (const c of m.slice(7)) type(c.codePointAt(0)); return; }
      return send.call(to, m, ...more);
    };
  } });

  // A copy made in the cage reaches the Mac without needing a click first. The other way stays Cmd-V only.
  const clip = navigator.clipboard, port = window.webkit?.messageHandlers?.clipboard;
  if (!clip || !port) return;
  const base64 = (blob) => new Promise((ok, no) => {
    const r = new FileReader(); r.onload = () => ok(r.result.slice(r.result.indexOf(',') + 1)); r.onerror = () => no(r.error); r.readAsDataURL(blob);
  });
  Object.defineProperty(clip, 'writeText', { value: async (text) => { await port.postMessage({ text: String(text) }); } });
  Object.defineProperty(clip, 'write', { value: async (items) => {
    const out = {};
    for (const item of items) {
      if (item.types.includes('text/plain')) out.text = await (await item.getType('text/plain')).text();
      if (item.types.includes('image/png')) out.png = await base64(await item.getType('image/png'));
    }
    await port.postMessage(out);
  } });
})();
