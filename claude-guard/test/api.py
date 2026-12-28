#!/usr/bin/env python3
"""A stand-in for Anthropic's servers, so that the real Claude Code can be tried without an account: api.py PORT STEPS LOG [FIRST]
It asks Claude Code to use one tool after the other, as listed in STEPS, and writes down what came back. FIRST: a file for the first question as it was sent."""
import http.server, json, sys
steps, log = json.load(open(sys.argv[2])), open(sys.argv[3], 'a')
def text(c): return c if isinstance(c, str) else '\n'.join(x.get('text', '') for x in c or [])
class H(http.server.BaseHTTPRequestHandler):
    protocol_version = 'HTTP/1.1'
    def log_message(self, *a): pass
    def give(self, kind, b): self.send_response(200); self.send_header('Content-Type', kind); self.send_header('Content-Length', str(len(b))); self.end_headers(); self.wfile.write(b)
    def do_HEAD(self): self.give('text/plain', b'')
    def do_GET(self): self.give('application/json', b'{}')
    def do_POST(self):
        q = json.loads(self.rfile.read(int(self.headers.get('Content-Length', 0))) or b'{}')
        if 'messages' not in self.path or 'count_tokens' in self.path: return self.give('application/json', b'{"input_tokens": 1}')
        if len(sys.argv) > 4 and q.get('tools'): open(sys.argv[4], 'a').write(json.dumps(q) + '\n')
        done = {}
        for m in q.get('messages', []):
            for c in m['content'] if isinstance(m['content'], list) else []:
                if c.get('type') == 'tool_result': done[c['tool_use_id']] = (bool(c.get('is_error')), text(c.get('content')))
        n = len(done); have = {t['name'] for t in q.get('tools', [])}
        if n and ('toolu_%03d' % (n - 1)) in done: bad, said = done['toolu_%03d' % (n - 1)]; print(json.dumps({'step': n - 1, 'title': steps[n - 1]['title'], 'error': bad, 'said': said}), file=log, flush=True)
        if have and n < len(steps): s = steps[n]; block = {'type': 'tool_use', 'id': 'toolu_%03d' % n, 'name': s['tool'], 'input': {}}; delta = {'type': 'input_json_delta', 'partial_json': json.dumps(s['input'])}; why = 'tool_use'
        else: block = {'type': 'text', 'text': ''}; delta = {'type': 'text_delta', 'text': 'All steps done.'}; why = 'end_turn'
        about = {'id': 'msg_%d' % n, 'type': 'message', 'role': 'assistant', 'model': q.get('model', 'x'), 'content': [], 'stop_reason': None, 'stop_sequence': None, 'usage': {'input_tokens': 1, 'output_tokens': 1}}
        if not q.get('stream'):
            about.update(content=[dict(block, input=json.loads(delta['partial_json'])) if why == 'tool_use' else {'type': 'text', 'text': delta['text']}], stop_reason=why); return self.give('application/json', json.dumps(about).encode())
        events = [('message_start', {'message': about}), ('content_block_start', {'index': 0, 'content_block': block}), ('content_block_delta', {'index': 0, 'delta': delta}), ('content_block_stop', {'index': 0}), ('message_delta', {'delta': {'stop_reason': why, 'stop_sequence': None}, 'usage': {'output_tokens': 1}}), ('message_stop', {})]
        self.give('text/event-stream', ''.join('event: %s\ndata: %s\n\n' % (k, json.dumps(dict(v, type=k))) for k, v in events).encode())
http.server.ThreadingHTTPServer(('127.0.0.1', int(sys.argv[1])), H).serve_forever()
