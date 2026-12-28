// The engine that the Claude app is built on, and what it says about where this PC is: electron.exe FOLDER OUT. The program itself, a page, and a helper process
const { app, BrowserWindow, utilityProcess } = require('electron'), fs = require('fs'), path = require('path');
const out = process.env.ZONE_OUT, all = { tz: process.env.TZ }, safe = (f) => { try { return f(); } catch (e) { return 'error ' + e.message; } };
const says = `(() => { const d = new Date(), o = Intl.DateTimeFormat().resolvedOptions(); return { zone: o.timeZone, offset: -d.getTimezoneOffset() / 60, date: d.toString(), locale: o.locale, text: d.toLocaleString(), number: (1234.5).toLocaleString(), languages: typeof navigator === 'object' && navigator.languages ? navigator.languages.join(',') : '' }; })()`;
app.whenReady().then(async () => {
  all.main = safe(() => eval(says)); all.app = { locale: safe(() => app.getLocale()), country: safe(() => app.getLocaleCountryCode()), system: safe(() => app.getSystemLocale()), preferred: safe(() => app.getPreferredSystemLanguages().join(',')) };
  const w = new BrowserWindow({ show: false }); await w.loadFile(path.join(__dirname, 'page.html')); all.page = await w.webContents.executeJavaScript(says);
  all.worker = await w.webContents.executeJavaScript(`new Promise(r => { const k = new Worker(URL.createObjectURL(new Blob(['postMessage(' + ${JSON.stringify(says)} + ')']))); k.onmessage = e => r(e.data); k.onerror = e => r('error ' + e.message); })`);
  all.helper = await new Promise((r) => { const p = utilityProcess.fork(path.join(__dirname, 'helper.js')); p.on('message', r); setTimeout(() => r('nothing'), 8000); });
  fs.writeFileSync(out, JSON.stringify(all)); app.exit(0);
}).catch((e) => { fs.writeFileSync(out, JSON.stringify({ error: '' + e })); app.exit(1); });
