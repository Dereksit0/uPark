#!/usr/bin/env python3
"""
Prepara la carpeta publicada de Upark.Web para desplegar (Vercel u otro hosting estático):

  1. Escribe appsettings.json con la URL y la clave ANÓNIMA de Supabase (valores públicos por diseño).
  2. Calcula el hash SHA-256 del <script type="importmap"> que genera .NET y lo agrega a la CSP,
     para no necesitar 'unsafe-inline' en script-src.
  3. Copia vercel.json (con la CSP ya actualizada) a la carpeta publicada.

Uso:
  python scripts/finalize-web.py --dir publish/web/wwwroot --url "$UPARK_SUPABASE_URL" --anon-key "$UPARK_SUPABASE_ANON_KEY"

Nunca pases aquí la clave service_role.
"""
import argparse, base64, hashlib, json, pathlib, re, sys

p = argparse.ArgumentParser()
p.add_argument("--dir", required=True, help="carpeta publicada (la que contiene index.html)")
p.add_argument("--url", default="", help="URL de Supabase (https://xxxx.supabase.co)")
p.add_argument("--anon-key", default="", help="clave anónima (anon / publishable) de Supabase")
p.add_argument("--vercel-json", default="vercel.json")
a = p.parse_args()

root = pathlib.Path(a.dir)
index = root / "index.html"
if not index.exists():
    sys.exit(f"No existe {index}. ¿Publicaste con 'dotnet publish src/Upark.Web -c Release -o publish/web'?")

if "service_role" in a.anon_key.lower():
    sys.exit("La clave parece de service_role. Usa solo la clave anónima.")
if a.url or a.anon_key:
    if not a.url.startswith("https://") and not a.url.startswith("http://127.0.0.1") and not a.url.startswith("http://localhost"):
        sys.exit("La URL de Supabase debe ser https:// (o http://127.0.0.1 en local).")
    (root / "appsettings.json").write_text(
        json.dumps({"Supabase": {"Url": a.url, "AnonKey": a.anon_key}}, indent=2) + "\n", encoding="utf-8")
    # los precomprimidos viejos ya no coinciden con el contenido
    for ext in (".br", ".gz"):
        f = root / ("appsettings.json" + ext)
        if f.exists():
            f.unlink()

html = index.read_text(encoding="utf-8")
m = re.search(r"<script type=\"importmap\">(.*?)</script>", html, re.S)
if not m:
    sys.exit("No se encontró el importmap en index.html.")
digest = base64.b64encode(hashlib.sha256(m.group(1).encode("utf-8")).digest()).decode()

cfg = json.loads(pathlib.Path(a.vercel_json).read_text(encoding="utf-8"))
for h in cfg.get("headers", []):
    for kv in h.get("headers", []):
        if kv["key"] == "Content-Security-Policy":
            v = re.sub(r" 'sha256-[A-Za-z0-9+/=]+'", "", kv["value"])
            kv["value"] = v.replace("script-src 'self'", f"script-src 'self' 'sha256-{digest}'", 1)
            if a.url:
                # Autoriza SOLO el origen configurado de Supabase (https propio o http local de desarrollo) en connect-src.
                m = re.match(r"^(https?)://([^/]+)", a.url)
                if m:
                    esquema, host = m.group(1), m.group(2)
                    ws = "wss" if esquema == "https" else "ws"
                    if not (esquema == "https" and host.endswith(".supabase.co")):
                        kv["value"] = kv["value"].replace(
                            "connect-src 'self'", f"connect-src 'self' {esquema}://{host} {ws}://{host}", 1)
(root / "vercel.json").write_text(json.dumps(cfg, indent=2) + "\n", encoding="utf-8")
print(f"Listo: importmap sha256-{digest}")
