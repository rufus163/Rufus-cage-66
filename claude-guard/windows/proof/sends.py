# What the Claude app sends, before anybody signs in: for mitmdump -s sends.py. Each kind of request once, with its fields; long texts are cut
import json, os, re, urllib.parse
out = open(os.environ["CG_SENDS"], "a", encoding="utf-8"); seen = {}
def cut(v, deep=0):
    if isinstance(v, dict): return {k: cut(x, deep + 1) for k, x in list(v.items())[:60]} if deep < 6 else "{...}"
    if isinstance(v, list): return [cut(x, deep + 1) for x in v[:2]] + ([f"... {len(v)} in all"] if len(v) > 2 else [])
    return v if not isinstance(v, str) or len(v) < 90 else v[:80] + f"... ({len(v)})"
def request(flow):
    r = flow.request; path = re.sub(r"[0-9a-f]{8}-[0-9a-f-]{27}|[0-9a-f]{20,}|\d{5,}", "#", r.path.split("?")[0]); key = f"{r.method} {r.pretty_host}{path if 'assets' not in path and '/_next/' not in path else '/(files of the page)'}"
    seen[key] = seen.get(key, 0) + 1
    if seen[key] > 1 or "(files" in key: return
    keep = {k: cut(v) for k, v in r.headers.items() if k.lower() not in ("host", "connection", "content-length", "accept", "accept-encoding", "sec-fetch-site", "sec-fetch-mode", "sec-fetch-dest", "priority", "cache-control", "pragma")}
    print("\n" + key + ("?" + urllib.parse.unquote(r.path.split("?", 1)[1])[:300] if "?" in r.path else ""), "\n  headers", json.dumps(keep), file=out)
    text = r.get_text(strict=False) or ""
    if text:
        for line in text.split("\n")[:6]:
            try: print("  body", json.dumps(cut(json.loads(line)), ensure_ascii=False)[:2500], file=out)
            except ValueError: print("  body", line[:300], file=out)
    out.flush()
def done():
    print("\nHow often", file=out)
    for k, n in sorted(seen.items(), key=lambda x: -x[1]): print(f"  {n:4} {k}", file=out)
    out.flush()
