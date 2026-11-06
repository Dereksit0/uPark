#!/usr/bin/env python3
"""Servidor estático con fallback SPA y las cabeceras de vercel.json (para E2E y revisión local)."""
import json, mimetypes, pathlib, sys
from http.server import ThreadingHTTPServer, SimpleHTTPRequestHandler

root = pathlib.Path(sys.argv[1]).resolve()
port = int(sys.argv[2]) if len(sys.argv) > 2 else 5000
headers = {}
vj = root / "vercel.json"
if vj.exists():
    for h in json.loads(vj.read_text(encoding="utf-8"))["headers"]:
        if h["source"] == "/(.*)":
            headers = {kv["key"]: kv["value"] for kv in h["headers"]}

class H(SimpleHTTPRequestHandler):
    def __init__(self, *a, **k): super().__init__(*a, directory=str(root), **k)
    def translate_path(self, path):
        p = super().translate_path(path)
        if not pathlib.Path(p).exists() and "." not in pathlib.PurePosixPath(path).name:
            return str(root / "index.html")
        return p
    def end_headers(self):
        for k, v in headers.items(): self.send_header(k, v)
        self.send_header("Cache-Control", "no-store")
        super().end_headers()
    def guess_type(self, path):
        if path.endswith(".wasm"): return "application/wasm"
        if path.endswith(".js"): return "text/javascript"
        return super().guess_type(path)

ThreadingHTTPServer(("127.0.0.1", port), H).serve_forever()
