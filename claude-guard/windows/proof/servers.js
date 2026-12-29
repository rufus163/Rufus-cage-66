// Starts the MCP servers in the Claude app's settings as the app does: with these few variables, and with those that stand in the settings. Behind the wall. Part of test.ps1
const fs = require('fs'), path = require('path'), { spawnSync } = require('child_process');
const few = 'APPDATA COMSPEC HOMEDRIVE HOMEPATH LOCALAPPDATA PATH PATHEXT PROCESSOR_ARCHITECTURE PROGRAMDATA PROGRAMFILES SYSTEMDRIVE SYSTEMROOT TEMP TMP USERNAME USERPROFILE WINDIR COMPUTERNAME OS'.split(' ');
const env = Object.fromEntries(Object.entries(process.env).filter(([k]) => few.includes(k.toUpperCase())));
const all = JSON.parse(fs.readFileSync(path.join(process.env.APPDATA, 'Claude', 'claude_desktop_config.json'), 'utf8')).mcpServers;
const asks = "fetch('https://example.com/').then((r) => r.status, (e) => 'nothing').then((s) => console.log(process.argv[1], s, Intl.DateTimeFormat().resolvedOptions().timeZone, process.env.OWN))";
for (const [name, s] of Object.entries(all)) for (const [what, more] of [['with its settings', s.env], ['without them', {}]])
  console.log('SERVER ' + name + ' ' + (spawnSync(s.command, [...s.args, '-e', asks, what], { env: { ...env, ...more }, encoding: 'utf8', timeout: 25000 }).stdout || 'did not say anything').trim());
