# uPark — Contexto para la presentación

Dominio 3: Disponibilidad y reserva de cajones de estacionamiento · Universidad Madero (Puebla) · estacionamientos IMM y UMAD.
Equipo: Derek Ramírez, Santiago S. Santos del Valle, Omar Ganem.
Todo lo de este documento sale del repositorio o de comandos ejecutados el 1 de diciembre de 2026. `[NO VERIFICADO]` = no pude comprobarlo.

## a. Resumen en 5 líneas

1. uPark es una app para **consultar cuántos cajones hay libres** en IMM y UMAD, **reservar uno con anticipación** y **confirmar la llegada escaneando el QR pegado en el cajón**.
2. La disponibilidad se actualiza **en tiempo real** y siempre se rotula «según la app»: no hay sensores.
3. Las reglas (traslapes, horarios, faltas, QR firmado, GPS) viven **en el servidor** (Postgres/Supabase); la interfaz solo las presenta.
4. Una sola base de código Blazor sirve a una **PWA web** y a una **app MAUI** (Android y Windows).
5. Usuarios: **estudiantes y docentes** con tarjetón o como invitados; **guardias** (caseta) y **administradores** (mapa, reportes, usuarios, avisos, configuración).

## b. Flujo de usuario

1. **Registro**: correo (cualquiera) + contraseña → código de 6 dígitos por correo → elegir «Tengo tarjetón» o «Soy invitado» y registrar hasta 3 vehículos (placas).
2. **Selección**: IMM y UMAD, 2 secciones cada uno, contadores «libres de total» en vivo. Fuera de horario aparece «Cerrado».
3. **Mapa** de la sección: cajones con estado (libre, ocupado, reservado, mantenimiento, accesible), filtro «Solo libres», zoom y «Asígname uno».
4. **Reservar**: ahora o programar, duración, vehículo. El servidor valida horario, anticipación (máx. 24 h), traslape y límites.
5. **Pase**: cuenta regresiva hasta el fin de la **tolerancia (15 min)**; botones «Escanear QR del cajón» y «Cancelar» (solo mientras está pendiente).
6. **Llegada**: se enciende la cámara con un botón, se lee el **QR del cajón** y se confirma con **GPS**. Alternativa: escribir el número del cajón (también exige GPS y queda en bitácora).
7. **En el cajón**: «Extender 30 min» y «Ya me fui» (libera el cajón). Si pasa el fin + gracia (10 min) la reserva queda «excedida» y se avisa.
8. **Si no llega** a tiempo: la reserva expira y genera una **falta**; 3 faltas en 30 días bloquean reservas 7 días.
9. **Reservas / Avisos / Cuenta**: historial, notificaciones dentro de la app, vehículos, reglamento, privacidad, eliminar cuenta.

## c. Arquitectura

```mermaid
flowchart LR
  subgraph Clientes
    W["Upark.Web<br/>Blazor WASM PWA<br/>(Vercel)"]
    M["Upark.App<br/>.NET MAUI Blazor Hybrid<br/>(Android · Windows)"]
  end
  subgraph Compartido
    S["Upark.Shared (RCL)<br/>42 páginas · 26 componentes"]
    C["Upark.Core<br/>modelos · reglas puras · interfaces"]
  end
  W --> S
  M --> S
  S --> C
  S -- "HTTPS (REST/RPC) + WebSocket" --> SB
  subgraph SB["Supabase"]
    A["Auth (GoTrue)"]
    R["PostgREST + funciones RPC"]
    RT["Realtime<br/>slot_live · notifications"]
    EF["Edge Functions<br/>auth-login · tick"]
    PG[("PostgreSQL 17<br/>RLS · 64 funciones · pg_cron")]
  end
  A --> PG
  R --> PG
  RT --> PG
  EF --> PG
```

El diagrama exportado está en `capturas/35-arquitectura.png` (y `.svg`).

**Por qué estas decisiones** (de `docs/DECISIONES.md` y del código):
- **MAUI Blazor Hybrid + PWA Blazor:** se escribe la interfaz **una sola vez** (RCL `Upark.Shared`) y corre en navegador (cualquier dispositivo, incluido iPhone) y en una app nativa para Android/Windows. Las capacidades del dispositivo (cámara, GPS, almacenamiento seguro) quedan detrás de interfaces (`IQrScanner`, `ILocationService`, `ISessionStore`) con una implementación por cabeza.
- **Supabase (Postgres + Auth + Realtime + Edge Functions + pg_cron):** da base de datos relacional con **restricciones reales** (exclusión GiST para no traslapar reservas), **RLS** y **Realtime** sin montar servidores. Se usa REST directo y un cliente Phoenix mínimo en vez del paquete `supabase-csharp` (módulo WASM más pequeño).
- **Reglas en el servidor:** el cliente no es de confianza. Cada transición de la reserva es una función SQL que registra su evento; la interfaz solo traduce los códigos de error a mensajes.
- **Sin sensores:** la disponibilidad se mantiene veraz con check-in (QR + GPS), check-out («Ya me fui»), liberación automática, confirmación manual de guardia/admin y reportes de usuarios.

## d. Stack con versiones reales

| Capa | Versión (leída del repo / ejecutada hoy) |
|---|---|
| SDK .NET | 10.0.100 fijado en `global.json` (roll-forward `latestFeature`); instalado 10.0.203 |
| Blazor WebAssembly / Web | `Microsoft.AspNetCore.Components.WebAssembly` 10.0.7 |
| MAUI | workload `maui-windows` 10.0.20 · destinos `net10.0-android` y `net10.0-windows10.0.19041.0` |
| Backend | Supabase CLI 2.101.0 · PostgreSQL 17 (`config.toml`: `major_version = 17`) · GoTrue 2.188.1 (respuesta de `/auth/v1/health`) |
| Pruebas | xUnit 2.9.3 · bUnit 1.40.0 · Microsoft.Playwright 1.52.0 · axe-core 4.10.2 · QRCoder 1.6.0 (genera el QR de prueba) |
| Escáner | `BarcodeDetector` del navegador o `jsQR` vendido (`wwwroot/lib/jsqr`) |
| Herramienta de desarrollo | `tools/Upark.DevHost` (YARP 2.3.0): HTTPS local para probar en iPhone |
| Fuentes | Inter y Montserrat, autoalojadas (licencia OFL) |

## e. Modelo de datos

Tablas (19, `grep create table` en las migraciones): `lots` (estacionamiento: coordenadas y radio), `sections` (zona: nombre, capacidad por sus cajones), `slots` (cajón: código, estado, QR), `slot_live` (estado en vivo), `reservations`, `reservation_events`, `profiles` (rol, tipo de acceso, bloqueo), `vehicles`, `strikes` (faltas), `reports`, `notifications`, `announcements`, `alerts_subscriptions`, `schedules`, `closed_dates`, `settings`, `audit_log`, `auth_attempts`, `rate_events`. Más 10 vistas (`section_counts`, `slot_map`, `reservations_detail`…).

- **Reservas sin traslape:** restricción de exclusión `EXCLUDE USING gist (slot_id WITH =, tstzrange(inicio, fin) WITH &&)` solo para estados que bloquean (`pendiente`, `activa`, `excedida`). Dos personas no pueden tener el mismo cajón a la vez aunque lo intenten al mismo tiempo: lo decide la base de datos.
- **Una reserva vigente por usuario:** índice único parcial `one_vigente_per_user` → error `ya_tienes_reserva`.
- **`slot_live` para tiempo real:** tabla pequeña (una fila por cajón) publicada por Realtime junto con `notifications`; se recalcula por triggers y con `refresh_slot_live()` cada minuto (pg_cron `upark-tick`). El cliente se suscribe a una tabla simple en lugar de recalcular joins.
- **Qué no se expone:** el secreto del QR (`slots.qr_secret`) nunca sale: los clientes leen la vista `slots_public`.

## f. Reglas de negocio y seguridad (implementadas y probadas)

**Máquina de estados de la reserva:** `pendiente → activa → finalizada` · `pendiente → cancelada` (usuario) · `pendiente → expirada` (tolerancia vencida; genera falta) · `activa → excedida` (pasó el fin + gracia) · `excedida → finalizada` · `reasignada` (cajón ocupado verificado; sin falta). Solo `pendiente`, `activa` y `excedida` bloquean el cajón. Cada transición es una función SQL y deja un evento en `reservation_events`.

**Valores por defecto (tabla `settings`, editables en Administración):** tolerancia 15 min · 3 vehículos · 3 faltas en 30 días → bloqueo de 7 días · gracia 10 min · anticipación máx. 24 h · retención 12 meses (luego anonimiza) · llegada desde 15 min antes. Horarios (reglamento): lun–vie 05:00–22:00, sáb 06:00–16:00, domingo y festivos cerrado.

**QR firmado:** token `idCajón.versión.HMAC-SHA256(idCajón.versión, secreto del cajón)`, generado y verificado solo en el servidor (`slot_qr_token`, `verify_slot_qr_token`). La administración puede **rotar** la versión de un cajón (invalida los QR impresos).

**GPS:** la llegada manda latitud/longitud; el servidor calcula la distancia **haversine** al estacionamiento y la compara con `lots.radio_m`; fuera del radio responde `fuera_del_estacionamiento`. En la llegada solo se guarda la distancia (no las coordenadas). Los reportes de «ocupado» solo cuentan con GPS dentro del radio y hay máximo 5 por hora.

**RLS en todas las tablas** (28 políticas): cada usuario ve solo lo suyo; `guardia`/`admin` leen la operación; solo `admin` escribe catálogo y configuración. Las pruebas SQL verifican que un usuario no lee datos de otro y que `anon` no ejecuta funciones salvo `get_app_status`.

**Autenticación:** código de 6 dígitos (vence 10 min), mensajes genéricos (no revela si el correo existe), Edge Function `auth-login` que bloquea 15 min tras 5 fallos (verificado contra Supabase local en la sesión de verificación previa: 200 → 4×400 → 429, incluso con la contraseña correcta; hoy se vio el aviso de bloqueo en la captura 02 y el login correcto devuelve 200), contraseña ≥ 8 con mayúscula, minúscula y número.

**Web:** CSP estricta sin `unsafe-inline` en scripts (el *importmap* de .NET se autoriza por hash), cabeceras de seguridad en `vercel.json`, la clave `service_role` jamás llega al cliente.

## g. Datos medibles (comandos reales)

| Medida | Valor | Cómo se obtuvo |
|---|---|---|
| Páginas Razor | **42** (Auth 7, Usuario 23, Admin 9, Globales 3) · 44 rutas `@page` | `ls`/`grep` en `src/Upark.Shared/Pages` |
| Componentes reutilizables / layouts | **26** / **4** | `ls src/Upark.Shared/Components`, `Layouts` |
| Pantallas de diseño de referencia | **69** archivos `.dc.html` (incluye variantes web/tableta) | `ls design/*.dc.html` |
| Tablas / vistas / políticas RLS / triggers | **19 / 10 / 28 / 12** | `grep` en `supabase/migrations` |
| Funciones SQL distintas | **64** (81 definiciones; varias se redefinen en `0002`) | `grep` de `create [or replace] function` |
| Migraciones | **5** (`0001_init` … `0005_plates_search`), 1 692 líneas SQL | `ls`, `wc -l` |
| Edge Functions | **2** (`auth-login`, `tick`) | `ls supabase/functions` |
| Trabajos pg_cron | **3** (`upark-tick` cada minuto, `upark-blocks` cada 10 min, `upark-anon` semanal) | `0003_cron.sql` |
| Líneas de código (`.cs`, `.razor`, `.css`) | Core **948** · Shared **7 786** · Web **28** · App (MAUI) **290**; JS propio 197 | `wc -l` |
| Líneas de pruebas | C# **2 645** · SQL **824** | `wc -l` |
| **Pruebas y resultado** | Core **115/115** · bUnit **138/138** · SQL **215 verificaciones ok** · E2E **13/13** (incluye axe) | ejecutadas el 1-dic-2026 |
| Commits | **13** en la rama `derek` (6–28 nov 2026) | `git log` |

## h. Aportación por integrante

**Evidencia disponible:** el repositorio local tiene **una sola rama (`derek`)** y **13 commits, todos con el mismo autor** (`Dereksit0`). No hay remoto configurado en esta máquina, así que **no se pueden ver las ramas `santiago` y `omar`** que menciona `CLAUDE.md`.

| Integrante | Evidencia en git | Resumen |
|---|---|---|
| Derek Ramírez | 13 commits (migraciones SQL y pruebas, solución .NET, pantallas, MAUI, CI, módulo de escáner, DevHost, correcciones) | Autor de todo lo que contiene esta rama |
| Santiago S. Santos del Valle | **[NO VERIFICADO]** — sin commits en esta rama | Completar con su aportación real (ramas/PRs en GitHub) |
| Omar Ganem | **[NO VERIFICADO]** — sin commits en esta rama | Completar con su aportación real (ramas/PRs en GitHub) |

Recomendación: antes de exponer, ejecutar `git shortlog -sne --all` en un clon con **todas** las ramas remotas y repartir según eso. No afirmar aportaciones que el historial no muestre.

## i. Retos técnicos resueltos (antes → después)

1. **El SQL inicial no corría contra una base real.** Antes: `0001_init.sql` usaba `hmac` con tipos mezclados y `gen_random_bytes` fuera del esquema `extensions` y no compilaba. Después: corregido, y se endureció en `0002`: Supabase concede EXECUTE por defecto, así que funciones internas (`job_*`, `log_event`) eran ejecutables por cualquier usuario autenticado; ahora todo es privado salvo una lista explícita (verificado con `has_function_privilege`).
2. **El bloqueo por faltas se reaplicaba solo.** Antes: al terminar un bloqueo, el trabajo periódico volvía a bloquear con las mismas faltas (y desbloquear desde admin se revertía). Después: bandera `bloqueo_aplicado` en cada falta; cubierto por pruebas SQL.
3. **Pantallas de registro/verificación se caían.** Antes: `FlowState` no estaba registrado en inyección de dependencias; se vio al navegar la app real (commit `caaaf7b`). Después: registro corregido + prueba `RegistroDiTests` que resuelve cada servicio.
4. **CSP estricta vs. Blazor.** Antes: la política bloqueaba el *importmap* de .NET y el origen local de Supabase. Después: `scripts/finalize-web.py` calcula el hash del importmap en cada publicación y agrega el origen configurado a `connect-src`.
5. **Indicador «En vivo» que nunca aparecía** (hallazgo de hoy, al preparar capturas). Antes: si Realtime se conectaba antes de abrir el mapa, la pantalla no se enteraba (solo escuchaba el evento). Después: `IRealtimeClient.IsConnected` leído al abrir + prueba de regresión.

## j. Limitaciones honestas y trabajo futuro

- **Sin sensores:** la disponibilidad es «según la app»; un auto sin reserva que ocupe un cajón solo se detecta por reporte o confirmación de guardia. Futuro: sensores o cámaras.
- **GPS lo reporta el dispositivo:** puede falsearse (ubicación simulada). Se mitiga con QR físico, radio, bitácora y confirmación de guardia; no es infalible.
- **El pase no muestra un QR:** el QR está en el cajón (ver `PREGUNTAS.md`, pregunta 11).
- **Datos oficiales pendientes:** cajones y planos reales (hoy 162 cajones de demostración), coordenadas y radio de cada estacionamiento (hoy 0,0), nombres de secciones, teléfono de Seguridad, textos legales, SMTP, autorización de la universidad para nombre/logo/QR.
- **Notificaciones push con la app cerrada:** no existen; hoy hay avisos dentro de la app (Realtime) y avisos locales del navegador.
- **Editor de cajones/plano** en Administración: hoy se carga por SQL.
- **No ejecutado en dispositivo:** MAUI (solo compila), cámara real, iPhone.
- **Sin prueba de carga** ni de concurrencia en paralelo.
- **Imagen local de Postgres 17.6.1.106** se cae al llamar una función sin permiso; falta confirmarlo en un proyecto hospedado (`docs/PENDIENTES.md`).
- Defectos menores visibles: botones de zoom tapan el cajón A-10 a 390 px; pase pendiente rotulado «Activa».

## k. Pendientes que el profesor podría notar y cómo responder

| Qué puede notar | Respuesta honesta |
|---|---|
| «El pase no trae QR» | El QR va en el cajón a propósito: demuestra presencia física; un QR en el teléfono se puede compartir. Si se exige el QR en el pase, se agrega como identificador de caseta sin cambiar la regla del servidor |
| «El GPS no valida con mi ubicación» | Las coordenadas son un marcador 0,0 hasta tener las reales (se capturan en Administración > Configuración); la lógica de distancia ya está probada |
| «¿Dónde están los datos reales?» | Son de demostración (`seed.sql`, solo desarrollo); los números reales de cajones y planos dependen de la universidad |
| «¿Funciona en iPhone?» | Como PWA sí (Safari exige HTTPS); no hay app nativa iOS (fuera de alcance). No se probó con un iPhone físico **[NO VERIFICADO]** |
| «¿Y las notificaciones?» | Dentro de la app y en tiempo real; push con la app cerrada es trabajo futuro |
| «¿Quién hizo qué?» | Responder con el historial de git de **todas** las ramas (ver sección h) |
