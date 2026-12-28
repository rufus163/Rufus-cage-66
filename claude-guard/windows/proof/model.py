# A stand-in for Anthropic's server: python3 model.py PORT LOG STEPS. It writes down what Claude Code sends to it, and answers with STEPS (a JSON
# list of [tool, input]), one after the other, so that Claude Code really edits, runs git and so on, without an account. Each result is written down.
import http.server, json, re, sys, threading
port, out, steps = int(sys.argv[1]), sys.argv[2], json.load(open(sys.argv[3], encoding="utf-8-sig")); lock = threading.Lock(); seen = set()
def say(s):
    with lock, open(out, "a", encoding="utf-8") as f: f.write(s + "\n")
def shape(v, name="", deep=0):
    """What is in there, without long texts"""
    if isinstance(v, dict) and deep < 4: return {k: shape(x, k, deep + 1) for k, x in v.items()}
    if isinstance(v, list): return [shape(v[0], name, deep + 1), f"... {len(v)} in all"] if v else []
    return v if not isinstance(v, str) or len(v) < 160 else v[:150] + f"... ({len(v)} letters)"
class Server(http.server.BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"
    def log_message(self, *a): pass
    def answer(self, body, kind="application/json", code=200):
        self.send_response(code); self.send_header("content-type", kind); self.send_header("content-length", str(len(body))); self.end_headers(); self.wfile.write(body)
    def do_HEAD(self): self.answer(b"")
    def do_GET(self): self.note(None); self.answer(b"{}", code=404)
    def note(self, body):
        path = self.path.split("?")[0]
        if path in seen: return
        seen.add(path); say(f"REQUEST {self.command} {self.path}"); say("  headers " + json.dumps({k: v for k, v in self.headers.items() if k.lower() not in ("authorization", "x-api-key")}, indent=None))
        if body is not None: say("  body " + json.dumps(shape({k: v for k, v in body.items() if k not in ("tools", "messages", "system")}) if isinstance(body, dict) else shape(body)))
    def do_POST(self):
        raw = self.rfile.read(int(self.headers.get("content-length") or 0))
        try: body = json.loads(raw)
        except ValueError: body = {"not JSON": len(raw)}
        self.note(body)
        if len(sys.argv) > 4:
            with lock, open(sys.argv[4], "a", encoding="utf-8") as f: f.write(self.path + "\n" + json.dumps(dict(self.headers)) + "\n" + json.dumps(body, ensure_ascii=False) + "\n")
        if not self.path.split("?")[0].endswith("/messages"): return self.answer(b'{"input_tokens":10}')
        text = json.dumps(body.get("system"), ensure_ascii=False) + json.dumps(body.get("messages"), ensure_ascii=False)
        if body.get("tools") and "told" not in seen:
            seen.add("told"); say("  tools " + " ".join(t["name"] for t in body["tools"]))
            for m in re.finditer(r"(?:\\n|\")([^\\\"]*(?:working directory|Platform|Shell|OS Version|git|email|date|branch|user|Home|Scratchpad|Status|commit)[^\\\"]*(?:\\\\[^\\\"n]*)*)", text): 
                if len(m[1]) < 220 and ":" in m[1]: say("  told " + m[1].strip())
        done = sum(1 for m in body.get("messages", []) if m["role"] == "user" and isinstance(m["content"], list) for c in m["content"] if c.get("type") == "tool_result")
        for n, c in enumerate([c for m in body.get("messages", []) if m["role"] == "user" and isinstance(m["content"], list) for c in m["content"] if c.get("type") == "tool_result"], 1):
            if n in seen: continue
            seen.add(n)
            got = c["content"] if isinstance(c["content"], str) else "\n".join(x.get("text", "") for x in c["content"] or [])
            name = steps[n - 1]; say(f"RESULT {n} {'FAILED' if c.get('is_error') else 'done'} {name[0]} {json.dumps(name[1])[:110]}\n    " + got.strip()[:700].replace("\n", "\n    "))
        tool = steps[done] if body.get("tools") and done < len(steps) else None
        block = {"type": "tool_use", "id": f"toolu_{done:04}", "name": tool[0], "input": {}} if tool else {"type": "text", "text": ""}
        delta = {"type": "input_json_delta", "partial_json": json.dumps(tool[1])} if tool else {"type": "text_delta", "text": "All steps are done."}
        events = [("message_start", {"message": {"id": f"msg_{done:04}", "type": "message", "role": "assistant", "model": body.get("model"), "content": [], "stop_reason": None, "stop_sequence": None, "usage": {"input_tokens": 10, "output_tokens": 1}}}),
            ("content_block_start", {"index": 0, "content_block": block}), ("content_block_delta", {"index": 0, "delta": delta}), ("content_block_stop", {"index": 0}),
            ("message_delta", {"delta": {"stop_reason": "tool_use" if tool else "end_turn", "stop_sequence": None}, "usage": {"output_tokens": 9}}), ("message_stop", {})]
        if not body.get("stream"):
            return self.answer(json.dumps({**events[0][1]["message"], "content": [{**block, "input": tool[1]} if tool else {"type": "text", "text": "All steps are done."}], "stop_reason": "tool_use" if tool else "end_turn"}).encode())
        self.answer("".join(f"event: {k}\ndata: {json.dumps({'type': k, **v})}\n\n" for k, v in events).encode(), "text/event-stream")
http.server.ThreadingHTTPServer(("127.0.0.1", port), Server).serve_forever()
