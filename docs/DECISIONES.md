# Decisiones

Formato: qué · por qué · alternativas.

## Base de datos
- **Se corrigieron errores reales de `0001_init.sql`** (`hmac` con tipos mixtos no compilaba; `gen_random_bytes` fuera del
  esquema `extensions`) y se endureció en `0002`: Supabase concede EXECUTE por defecto, de modo que funciones internas
  (`job_*`, `log_event`, `refresh_slot_live`) eran ejecutables por cualquier usuario autenticado. Ahora todo es privado
  salvo una lista explícita; las tablas sensibles solo se escriben por funciones. Alternativa: reescribir 0001 (se prefirió
  no tocar el historial más allá de lo que impedía aplicarlo).
- **Bloqueos**: las faltas que originan un bloqueo se marcan (`bloqueo_aplicado`) para que no vuelvan a bloquear al terminar;
  quitar el bloqueo desde admin hace lo mismo. Sin esto, el bloqueo se reaplicaba cada hora.
- **Reloj `app_now()`**: igual a `now()` en producción; solo una conexión `postgres` puede fijar `upark.now`. Permite
  pruebas SQL deterministas de horarios, expiraciones y bloqueos.
- **Reservado desde 15 min antes**: el cajón se muestra «reservado» desde `inicio − llegada_anticipada_min` (alineado con
  el permiso de llegada).
- **Reasignación sin falta** (`report_and_reassign`): solo con GPS dentro del radio; marca el cajón reportado como ocupado
  manual (acotado por 1 reserva vigente por usuario y 5 reportes/hora). Staff lo revisa.
- **Límite de tasa en reservar/llegada**: se registra dentro de la misma transacción, por lo que solo cuenta intentos
  exitosos (una excepción revierte el registro). Limitación conocida; los intentos fallidos los frena GoTrue/IP.
- **Bloqueo de login (5 fallos / 15 min)**: Edge Function `auth-login` + tabla `auth_attempts` (hash del correo). El
  límite de 5 intentos del código de verificación se aproxima con `token_verifications` de GoTrue y un contador en la
  interfaz (GoTrue no expone «intentos restantes»).
- **Eliminar cuenta**: función SQL que exige haber iniciado sesión con contraseña en los últimos 5 min (claim `amr`) y borra
  `auth.users` (cascada; las reservas quedan anónimas).
- **Plano**: el diseño no define coordenadas de cajones. Se dibuja una cuadrícula a partir del código (letra = fila,
  número = columna) y se respetan `pos_x/pos_y` si el admin los captura.

## Cliente
- **.NET 10 (LTS)** en todo (MAUI 10 lo exige); `Upark.Core` sin dependencias de UI.
- **REST directo a Supabase (HttpClient) en vez de `supabase-csharp`**: paquete WASM más pequeño y sin reflexión; auth por
  GoTrue REST; Realtime con un cliente Phoenix mínimo sobre `ClientWebSocket` más recarga de respaldo cada 45–60 s.
- **Lector de QR**: en ambas cabezas se usa JS (`BarcodeDetector` o `jsQR` vendido) dentro del WebView; en Android se
  concede la cámara con un `WebChromeClient` propio. Alternativa ZXing.Net.Maui (no cabe dentro de BlazorWebView).
- **Fechas en español sin ICU**: `MxTime` tiene sus propios nombres de días/meses; CDMX = UTC−6 (sin horario de verano).
- **Código de 6 dígitos**: un solo `<input autocomplete="one-time-code">` sobre seis casillas visuales (el diseño usa seis
  inputs). Pega, autocompleta y es mejor para lectores de pantalla.
- **Requisitos de contraseña**: se agregó «una minúscula» (GoTrue `lower_upper_letters_digits`) para que servidor y
  cliente coincidan; el diseño lista tres.
- **Pantalla Pase**: «Extender» solo en reservas activas/excedidas (el servidor no extiende pendientes).
- **Reglamento**: el texto completo se incrusta desde `docs/reglamento_estacionamiento.txt` (fuente única). La UI no cita
  números de artículo.
- **Estados del diseño como estados de la misma ruta** (Conflicto, Límite, Cerrado, Bloqueado, Permisos, errores de
  llegada) en lugar de rutas separadas; todas existen con su texto del diseño.

## Despliegue y seguridad
- `vercel.json` con CSP estricta sin `unsafe-inline` en scripts; el *importmap* que genera .NET se autoriza por hash
  (`scripts/finalize-web.py`). `style-src-attr 'unsafe-inline'` por los estilos en atributo de Blazor/SVG.
- Fuentes autoalojadas (Inter, Montserrat, licencia OFL) y `jsQR` (Apache-2.0) y axe-core (MPL-2.0) vendidos.
- El *service worker* solo cachea el shell; los datos nunca.
