// Which folders the engine of the Claude app takes for its own, and whether the real path of a file comes out: the app asks for both
const { app, safeStorage } = require('electron'), fs = require('fs'), real = require('original-fs').promises.realpath;
app.whenReady().then(async () => {
  const say = [], safe = (f) => { try { return f(); } catch (e) { return 'error ' + (e.code || e.message); } };
  for (const n of ['home', 'appData', 'userData', 'sessionData', 'temp', 'logs', 'crashDumps', 'desktop', 'downloads']) say.push(`engine ${n} = ` + safe(() => app.getPath(n)));
  for (const p of [app.getPath('home'), app.getPath('userData'), app.getPath('desktop')]) say.push(`engine real path of ${p} = ` + await real(p).catch(e => 'error ' + e.code));
  say.push('engine can encrypt = ' + safe(() => safeStorage.decryptString(safeStorage.encryptString('yes'))));
  fs.writeFileSync('C:\\cg\\place\\electron.new', say.join('\n')); fs.renameSync('C:\\cg\\place\\electron.new', 'C:\\cg\\place\\electron.txt'); app.exit(0);
});
