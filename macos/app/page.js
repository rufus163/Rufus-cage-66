// Runs in the desktop's page before its own code. SCALE is filled in by the app.
(() => {
  // The desktop draws at a fixed scale, so keep it when the window moves to a monitor with another one.
  Object.defineProperty(window, 'devicePixelRatio', { get: () => SCALE, configurable: true });
  for (const name of ['RTCPeerConnection', 'webkitRTCPeerConnection'])
    try { Object.defineProperty(window, name, { value: undefined, writable: false, configurable: false }); } catch { /* already gone */ }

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
