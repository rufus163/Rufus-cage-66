// Runs in the desktop's page before its own code. SCALE, WAYLAND and ALONE (Claude Cage Native) are filled in by the app.
(() => {
  // The desktop draws at a fixed scale, so keep it when the window moves to a monitor with another one.
  Object.defineProperty(window, 'devicePixelRatio', { get: () => SCALE, configurable: true });
  for (const name of ['RTCPeerConnection', 'webkitRTCPeerConnection'])
    try { Object.defineProperty(window, name, { value: undefined, writable: false, configurable: false }); } catch { /* already gone */ }

  // As many pictures a second as the screen shows, so 144 on a 144 Hz one, unless you chose a number yourself.
  // Should the page give up on the video, this window goes on at 60, which every PC takes; the next one tries again.
  const rate = `${(location.origin + location.pathname).replace(/[^\w.-]/g, '_')}_framerate`, ours = 'cage_framerate', slow = 'cage_slow';
  try {
    const now = localStorage.getItem(rate), want = sessionStorage.getItem(slow) ? '60' : 'display';
    if (now === null || now === 'display' || now === localStorage.getItem(ours)) { localStorage.setItem(rate, want); localStorage.setItem(ours, want); }
    const report = console.error;
    console.error = (...what) => {
      report.apply(console, what);
      if (!/^This session streams .* cannot decode/.test(String(what[0])) || sessionStorage.getItem(slow)) return;
      sessionStorage.setItem(slow, '1'); location.reload();
    };
  } catch { /* a frame without storage */ }

  // Chrome's engine cuts an emoji typed as a single key in half. Type it the way Linux programs share instead: Ctrl+Shift+U, its number, Space.
  // In a terminal Ctrl+V is no paste but a key for the program in there. Claude Code fetches pictures with it, and so it
  // stays for those. Text is pasted with Ctrl+Shift+V. `cageTerminal` is set by the app: is a terminal in front?
  let line, ctrl = false, text = false, shifted = false;
  window.addEventListener('paste', (e) => { text = [...(e.clipboardData?.types ?? [])].includes('text/plain'); }, true);
  window.cagePress = (...keys) => { for (const k of keys) line?.send(`kd,${k}`); for (const k of keys.reverse()) line?.send(`ku,${k}`); };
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
      const key = typeof m === 'string' && /^k([du]),(\d+)$/.exec(m), down = key?.[1] === 'd';
      if (key && (key[2] === '65507' || key[2] === '65508')) ctrl = down;
      if (key && key[2] === '118') {
        if (down && ctrl && text && window.cageTerminal && !shifted) { shifted = true; send.call(to, 'kd,65505'); }
        if (!down && shifted) { shifted = false; send.call(to, m); send.call(to, 'ku,65505'); return; }
      }
      if (key && key[2] > 0x100ffff) { if (key[1] === 'd') type(key[2] - 0x1000000); return; }
      if (typeof m === 'string' && m.startsWith('co,end,') && /[\u{10000}-\u{10ffff}]/u.test(m)) { for (const c of m.slice(7)) type(c.codePointAt(0)); return; }
      return send.call(to, m, ...more);
    };
  } });


  // The app itself, for what only Windows can do
  const app = window.chrome?.webview, clip = navigator.clipboard;
  if (!app || !clip) return;
  const style = (rules) => document.addEventListener('DOMContentLoaded', () => { document.head.append(Object.assign(document.createElement('style'), { textContent: rules })); });
  style('a[href*="/citation"] { display: none }');                                        // links out are blocked
  // Claude Cage Native has no panel at the side. Its Microphone menu does what the button in there would.
  if (ALONE) style('.toggle-handle, aside.sidebar { display: none !important }');
  window.cageMicrophone = (enabled) => window.postMessage({ type: 'pipelineControl', pipeline: 'microphone', enabled }, location.origin);
  Element.prototype.requestFullscreen = async () => { app.postMessage('!fullscreen'); };   // the app's own full screen; again to leave it

  // Files dropped here or chosen with "Upload Files" go through the app, which takes the place out of photos first
  const hand = (what, files) => { if (files?.length) app.postMessageWithAdditionalObjects(what, files); };
  const held = (e) => [...(e.dataTransfer?.types ?? [])].includes('Files');
  window.addEventListener('dragover', (e) => { if (held(e)) { e.preventDefault(); e.stopImmediatePropagation(); e.dataTransfer.dropEffect = 'copy'; } }, true);
  window.addEventListener('drop', (e) => { if (held(e)) { e.preventDefault(); e.stopImmediatePropagation(); hand('!drop', e.dataTransfer.files); } }, true);
  window.addEventListener('change', (e) => {
    const input = e.target; if (input?.type !== 'file' || !input.files.length || /image/.test(input.accept)) return;
    e.stopImmediatePropagation(); hand('!upload', input.files); input.value = '';
  }, true);
  // "Upload Image" puts one on the clipboard in the cage, and on yours too, or your next Ctrl-V would put back what was there
  const png = async (picture) => {
    const bitmap = await createImageBitmap(picture), c = document.createElement('canvas');
    c.width = bitmap.width; c.height = bitmap.height; c.getContext('2d').drawImage(bitmap, 0, 0); bitmap.close();
    return new Promise((ok, no) => c.toBlob((b) => (b ? ok(b) : no(new Error('not a picture'))), 'image/png'));
  };
  window.addEventListener('message', async (e) => {
    const m = e.data; if (e.origin !== location.origin || m?.type !== 'clipboardImageUpdate' || !m.imageBlob || m.ready) return;
    e.stopImmediatePropagation();
    const imageBlob = await png(m.imageBlob).catch(() => null); if (!imageBlob) return;
    send(undefined, await base64(imageBlob)); window.postMessage({ ...m, imageBlob, ready: true }, location.origin);
  });

  // Windows' clipboard is handed over when you press Ctrl-V, and at no other time. The app refuses anything else; said here
  // as well, so that the page does not keep asking.
  const no = async () => { throw new DOMException('Press Ctrl-V', 'NotAllowedError'); };
  Object.defineProperty(clip, 'read', { value: no });
  Object.defineProperty(clip, 'readText', { value: no });
  const query = navigator.permissions.query.bind(navigator.permissions);
  Object.defineProperty(navigator.permissions, 'query', { value: async (what) => {
    if (what?.name !== 'clipboard-read') return query(what);
    const status = await query({ name: 'geolocation' });      // a real one, so that it can be listened to
    Object.defineProperty(status, 'state', { value: 'denied' });
    return status;
  } });

  // Windows ends lines with two characters, and a terminal in the cage would take that for pressing Return twice
  window.addEventListener('paste', (e) => {
    const text = e.clipboardData?.getData('text/plain'); if (!text?.includes('\r')) return;
    e.preventDefault(); e.stopImmediatePropagation();
    const clean = new DataTransfer(); clean.setData('text/plain', text.replace(/\r\n?/g, '\n'));
    e.target.dispatchEvent(new ClipboardEvent('paste', { clipboardData: clean, bubbles: true, cancelable: true }));
  }, true);

  // A copy made in the cage reaches Windows without needing a click first. As text: its length, a colon, itself, then a picture
  const send = (text, png) => app.postMessage(`${text === undefined ? -1 : text.length}:${text ?? ''}${png ?? ''}`);
  const base64 = (blob) => new Promise((ok, fail) => {
    const r = new FileReader(); r.onload = () => ok(r.result.slice(r.result.indexOf(',') + 1)); r.onerror = () => fail(r.error); r.readAsDataURL(blob);
  });
  Object.defineProperty(clip, 'writeText', { value: async (text) => { send(String(text)); } });
  Object.defineProperty(clip, 'write', { value: async (items) => {
    const out = {};
    for (const item of items) {
      if (item.types.includes('text/plain')) out.text = await (await item.getType('text/plain')).text();
      if (item.types.includes('image/png')) out.png = await base64(await item.getType('image/png'));
    }
    send(out.text, out.png);
  } });
})();
