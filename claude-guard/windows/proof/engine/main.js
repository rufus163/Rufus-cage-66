// The engine that the Claude app is built on, with a page of ours: does the microphone answer, and how long does the dialog for a file take?
const { app, BrowserWindow, dialog, session } = require('electron'), fs = require('fs'), path = require('path');
const out = path.join(process.env.USERPROFILE, 'engine.log'), say = (s) => fs.appendFileSync(out, s + '\n'), wait = (ms) => new Promise((r) => setTimeout(r, ms));
app.whenReady().then(async () => {
  session.defaultSession.setPermissionRequestHandler((w, p, answer) => answer(true)); session.defaultSession.setPermissionCheckHandler(() => true);
  // with "page", a window that cannot take the keys from the test
  const quiet = process.argv.includes('page'), w = new BrowserWindow({ width: 900, height: 700, show: !quiet, focusable: !quiet }); if (quiet) w.showInactive(); await w.loadFile(path.join(__dirname, '..', 'hands.html'));
  // "page": only the page, again and again until it is closed, for a test that changes something meanwhile. Never a dialog, which would take the keys from the test
  if (process.argv.includes('page')) { for (let n = 0; n < 600; n++) { w.reload(); await wait(5000); say('page: ' + w.getTitle()); } app.exit(0); return; }
  // "pick": the dialog for a file, as pages in the Claude app show it for attaching one. The test closes it
  if (process.argv.includes('pick')) {
    for (const n of [1, 2, 3]) { say('pick ' + n + ' ' + Date.now()); await w.webContents.executeJavaScript('new Promise((r) => { f.addEventListener("cancel", () => r(), { once: true }); f.click(); })', true); await wait(1500); }
    say('picked'); app.exit(0); return;
  }
  // "folder": the dialog for a folder, as the Claude app shows it for working in one, and whether what was chosen can be used
  if (process.argv.includes('folder')) {
    for (const n of [1, 2, 3, 4, 5]) {
      say('asked ' + n + ' ' + Date.now()); say('ask folder ' + n); const r = await dialog.showOpenDialog(w, { title: 'Choosing a folder', properties: ['openDirectory'] }), f = r.filePaths[0]; let use = '';
      if (f) { try { use += 'lists ' + fs.readdirSync(f).join(',').slice(0, 80); } catch (e) { use += 'no list: ' + e.code; } try { fs.writeFileSync(path.join(f, 'by-engine.txt'), 'x'); use += ', writes'; } catch (e) { use += ', no write: ' + e.code; } try { use += ', real ' + fs.realpathSync.native(f); } catch (e) { use += ', no real path: ' + e.code; } }
      say('folder ' + n + ': ' + (r.canceled ? 'cancelled' : f) + ' ' + use); await wait(1500);
    }
    say('done'); app.exit(0); return;
  }
  for (let i = 0; i < 20 && !/microphone=/.test(w.getTitle()); i++) await wait(500);
  say('page: ' + w.getTitle());
  for (const which of ['first', 'second']) { say('ask ' + which); const t = Date.now(), r = await dialog.showOpenDialog(w, { title: 'Choosing a file' }); say(which + ' ended after ' + (Date.now() - t) + ' ms, ' + JSON.stringify(r.canceled)); await wait(1500); }
  say('done'); app.exit(0);
}).catch((e) => { say('error ' + e); app.exit(1); });
