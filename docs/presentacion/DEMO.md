# Guion de demo en vivo (4–5 minutos)

Todo corre **en tu laptop, sin internet** (Supabase local en Docker + la web servida en `localhost`). Las fuentes e íconos son locales.

## 0. Preparación (30 min antes; no se hace delante del profesor)

Requisitos: Docker Desktop abierto, Supabase CLI, .NET 10 SDK, Python 3, Chrome. Desde la raíz del repo:

```bash
# 1) Backend local (aplica migraciones y seed de demostración)
supabase start -x studio,imgproxy,vector,logflare

# 2) Función de login (sin ella, el login responde 503). Déjala corriendo en una terminal
supabase functions serve --no-verify-jwt

# 3) Publicar la web y apuntarla al Supabase local (la primera vez tarda 1–2 min)
dotnet publish src/Upark.Web -c Release -o publish/demo
eval "$(supabase status -o env | grep -E '^[A-Z_]+=' | sed 's/^/export /')"
python scripts/finalize-web.py --dir publish/demo/wwwroot --url "$API_URL" --anon-key "$ANON_KEY"

# 4) Servir la web en http://localhost:5000 (otra terminal, déjala corriendo)
python scripts/serve-spa.py publish/demo/wwwroot 5000

# 5) Cuentas de demo y base limpia: ELIGE tu contraseña
DEMO_PASS='PonAquiTuClave1' bash docs/presentacion/preparar-demo.sh
```

Cuentas creadas (sin datos reales; solo existen en tu base local):

| Rol | Correo | Contraseña |
|---|---|---|
| Usuario (acceso con tarjetón, 1 vehículo) | `demo.usuario@upark.local` | la de `DEMO_PASS` |
| Administrador | `demo.admin@upark.local` | la de `DEMO_PASS` |

**Datos precargados** (`supabase/seed.sql`, solo desarrollo): UMAD 40 + 32 cajones, IMM 50 + 40, horarios del reglamento. Todos libres al empezar.

**Dos ventanas de Chrome** (para el paso de tiempo real):
- Ventana A, **móvil**: DevTools (F12) → modo dispositivo → 390×844. Entra como usuario.
- Ventana B, **panel**: pantalla completa. Entra como administrador y abre `Mapa en vivo` → «UMAD · Sección 1».

**Para el escaneo:** abre en el teléfono (o en una pestaña aparte) `http://localhost:5000/admin/qr`, que muestra el QR de cada cajón con su código grande. Para la demo necesitas el QR del cajón **A-09** de **UMAD · Sección 1**.

**Para el GPS:** el seed deja las coordenadas en 0,0. Elige una de dos:
- DevTools → ⋮ → *More tools* → **Sensors** → *Location* → **Other…** → latitud `0`, longitud `0`; o
- como administrador, Configuración → captura la ubicación actual del estacionamiento (radio de hasta 1000 m).

**Ensayo recomendado:** haz la demo completa una vez antes, y vuelve a correr el paso 5 para dejar la base limpia.

## 1. Guion con tiempos

| Min | Pantalla | Qué hacer | Qué decir |
|---|---|---|---|
| 0:00 | Diapositiva del problema | — | «Buscar lugar en el estacionamiento hace perder tiempo. uPark muestra cuántos cajones hay y permite reservar uno.» |
| 0:30 | **Selección** (`/estacionamientos`) | Iniciar sesión como usuario. Señalar los contadores | «IMM y UMAD con dos secciones. Dice **“según la app”** y **En vivo**: no hay sensores, y no prometemos certeza total.» |
| 1:00 | **Mapa** UMAD · Sección 1 | Entrar a la sección; señalar leyenda; tocar **A-09** | «Cada estado usa patrón, color y texto, no solo color: accesible.» |
| 1:20 | **Reservar** | «Reservar este cajón» → *Ahora*, 60 min, su vehículo → **Confirmar reserva** | «Todas las reglas las valida el servidor: horario, traslape, una reserva vigente por persona.» |
| 1:50 | **Pase** | Mostrar la cuenta regresiva | «Esta es la confirmación. Tiene **15 min de tolerancia**; si no llegas, expira y cuenta como falta.» |
| 2:05 | **Panel admin** (ventana B) | Mirar el cajón A-09: pasó a **reservado** (rayado) **sin recargar** | «Esto es tiempo real: Supabase Realtime publica la tabla `slot_live`.» |
| 2:30 | **Escanear QR** | En la ventana A: pestaña **Escanear** → botón **Escanear QR** → apuntar la cámara al QR de A-09 → «Es tu cajón» → **Confirmar llegada** | «La cámara solo se enciende cuando pulsas el botón. El QR está firmado con HMAC; el GPS se valida en el servidor.» |
| 3:15 | **Pase confirmada** + admin | Ver «Confirmada». En el panel, A-09 pasa a **ocupado** | «Ahora el cajón figura ocupado para todos.» |
| 3:30 | **Extender** | «Extender 30 min» | «Se puede extender si nadie reservó después.» |
| 3:45 | **Ya me fui** | «Ya me fui» → confirmar. Panel: A-09 vuelve a **libre** | «El check-out mantiene veraz la disponibilidad sin sensores.» |
| 4:15 | Cierre | Diapositiva de pruebas y limitaciones | «115 + 138 pruebas, 215 verificaciones SQL, 13 E2E con accesibilidad. Faltan datos oficiales y probar en dispositivos.» |

**Variante de tiempo real si sobra un minuto:** en el panel, selecciona otro cajón libre (p. ej. A-06) → **Marcar ocupado**; en la ventana A (en el mapa) cambia **sin recargar**. Son las capturas 31–34.

## 2. Sin cámara o sin GPS

- **Sin cámara:** en «Escanear QR» usa el enlace **«Escribir el número del cajón»** (`A-09`) y confirma. También exige GPS y queda en bitácora. Es la misma regla del servidor.
- **Cámara de pruebas:** el E2E usa una cámara falsa de Chromium que reproduce un video con el QR firmado (`tests/Upark.E2E/EscanerTests.cs`); sirve como respaldo técnico, no es un paso de la demo.
- **Sin GPS en la laptop:** DevTools → *Sensors* → ubicación `0, 0` (ver preparación). Si Chrome pregunta permiso de ubicación, aceptar.

## 3. Plan B

| Falla | Qué hacer |
|---|---|
| Login responde error de servicio | Falta la terminal de `supabase functions serve --no-verify-jwt` |
| Docker/Supabase no levanta | Mostrar `capturas/` en el orden del `INDICE.md` y el GIF `36-tiempo-real.gif`; la narración es la misma |
| La web no carga o parece vieja | Ctrl+Shift+R (el *service worker* puede servir la versión anterior); si persiste, DevTools → Application → Clear storage |
| No hay internet | No se necesita: todo es local |
| Falla la cámara | Entrada manual (arriba) |
| Falla el GPS | DevTools → Sensors, o capturar la ubicación en Configuración |
| Todo falla | Capturas 05 → 06 → 09 → 10 → 11 → 12 → 26 → 31–34 cuentan el mismo recorrido |

## 4. Qué está verificado de este guion

- El script `preparar-demo.sh` se ejecutó dos veces (es repetible) y ambos inicios de sesión devolvieron 200.
- El recorrido usuario → reservar → pase → escáner → llegada → pase confirmada → extender → salida, y el panel de administración, se ejecutó de punta a punta con Playwright para generar las capturas (la cámara fue falsa).
- **[NO VERIFICADO]** El guion **cronometrado por una persona** y el escaneo con una cámara física; ensáyalo antes.
- **[NO VERIFICADO en pantalla]** Que el cajón aparezca **rayado/«reservado»** en el panel justo después de reservar (en las capturas se ve ocupado después de la llegada y «Reservado» en el resultado del escáner), y el aspecto de la hoja `/admin/qr` (existe y tiene pruebas, pero no la capturé). Confírmalo en el ensayo; si el rayado no se ve, salta esa frase del guion.
