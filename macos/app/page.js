// Runs in the desktop's page before its own code. SCALE, WAYLAND and ALONE (Claude Cage Native) are filled in by the app.
(() => {
  // The desktop draws at a fixed scale, so keep it when the window moves to a monitor with another one.
  Object.defineProperty(window, 'devicePixelRatio', { get: () => SCALE, configurable: true });
  for (const name of ['RTCPeerConnection', 'webkitRTCPeerConnection'])
    try { Object.defineProperty(window, name, { value: undefined, writable: false, configurable: false }); } catch { /* already gone */ }

  // As many pictures a second as the screen shows, so 120 on a 120 Hz one, unless you chose a number yourself.
  // Should the page give up on the video, this window goes on at 60, which every Mac takes; the next one tries again.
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

  // Safari's engine turns H.264 away by its label alone above level 5.2, and a large window at 120 is level 6. The Mac's
  // decoder takes it, so call it 5.2, in the label and in the video's own header. Runs here and in the page's workers.
  const relabel = () => {
    const Decoder = self.VideoDecoder, Chunk = self.EncodedVideoChunk, most = 52;
    if (!Decoder || !Chunk) return;
    const view = (d) => (ArrayBuffer.isView(d) ? new Uint8Array(d.buffer, d.byteOffset, d.byteLength) : new Uint8Array(d));
    const header = (b, at) => { if ((b[at] & 31) === 7 && b[at + 3] > most) b[at + 3] = most; };
    const video = (b) => {
      if (b[0] === 0 && b[1] === 0 && (b[2] === 1 || (b[2] === 0 && b[3] === 1))) {
        for (let i = 0; i < Math.min(b.length - 6, 96); i++) if (b[i] === 0 && b[i + 1] === 0 && b[i + 2] === 1) header(b, i + 3);
      } else for (let i = 0; i + 8 < Math.min(b.length, 200);) {
        const size = (b[i] << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3]) >>> 0; if (!size || i + 4 + size > b.length) return;
        header(b, i + 4); i += 4 + size;
      }
    };
    const plain = (c) => {
      if (!/^avc[13]\.[0-9a-f]{6}$/i.test(c?.codec) || parseInt(c.codec.slice(-2), 16) <= most) return c;
      const out = { ...c, codec: c.codec.slice(0, -2) + most.toString(16) };
      if (c.description) { const d = view(c.description).slice(); if (d[3] > most) d[3] = most; header(d, 8); out.description = d; }
      return out;
    };
    const can = Decoder.isConfigSupported, configure = Decoder.prototype.configure;
    Decoder.isConfigSupported = (c) => can.call(Decoder, plain(c));
    Decoder.prototype.configure = function (c) { return configure.call(this, plain(c)); };
    self.EncodedVideoChunk = new Proxy(Chunk, { construct: (real, [init]) => { video(view(init.data)); return new real(init); } });
  };
  relabel();
  window.Blob = new Proxy(window.Blob, { construct: (real, args) => {
    if (typeof args[0]?.[0] === 'string' && args[0][0].includes('new VideoDecoder')) args[0] = [`(${relabel})();\n`, ...args[0]];
    return new real(...args);
  } });

  // Chrome's engine cuts an emoji typed as a single key in half. Type it the way Linux programs share instead: Ctrl+Shift+U, its number, Space.
  // In a terminal Ctrl+V is no paste but a key for the program in there. Claude Code fetches pictures with it, and so it
  // stays for those. Text is pasted with Ctrl+Shift+V. `cageTerminal` is set by the app: is a terminal in front?
  let line, ctrl = false, text = false, shifted = false;
  window.addEventListener('paste', (e) => { text = [...(e.clipboardData?.types ?? [])].includes('text/plain'); }, true);
  for (const how of ['read', 'readText']) {      // the page's other way to the clipboard
    const real = window.Clipboard?.prototype[how];
    if (real) window.Clipboard.prototype[how] = async function () { const got = await real.call(this); text = typeof got === 'string' ? got !== '' : got.some((i) => i.types.includes('text/plain')); return got; };
  }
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

  // Pictures from a Mac are often TIFF or HEIC; Linux programs want PNG.
  const png = async (picture) => {
    if (picture.type === 'image/png') return picture;
    const bitmap = await createImageBitmap(picture), c = document.createElement('canvas');
    c.width = bitmap.width; c.height = bitmap.height; c.getContext('2d').drawImage(bitmap, 0, 0); bitmap.close();
    return new Promise((ok, no) => c.toBlob((b) => (b ? ok(b) : no(new Error('not a picture'))), 'image/png'));
  };
  let pasting = false; const file = DataTransferItem.prototype.getAsFile;
  window.addEventListener('paste', () => { pasting = true; setTimeout(() => { pasting = false; }); }, true);
  DataTransferItem.prototype.getAsFile = function () {
    const f = file.call(this);
    return pasting && f && /^image\/(?!png$)/.test(f.type) ? { type: 'image/png', name: f.name, arrayBuffer: async () => (await png(f)).arrayBuffer() } : f;
  };
  // "Upload Image" in the panel. The picture goes on the Mac's clipboard too: Cmd-V hands that one over, and would
  // otherwise put back whatever you had copied there before.
  window.addEventListener('message', async (e) => {
    const m = e.data; if (e.origin !== location.origin || m?.type !== 'clipboardImageUpdate' || !m.imageBlob || m.ready) return;
    e.stopImmediatePropagation();
    const imageBlob = await png(m.imageBlob).catch(() => m.imageBlob);
    if (imageBlob.type === 'image/png') for (let i = 0; i < 20; i++) {     // the app takes it once its window is in front again after the file dialog
      try { await navigator.clipboard.write([new ClipboardItem({ 'image/png': imageBlob })]); break; } catch { await new Promise((ok) => setTimeout(ok, 150)); }
    }
    window.postMessage({ ...m, imageBlob, ready: true }, location.origin);
  });

  // A copy made in the cage reaches the Mac without needing a click first. The other way stays Cmd-V only.
  // Claude Cage Native has no panel at the side. Its Microphone menu does what the button in there would.
  if (ALONE) document.addEventListener('DOMContentLoaded', () => { document.head.append(Object.assign(document.createElement('style'), { textContent: '.toggle-handle, aside.sidebar { display: none !important }' })); });
  window.cageMicrophone = (enabled) => window.postMessage({ type: 'pipelineControl', pipeline: 'microphone', enabled }, location.origin);
  const clip = navigator.clipboard, port = window.webkit?.messageHandlers?.clipboard;
  if (!clip || !port) return;
  Element.prototype.requestFullscreen = async () => { await port.postMessage({ fullscreen: true }); };     // the Mac's own full screen; again to leave it
  document.addEventListener('DOMContentLoaded', () => { document.head.append(Object.assign(document.createElement('style'), { textContent: 'a[href*="/citation"] { display: none }' })); });     // links out are blocked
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
