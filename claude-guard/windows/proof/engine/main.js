// The engine that the Claude app is built on, with a page of ours: does the microphone answer, and how long does the dialog for a file take?
const { app, BrowserWindow, dialog, session } = require('electron'), fs = require('fs'), path = require('path');
const out = path.join(process.env.USERPROFILE, 'engine.log'), say = (s) => fs.appendFileSync(out, s + '\n'), wait = (ms) => new Promise((r) => setTimeout(r, ms));
app.whenReady().then(async () => {
  session.defaultSession.setPermissionRequestHandler((w, p, answer) => answer(true)); session.defaultSession.setPermissionCheckHandler(() => true);
  const w = new BrowserWindow({ width: 900, height: 700 }); await w.loadFile(path.join(__dirname, '..', 'hands.html'));
  // "page": only the page, again and again, for a test that changes something meanwhile
  if (process.argv.includes('page')) for (let n = 0; n < 60; n++) { w.reload(); await wait(5000); say('page: ' + w.getTitle()); }
  for (let i = 0; i < 20 && !/microphone=/.test(w.getTitle()); i++) await wait(500);
  say('page: ' + w.getTitle());
  for (const which of ['first', 'second']) { say('ask ' + which); const t = Date.now(), r = await dialog.showOpenDialog(w, { title: 'Choosing a file' }); say(which + ' ended after ' + (Date.now() - t) + ' ms, ' + JSON.stringify(r.canceled)); await wait(1500); }
  say('done'); app.exit(0);
}).catch((e) => { say('error ' + e); app.exit(1); });
