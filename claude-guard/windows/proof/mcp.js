// The smallest MCP server: one tool that adds two numbers
require('readline').createInterface({ input: process.stdin }).on('line', (l) => {
  let m; try { m = JSON.parse(l); } catch { return; } if (process.env.HELPER_LOG) require('fs').appendFileSync(process.env.HELPER_LOG, m.method + ' ' + ((m.params || {}).clientInfo || {}).name + '\n'); const say = (result) => console.log(JSON.stringify({ jsonrpc: '2.0', id: m.id, result }));
  if (m.method === 'initialize') say({ protocolVersion: m.params.protocolVersion, capabilities: { tools: {} }, serverInfo: { name: 'helper', version: '1.0.0' } });
  else if (m.method === 'tools/list') say({ tools: [{ name: 'add', description: 'Adds two numbers', inputSchema: { type: 'object', properties: { a: { type: 'number' }, b: { type: 'number' } }, required: ['a', 'b'] } }] });
  else if (m.method === 'tools/call') say({ content: [{ type: 'text', text: String(m.params.arguments.a + m.params.arguments.b) }] });
  else if (m.id !== undefined) say({});
});
