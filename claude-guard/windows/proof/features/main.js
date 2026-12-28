// What an app like Claude does besides the internet, small things too: electron.exe FOLDER, and FEATURES_OUT is the file that it says it in, again every second
const { app, BrowserWindow, Notification, globalShortcut, powerSaveBlocker, nativeTheme, Tray, nativeImage, safeStorage, clipboard, desktopCapturer, shell, session, powerMonitor } = require('electron'), fs = require('fs'), path = require('path'), http = require('http');
const out = process.env.FEATURES_OUT, did = { shortcut: 0, notified: 'nothing' }, wait = (ms) => new Promise((r) => setTimeout(r, ms)), put = () => { try { fs.writeFileSync(out + '.new', JSON.stringify(did)); fs.renameSync(out + '.new', out); } catch (e) { } };
const one = async (name, f) => { try { did[name] = await Promise.race([f(), wait(9000).then(() => 'no answer')]); } catch (e) { did[name] = 'error ' + (e.message || e); } put(); };
app.setAppUserModelId('claude.guard.features'); let keep = [];
app.whenReady().then(async () => {
  session.defaultSession.setPermissionRequestHandler((w, p, answer) => answer(true)); session.defaultSession.setPermissionCheckHandler(() => true);
  await one('shortcut registered', () => globalShortcut.register('Control+Alt+Shift+F9', () => { did.shortcut++; put(); }));
  await one('keeps awake', () => powerSaveBlocker.isStarted(powerSaveBlocker.start('prevent-app-suspension')) && powerSaveBlocker.isStarted(powerSaveBlocker.start('prevent-display-sleep')));
  did.dark = nativeTheme.shouldUseDarkColors; nativeTheme.on('updated', () => { did.dark = nativeTheme.shouldUseDarkColors; put(); });
  await one('icon next to the clock', () => { const t = new Tray(nativeImage.createFromBitmap(Buffer.alloc(16 * 16 * 4, 200), { width: 16, height: 16 })); keep.push(t); const b = t.getBounds(); return b.width + 'x' + b.height; });
  await one('sign-in kept safe', () => safeStorage.isEncryptionAvailable() && safeStorage.decryptString(safeStorage.encryptString('made up')) === 'made up');
  await one('clipboard', () => { clipboard.writeText('from the test'); return clipboard.readText() === 'from the test'; });
  await one('screenshot', async () => { const s = await desktopCapturer.getSources({ types: ['screen'], thumbnailSize: { width: 320, height: 180 } }); const b = s[0].thumbnail.toBitmap(), c = new Set(); for (let i = 0; i < b.length; i += 404) c.add(b.readUInt32LE(i - i % 4)); return c.size + ' colours'; });
  await one('idle time', () => powerMonitor.getSystemIdleTime()); await one('graphics', () => app.getGPUFeatureStatus().gpu_compositing);
  const server = http.createServer((q, a) => { a.setHeader('content-type', 'text/html'); a.end('<title>local</title>local'); }); await new Promise((r) => server.listen(8790, 'localhost', r));
  const w = new BrowserWindow({ width: 500, height: 300, show: true }); keep.push(w);
  await one('page from a local server', async () => { await w.loadURL('http://localhost:8790/'); return w.getTitle(); });
  await one('voice, listening', () => w.webContents.executeJavaScript(`navigator.mediaDevices.getUserMedia({ audio: true }).then((s) => s.getAudioTracks()[0].readyState, (e) => e.name)`));
  await one('voice, speaking', () => w.webContents.executeJavaScript(`new Promise((r) => { const n = () => speechSynthesis.getVoices().length; speechSynthesis.onvoiceschanged = () => r(n() + ' voices'); if (n()) r(n() + ' voices'); setTimeout(() => r(n() + ' voices'), 5000); })`));
  await one('sound', () => w.webContents.executeJavaScript(`(async () => { const a = new AudioContext(); await Promise.race([a.resume(), new Promise((r) => setTimeout(r, 2000))]); return a.state; })()`));
  await one('location', () => w.webContents.executeJavaScript(`new Promise((r) => navigator.geolocation.getCurrentPosition(() => r('FOUND'), (e) => r('refused ' + e.code), { timeout: 7000 }))`));
  await one('Notification supported', () => Notification.isSupported());
  const n = new Notification({ title: 'A test of notifications', body: 'From an app like Claude' }); keep.push(n); n.on('show', () => { did.notified = 'shown'; put(); }); n.on('failed', (e, why) => { did.notified = 'failed: ' + why; put(); }); n.show(); await wait(3000);
  const folder = path.normalize(process.env.FEATURES_FOLDER); put(); for (let i = 0; i < 600 && !fs.existsSync(out + '.go'); i++) await wait(500);
  await one('open a folder', () => shell.openPath(folder).then((e) => e || 'opened')); await wait(12000);
  await one('show a file in its folder', () => { shell.showItemInFolder(path.join(folder, 'letter.txt')); return 'asked'; }); await wait(7000); did.done = true; put();
  await wait(+(process.env.FEATURES_WAIT || 60) * 1000); app.exit(0);
}).catch((e) => { did.error = '' + e; put(); app.exit(1); });
