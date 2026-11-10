# Levantar uPark desde cero

## Requisitos

- .NET SDK 10 (`global.json`), con las cargas `maui` (solo para la app) y `wasm-tools` opcional.
- Docker Desktop + Supabase CLI (`npm i -g supabase`) para el backend local.
- Python 3 (scripts de publicación) y, para E2E, PowerShell (`pwsh`) para instalar Playwright.

> Si **no hay Docker** (como en el entorno donde se construyó este repo), el SQL se valida con un PostgreSQL normal
> usando el arnés `supabase/tests` (ver abajo). Los E2E contra Supabase real solo corren donde haya Docker (p. ej. CI).

## 1. Backend local

```bash
supabase start                 # aplica supabase/migrations/* y supabase/seed.sql (datos de DEMO)
./scripts/dev-config.sh        # escribe appsettings locales (fuera de git) con URL y clave anónima
```

El correo de pruebas llega a Mailpit: <http://127.0.0.1:54324> (códigos de verificación y recuperación).
`config.toml` ya fija: contraseña mínima 8 con mayúscula/minúscula/número, código de 6 dígitos con vigencia de 10 min,
confirmación de correo obligatoria, límites de intentos de verificación.

Edge Function de inicio de sesión (bloqueo 15 min tras 5 fallos):

```bash
supabase functions serve auth-login --no-verify-jwt
```

> Windows: tras instalar Docker Desktop (por usuario), agrega `%LOCALAPPDATA%\Programs\DockerDesktop\resources\bin` al PATH.
> `supabase start -x studio,imgproxy,vector,logflare` arranca solo lo necesario; `supabase functions serve --no-verify-jwt`
> sirve `auth-login` y `tick`. `finalize-web.py` agrega a la CSP el origen local de Supabase automáticamente.

## 2. Web

```bash
dotnet run --project src/Upark.Web          # http://localhost:5000 (usa appsettings.Development.json)
```

Publicar y probar como producción:

```bash
dotnet publish src/Upark.Web -c Release -o publish/web
python scripts/finalize-web.py --dir publish/web/wwwroot --url <API_URL> --anon-key <ANON_KEY>
python scripts/serve-spa.py publish/web/wwwroot 5000
```

`finalize-web.py` escribe `appsettings.json`, calcula el hash del *importmap* de .NET para la CSP y copia `vercel.json`.

## 3. App MAUI (Android / Windows)

```bash
dotnet workload install maui
dotnet build src/Upark.App -f net10.0-windows10.0.19041.0
dotnet build src/Upark.App -f net10.0-android
```

`scripts/dev-config.sh` también escribe `Resources/Raw/appsettings.Local.json`. En Android, el emulador llega al host
como `http://10.0.2.2:54321` (ajusta la URL local si pruebas ahí).

## 4. Pruebas

| Qué | Comando |
|---|---|
| Unitarias (Core) | `dotnet test tests/Upark.Core.Tests` |
| Componentes y pantallas (bUnit) | `dotnet test tests/Upark.Shared.Tests` |
| SQL: migraciones, reglas, RLS | `PGPORT=... supabase/tests/run.sh` (PostgreSQL con el arnés) o, con Supabase local, `psql "$DB_URL" -f supabase/tests/05_helpers.sql` y luego `10_*.sql`, `20_*.sql` |
| E2E + accesibilidad (Playwright .NET) | ver abajo |

E2E (necesita `supabase start`, la web publicada sirviéndose en :5000 y Playwright instalado):

```bash
eval "$(supabase status -o env | sed 's/^/export /')"
export UPARK_E2E_URL=http://127.0.0.1:5000 UPARK_SUPABASE_URL="$API_URL" \
       UPARK_SUPABASE_ANON_KEY="$ANON_KEY" UPARK_SUPABASE_SERVICE_KEY="$SERVICE_ROLE_KEY"
dotnet build tests/Upark.E2E && pwsh tests/Upark.E2E/bin/Debug/net10.0/playwright.ps1 install chromium
dotnet test tests/Upark.E2E
```

La clave de servicio solo se usa en las pruebas para preparar datos. Nunca llega a la app.

## 5. Datos y reglas

- `supabase/seed.sql` es **solo desarrollo** (coordenadas 0,0, cajones de demostración). No cargarlo en producción.
- Todo lo marcado «por definir» vive en `settings`/campos editables desde Administración > Configuración.
