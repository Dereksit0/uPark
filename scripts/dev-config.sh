#!/usr/bin/env bash
# Escribe la configuración LOCAL de las dos cabezas a partir de `supabase status` (no se sube a git).
set -euo pipefail
cd "$(dirname "$0")/.."
eval "$(supabase status -o env | sed 's/^/export /')"
for f in src/Upark.Web/wwwroot/appsettings.Development.json src/Upark.App/Resources/Raw/appsettings.Local.json; do
  printf '{\n  "Supabase": {\n    "Url": "%s",\n    "AnonKey": "%s"\n  }\n}\n' "$API_URL" "$ANON_KEY" > "$f"
  echo "escrito $f"
done
