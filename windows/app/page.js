// Runs in the desktop's page before its own code. SCALE is filled in by the app.
(() => {
  // The desktop draws at a fixed scale, so keep it when the window moves to a monitor with another one.
  Object.defineProperty(window, 'devicePixelRatio', { get: () => SCALE, configurable: true });
  for (const name of ['RTCPeerConnection', 'webkitRTCPeerConnection'])
    try { Object.defineProperty(window, name, { value: undefined, writable: false, configurable: false }); } catch { /* already gone */ }

  // Windows' clipboard is handed over when you press Ctrl-V, and at no other time. The app refuses anything else; said here
  // as well, so that the page does not keep asking.
  const clip = navigator.clipboard, app = window.chrome?.webview;
  if (!clip || !app) return;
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
