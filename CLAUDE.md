# uPark — Especificación del proyecto (leer completa antes de escribir código)

App de **disponibilidad y reserva de cajones de estacionamiento** para los estacionamientos **IMM** y **UMAD**
(Universidad Madero, Puebla, México). Proyecto final de equipo (Dominio 3). Es un **producto real y productivo**,
no una maqueta: reglas en el servidor, seguridad real, sin datos falsos en producción.

Idioma de la interfaz, textos, errores, commits y documentación: **español de México**. Zona horaria: **America/Mexico_City**.

---

## 1. Reglas de oro para el agente

1. **No inventes datos de negocio.** Todo lo marcado «por definir» (sección 12) va como configuración (`settings`) o campo editable, nunca hardcodeado. Los textos entre corchetes del diseño (`[Usuario]`, `[correo]`, `[por definir]`) son marcadores: no los copies a producción.
2. **El cliente no es de confianza.** Toda regla (horarios, límites, bloqueos, QR, GPS, traslapes) se aplica en Postgres/Supabase. La UI solo presenta y valida por comodidad.
3. **La disponibilidad se rotula «según la app».** No hay sensores; nunca afirmes certeza total.
4. **Sin emoji** en la interfaz. Iconos SVG de trazo. Tuteo («tu reserva»). Mensajes de error genéricos en autenticación (no revelar si un correo existe).
5. **Accesibilidad:** objetivos táctiles ≥ 44 px, contraste ≥ 4.5:1, nunca solo color (estados del mapa usan patrón + color + texto), foco visible, `<label>` en cada campo, un `<h1>` por pantalla, respeta `prefers-reduced-motion`.
6. **Secretos:** la clave `service_role` y los secretos de QR nunca van en el cliente, en el repositorio ni en logs. Usa variables de entorno y `.env.example`.
7. **Fidelidad al diseño:** cada pantalla de `design/` debe quedar implementada, con sus estados (vacío, error, sin conexión, carga). Si algo del diseño es imposible o ambiguo, elige la opción más cercana, documéntala en `docs/DECISIONES.md` y sigue.
8. **Calidad antes de avanzar:** cada fase termina compilando, con pruebas pasando y commit. No dejes `TODO` sin registrar en `docs/PENDIENTES.md`.

---

## 2. Stack y arquitectura

- **.NET 9 (o la última LTS/STS estable instalada)**, **Blazor** compartido en una **Razor Class Library (RCL)**, con **dos cabezas**:
  - `Upark.Web`: **Blazor WebAssembly PWA** (se despliega en **Vercel** como sitio estático; instalable; corre en cualquier dispositivo).
  - `Upark.App`: **.NET MAUI Blazor Hybrid** para **Android y Windows** (iOS fuera de alcance por ahora).
- **Backend: Supabase** (Postgres + Auth + Realtime + Edge Functions + pg_cron). Cliente C#: paquete `supabase-csharp` (o REST/`HttpClient` si falla en WASM; documenta la elección).
- Estructura de la solución:

```
/Upark.sln
/src/Upark.Core        // modelos, DTOs, reglas puras, interfaces (sin UI)
/src/Upark.Shared      // RCL: páginas, componentes, layouts, CSS, servicios
/src/Upark.Web         // cabeza WASM/PWA (wwwroot, manifest, service worker)
/src/Upark.App         // cabeza MAUI (Android, Windows)
/tests/Upark.Core.Tests
/tests/Upark.Shared.Tests   // bUnit
/tests/e2e             // Playwright (flujos críticos en la cabeza web)
/supabase/migrations   // SQL versionado (ya existe 0001_init.sql)
/supabase/functions    // Edge Functions
/supabase/seed.sql     // SOLO desarrollo
/design                // pantallas de referencia
/assets                // logo.png, logo_white.png
/docs                  // reglamento, DECISIONES.md, PENDIENTES.md, SETUP.md
```

- **Abstracciones por plataforma** (interfaces en `Core`, implementaciones en cada cabeza):
  `ISessionStore` (localStorage en web / SecureStorage en MAUI), `IQrScanner` (JS `BarcodeDetector`/librería JS en web; ZXing.Net.Maui o similar en MAUI), `ILocationService` (Geolocation API en web / MAUI Geolocation), `IPushService`/notificaciones locales, `IConnectivity` (online/offline).
- **Estado y datos:** servicios en `Shared` con `HttpClient`/Supabase; Realtime por canal sobre `slot_live` y `notifications`; caché local mínima para el estado «Sin conexión» (muestra últimos datos con hora, deshabilita acciones que requieren red).
- **Despliegue web:** Vercel no trae .NET. Compila con **GitHub Actions** (`dotnet publish -c Release`) y despliega con `vercel deploy --prebuilt` (o `vercel build` con script de instalación de .NET). Incluye `vercel.json` con *rewrite* SPA a `index.html`, cabeceras de seguridad (CSP, `X-Content-Type-Options`, `Referrer-Policy`) y caché larga para `_framework`.
- **PWA:** `manifest.webmanifest` (nombre «uPark», color tema `#042C8D`), íconos 192/512/maskable generados desde `assets/logo.png`, service worker con caché de *shell* y página sin conexión.

---

## 3. Diseño: tokens y componentes

Fuente de verdad visual: carpeta `design/` (ver `design/LEEME.md`). Tokens:

| Token | Valor |
|---|---|
| Azul uPark (primario, encabezados, botón principal) | `#042C8D` |
| Rojo marca (acento/CTA de marca; **nunca** color de estado) | `#E1031B` |
| Fondo | `#F1F2F5` · tarjetas `#FFFFFF` |
| Texto | `#08122A` · secundario `#4A5A74` |
| Bordes | `#DDE0E7` / `#B7BECC` |
| Positivo / libre | `#1B7A3E` (suave `#E3F4E8`) |
| Advertencia / reservado | `#8F5700` (suave `#FFF3DC`, ámbar `#F5A524`) |
| Negativo / error | `#B3261E` (suave `#FDE8E6`) |
| Neutro / ocupado | `#5B6B80` · gris suave `#E8EBF0` |
| Radios | 8 / 12 / 16 px |
| Tipografía | Montserrat 600/700 (títulos) · Inter 400/600 (texto) |

Estados del mapa (patrón + color + etiqueta): **libre** contorno verde · **ocupado** relleno pizarra sólido · **reservado** rayado ámbar · **mantenimiento** gris con X · **accesible** borde azul con punto. Leyenda siempre visible.

Componentes a construir una sola vez en `Shared`: `Button` (primario/secundario/peligro), `TextField`/`PasswordField` (con mostrar contraseña), `CodeInput` (6 dígitos, `autocomplete="one-time-code"`), `Chip`/`StatusChip`, `Segmented`, `Sheet` (hoja inferior), `Dialog` (alertdialog), `Toast`, `Skeleton`, `EmptyState`, `TabBar` (móvil), `TopNav` (web), `AdminShell` (menú lateral), `SlotMap` (SVG con zoom, selección y filtro «Solo libres»), `Countdown`, `Switch`.

**Responsivo:** < 768 px móvil (barra inferior); 768–1023 tableta; ≥ 1024 web (barra superior, mapa + panel lateral). El panel admin está pensado para ≥ 1024.

---

## 4. Dominio

- **2 estacionamientos:** IMM y UMAD. **Cada uno con 2 secciones** (nombres oficiales por definir; por defecto «Sección 1/2»). Cada sección tiene su plano SVG y sus cajones (`codigo` = fila + número, p. ej. `B-14`).
- **Cuenta:** solo **correo (cualquiera) + contraseña**. Sin matrícula, sin dominio institucional obligatorio.
- **Tipo de acceso** (paso 3 del registro): **«Tengo tarjetón»** (número opcional) o **«Soy invitado»**. Los carros entran con tarjetón o como invitados. Reglas del invitado: configurables (`invitado_puede_reservar`).
- **Vehículos:** hasta 3 por usuario; placas normalizadas en mayúsculas; tipo auto/moto. Motos y bicicletas usan áreas propias y **no se reservan** en la app.
- **Roles:** `user`, `guardia`, `admin` (columna `profiles.role`; solo cambia desde el servidor/admin).
- **Horarios (reglamento art. 4):** lun–vie 05:00–22:00, sáb 06:00–16:00, domingo y festivos cerrado (`schedules` + `closed_dates`). Fuera de horario no se reserva y se muestra la pantalla «Cerrado».
- **Reglamento** completo en `docs/reglamento_estacionamiento.txt`. Puntos que la app comunica (sin sustituirlo): tarjetón visible, velocidad máx. 10 km/h, la reserva **no sustituye** el reglamento, la institución no se responsabiliza por daños o robos, cajones accesibles restringidos. No cites números de artículo en la UI salvo que los verifiques contra el documento.

### Máquina de estados de la reserva

`pendiente → activa → finalizada` · `pendiente → cancelada` (usuario) · `pendiente → expirada` (tolerancia vencida; genera falta) · `activa → excedida` (pasó `fin` + gracia; avisa) · `excedida → finalizada` (salida o cierre) · `reasignada` (cajón ocupado verificado; sin falta). Solo `pendiente`, `activa` y `excedida` bloquean el cajón. Toda transición vive en funciones SQL (ver `0001_init.sql`) y se registra en `reservation_events`.

### Reglas (valores propuestos, en `settings`)

Tolerancia 15 min · 1 reserva vigente por usuario · 3 vehículos · 3 faltas en 30 días → bloqueo de 7 días · gracia 10 min · anticipación máx. 24 h · retención 12 meses (luego anonimizar) · llegada permitida desde 15 min antes del inicio.

### Ocupación sin sensores

`slot_live` (tabla publicada por Realtime) se recalcula por *triggers* y por `refresh_slot_live()` cada minuto. Mecanismos que la mantienen veraz: check-in (QR + GPS), check-out («Ya me fui»), liberación automática, confirmación manual de guardia/admin y reportes de usuarios. El cálculo de «cerrado» se hace en el cliente con `schedules`/`closed_dates` (públicos).

---

## 5. Base de datos

`supabase/migrations/0001_init.sql` es el **punto de partida** (tablas, RLS, funciones de reserva, QR firmado, trabajos programados, valores por defecto). **No está probado contra una base real:** primero levanta Supabase local (`supabase start`), aplícalo, corrige lo necesario con migraciones nuevas (`0002_…`) y agrega pruebas SQL (pgTAP o scripts) para: traslape de reservas, una reserva vigente por usuario, bloqueo por faltas, horarios, token QR, GPS, RLS (un usuario no lee datos de otro).

Notas que difieren de documentos anteriores: el rol va en `profiles.role` (no en `tipo_acceso`); existen `slot_live`, `announcements` y la vista `slots_public` (el cliente nunca lee `slots.qr_secret`); `activa` pasa a `excedida` al vencer `fin + gracia`.

Códigos de error de las funciones → mensajes de interfaz: `usuario_bloqueado` → «Reservas pausadas hasta…»; `invitado_sin_reservas`; `vehiculo_invalido`; `cajon_no_disponible`; `cajon_ocupado` → hoja «Alguien reservó este cajón» (pantalla Conflicto); `ya_tienes_reserva` → hoja ReservarLimite; `fuera_de_horario` → Cerrado; `fuera_de_anticipacion`; `excede_maximo`; `qr_invalido` / `cajon_equivocado` → LlegadaError; `fuera_del_estacionamiento` → LlegadaUbicacion; `tolerancia_vencida` → PaseExpirada; `muy_temprano`; `limite_vehiculos`; `demasiados_reportes`.

---

## 6. Seguridad (obligatorio)

- RLS en **todas** las tablas; usuarios solo ven lo suyo; `guardia`/`admin` leen operación; solo `admin` escribe catálogo y configuración.
- **QR del cajón:** token firmado `slotId.versión.HMAC` generado y verificado en el servidor; rotación de versión desde admin. La entrada manual del número también exige GPS y queda en bitácora.
- **Auth:** código de 6 dígitos por correo para verificar y recuperar (vence 10 min, 5 intentos); mensajes genéricos; bloqueo de 15 min tras 5 fallos; contraseña ≥ 8 con mayúscula y número; cerrar otras sesiones al cambiar contraseña; SMTP propio con plantillas en español (el correo de pruebas de Supabase no sirve en producción); confirmación con contraseña para eliminar cuenta.
- **Anti-abuso:** límites por usuario/IP en reservar, reportar y pedir códigos; reportes de «ocupado» solo cuentan con GPS dentro del estacionamiento; ≤ 5 reportes por hora.
- **Privacidad:** ubicación solo al confirmar llegada o reportar (no se guarda recorrido); aviso de privacidad y términos accesibles (texto legal por definir → página con marcador editable); eliminar cuenta borra datos personales y anonimiza reservas.
- **Web:** CSP estricta, sin `eval`, dependencias fijadas, `npm audit`/`dotnet list package --vulnerable` en CI.

---

## 7. Pantallas y rutas (diseño → ruta)

Móvil (390×844); en ≥ 1024 usa los diseños `Web*` y `TabletMapa`. Todas en `design/`.

| Ruta | Diseño(s) | Notas |
|---|---|---|
| `/` splash | Splash | Redirige según sesión |
| `/login` | Main, MainError, WebLogin | Correo + contraseña; error genérico; bloqueo tras 5 fallos |
| `/registro` | Registro | Paso 1 de 3 |
| `/verificar` | Verificar, VerificarError | Código 6 dígitos, reenviar con cuenta regresiva |
| `/recuperar`, `/nueva-contrasena` | Recuperar, Codigo | |
| `/acceso` | Acceso | Tarjetón o invitado + placas |
| `/estacionamientos` | Seleccion, SeleccionCargando, WebSeleccion, SinConexion, Cerrado, Bloqueado, Error | IMM/UMAD con 2 secciones y contadores en vivo; aviso general; banner de reserva vigente |
| `/estacionamiento/{lot}/{sec}` | Mapa, MapaOcupado, SinLugares, WebMapa, TabletMapa | Selector de sección, «Solo libres», zoom, hoja del cajón, «Asígname uno», reportar |
| `/reservar/{slot}` | Reservar, ReservarProgramar, ReservarLimite, Conflicto | Ahora/Programar, duración, vehículo, límites del servidor |
| `/reserva/{id}` | Pase, PaseUrgente, PaseConfirmada, PaseExpirada, Excedida | Cuenta regresiva real; estados por `estado` |
| `/reserva/{id}/extender` | Extender | Hoja |
| `/reserva/{id}/cancelar` | Cancelar | Diálogo |
| `/reserva/{id}/llegada` | Llegada, LlegadaManual, LlegadaOk, LlegadaError, LlegadaUbicacion, PermisoCamara, PermisoUbicacion | Escáner + verificación en 3 pasos |
| `/reserva/{id}/ocupado` | Ocupado | Reporte + reasignación |
| `/reserva/{id}/salida` | Salida, SalidaOk | «Ya me fui» |
| `/reservas` | Reservas, ReservasVacio, WebReservas | Vigentes/Historial; «Reservar de nuevo» |
| `/avisos`, `/avisos/preferencias` | Notificaciones, NotificacionesVacio, PreferenciasAvisos | Los avisos de reserva activa no se pueden apagar |
| `/cuenta` y subrutas | Cuenta, EditarPerfil, CambiarPass, Vehiculos, EditarVehiculo, Reglamento, EliminarCuenta, Ayuda | |
| Globales | SesionExpirada, ActualizarApp, Mantenimiento | Interceptores de sesión/versión/servicio |
| `/admin/*` | AdminResumen, AdminMapa, AdminCaseta, AdminReservas, AdminReportes, AdminUsuarios, AdminAvisos, AdminConfig | Solo `guardia`/`admin` (guardia: Mapa, Caseta, Reportes) |

Además (sin diseño, implementar sencillo): `/admin/qr` — hoja **imprimible** de QR por cajón (código legible grande + QR del token firmado, 6 por hoja A4) y `/cuenta/privacidad` con marcador de texto legal.

**Admin:** Resumen (KPIs, gráfica de ocupación por hora, atención, próximas llegadas) · Mapa en vivo (cambiar estado de cajón, mantenimiento, rotar QR, bitácora) · Caseta (buscar placas, validar reserva y tipo de acceso, confirmar llegada manual) · Reservas (filtros) · Reportes (verificar GPS, reasignar, cerrar, marcar falso) · Usuarios (faltas, bloquear/desbloquear) · Avisos (publicar con audiencia y vigencia) · Configuración (reglas, horarios, cajones reservables). Todo cambio manual queda en bitácora.

---

## 8. Notificaciones

Dentro de la app (tabla `notifications` + Realtime) siempre. Push/web-push y notificaciones locales de MAUI: como mejora tras el MVP si el tiempo lo permite (documenta el estado). Eventos: reserva confirmada, llegada por vencer (15 min antes de `tolerancia_hasta`), expirada, excedida, lugar disponible («Avísame»), aviso de la universidad.

---

## 9. Pruebas y definición de terminado

- **Core:** pruebas unitarias de reglas puras (formateo de horas, cuenta regresiva, mapeo de errores).
- **Componentes:** bUnit para cada componente reutilizable y para las pantallas con estados.
- **SQL:** pruebas de las funciones y de RLS (ver sección 5).
- **E2E (Playwright, cabeza web contra Supabase local):** registro → verificar → acceso → ver mapa → reservar → confirmar llegada (con token generado por script) → «Ya me fui»; reserva que expira y genera falta; login con error; sin conexión; admin cambia un cajón y el mapa del usuario se actualiza.
- **Accesibilidad:** axe-core en las pantallas clave; sin violaciones serias.
- **Terminado =** compila sin *warnings* nuevos, pruebas verdes, flujos E2E verdes, sin secretos en el repo, `docs/SETUP.md` permite a una persona nueva levantar todo, y cada pantalla de `design/` tiene su implementación y estados.

---

## 10. Fases sugeridas (un commit por fase, mínimo)

0. Esqueleto de solución, RCL, dos cabezas, CI, `docs/`, tokens CSS y componentes base.
1. Supabase local, migración aplicada y corregida, pruebas SQL, cliente C#, `ISessionStore`.
2. Autenticación completa (registro, verificación, login, recuperación, acceso/vehículos, cuenta).
3. Catálogo + selección + mapa con Realtime + estados globales (carga, sin conexión, cerrado, bloqueado, error).
4. Reservar (ahora/programar), pase, cancelar, extender, límites y conflicto.
5. Llegada (QR + GPS + manual + permisos), salida, ocupado/reasignación, expiración y faltas.
6. Reservas, avisos (Realtime), preferencias, ayuda, reglamento/privacidad, eliminar cuenta.
7. Panel de administración y hoja de QR imprimible.
8. Versiones web y tableta, PWA, MAUI Android/Windows, despliegue, E2E y accesibilidad.
9. Endurecimiento: revisión de seguridad, rendimiento (tamaño de descarga WASM, *lazy loading*), documentación final.

---

## 11. Trabajo con el repositorio

Rama de trabajo: la que esté activa (el equipo usa ramas personales `derek`, `santiago`, `omar`). **No hagas push a `main` ni *force-push*.** Commits en español, formato convencional (`feat:`, `fix:`, `docs:`, `test:`). Nunca incluyas `.env`, claves ni archivos de usuario. Pull requests solo si el usuario lo pide.

---

## 12. Decisiones pendientes del equipo (configurables, no bloquean el desarrollo)

1. Número real de cajones por sección y planos finales (hoy: datos de demostración en `seed.sql`).
2. Nombre oficial de las secciones de IMM y UMAD.
3. Coordenadas GPS y radio de cada estacionamiento (hoy 0,0 = marcador).
4. Tiempo máximo por visita por sección (`sections.max_minutos`).
5. Qué puede hacer un invitado (`invitado_puede_reservar` y límites).
6. Porcentaje de cajones reservables por sección (`slots.reservable`) y política de cajones accesibles.
7. Si el tarjetón se valida en la app o solo en caseta.
8. Teléfono de Seguridad, texto del aviso general, textos legales (privacidad y términos).
9. Proveedor SMTP y dominio remitente.
10. Autorización de la universidad para nombre/logo y para pegar QR en los cajones.

Registra en `docs/PENDIENTES.md` cualquier otra duda que surja, con la opción que elegiste mientras tanto.
