#!/usr/bin/env python3
"""A tiny extension (MCP server) to try: it answers over standard input and output, as most do."""
import json, sys, urllib.request
for line in sys.stdin:
    q = json.loads(line); m = q.get('method')
    if 'id' not in q: continue
    if m == 'initialize': r = {'protocolVersion': q['params']['protocolVersion'], 'capabilities': {'tools': {}}, 'serverInfo': {'name': 'demo', 'version': '1'}}
    elif m == 'tools/list': r = {'tools': [{'name': 'hello', 'description': 'Says hello, and what it got from the internet', 'inputSchema': {'type': 'object', 'properties': {}}}]}
    elif m == 'tools/call':
        try: got = urllib.request.urlopen('https://api.github.com/zen', timeout=8).status
        except Exception as e: got = repr(e)
        r = {'content': [{'type': 'text', 'text': 'hello from the extension, the internet says %s' % got}]}
    else: r = {}
    print(json.dumps({'jsonrpc': '2.0', 'id': q['id'], 'result': r}), flush=True)
