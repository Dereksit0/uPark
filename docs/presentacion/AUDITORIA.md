# Auditoría del estado real de uPark

Fecha: 1 de diciembre de 2026 · Rama `derek` · Todo lo de esta tabla se ejecutó o leyó del repositorio en esta sesión.
`[NO VERIFICADO]` = no pude comprobarlo y no lo afirmo.

## Qué se ejecutó hoy (y su resultado)

| Comprobación | Comando / medio | Resultado |
|---|---|---|
| Pruebas de reglas puras (Core) | `dotnet test tests/Upark.Core.Tests` | **115 de 115** |
| Pruebas de componentes y pantallas (bUnit) | `dotnet test tests/Upark.Shared.Tests` | **138 de 138** |
| Pruebas SQL (reservas, estados, RLS, QR, GPS) en base limpia | `supabase/tests/run.sh` dentro del contenedor de Postgres | **215 verificaciones «ok», salida 0** |
| E2E con Playwright contra Supabase real + accesibilidad axe | `dotnet test tests/Upark.E2E` | **13 de 13** (registro con código por correo, reservar, llegada manual y por QR con cámara falsa, expiración con falta, sin conexión, Realtime admin→usuario, axe) |
| Compilación de la cabeza MAUI para Windows | `dotnet build src/Upark.App -f net10.0-windows10.0.19041.0 -c Release` | **0 errores, 2 advertencias** |
| Paquetes vulnerables | `dotnet list package --vulnerable --include-transitive` | Solo `AngleSharp 1.2.0` (moderada), dependencia **de pruebas** de bUnit, suprimida a propósito y registrada en `docs/PENDIENTES.md` |
| App web completa | publicada y servida; capturas generadas con la app real | 36 capturas en `capturas/` |

No se ejecutó: la app MAUI en un dispositivo, la cabeza Android hoy, la cámara real, el GPS real, un iPhone, el despliegue a Vercel, SMTP real, un proyecto Supabase hospedado. Ver «Lo que NO está verificado».

## Requisitos del enunciado vs. el código

| Requisito del enunciado | Estado | Dónde está |
|---|---|---|
| Consultar cuántos cajones hay disponibles en cada zona | **Funciona** (captura 05, E2E) | Pantalla `src/Upark.Shared/Pages/App/Estacionamientos.razor`; vista SQL `section_counts` (`0002_hardening_and_features.sql:237`) con `libres` y `total` por sección |
| Zona / Cajón / Reserva como entidades | **Funciona** | Tablas `sections` (zona), `slots` (cajón: `codigo`, `section_id`, estado), `reservations` (`user_id`, `slot_id`, `inicio`, `fin`) en `0001_init.sql` |
| Disponibilidad en tiempo real | **Funciona** (captura 31–34, E2E `Admin_cambia_un_cajon…`) | Tabla `slot_live` publicada por Realtime (`0001_init.sql:610`), recalculada por triggers y por `refresh_slot_live()` cada minuto; cliente `src/Upark.Shared/Services/RealtimeClient.cs`; pantalla `Pages/App/Mapa.razor`. Respaldo: recarga cada 45 s si el WebSocket cae |
| Reservar un lugar con anticipación | **Funciona** | `Pages/App/Reservar.razor` (ahora/programar, duración, vehículo); función `create_reservation` (`0001_init.sql:337`). Anticipación máxima 24 h (`settings.anticipacion_max_h`) |
| Reservas sin traslape | **Funciona** (pruebas SQL) | Restricción de exclusión GiST sobre `(slot_id, tstzrange(inicio, fin))` (`0001_init.sql:95`) |
| Confirmación **con QR** al reservar | **PARCIAL** | La app confirma con un **pase** (`Pages/App/Reserva.razor`: cuenta regresiva, cajón, tolerancia). El pase **no dibuja un código QR**: el QR vive en el **cajón** (`slot_qr_token`, hoja imprimible `Pages/Admin/AdminQr.razor`). Es una decisión de diseño (un QR en el teléfono se puede compartir; el del cajón prueba presencia), pero no es la lectura literal del enunciado |
| Al llegar, escanear el QR para confirmar ocupación | **Funciona** en pruebas con cámara falsa; **no probado con cámara real** | Módulo `Pages/App/Escanear.razor` + `Pages/App/Llegada.razor` + `Components/QrScanner.razor` + `wwwroot/js/upark.js` (BarcodeDetector o `jsQR`); servidor `confirm_arrival` (`0001_init.sql:384`, endurecida en `0002`) que verifica el token con `verify_slot_qr_token` |
| GPS para verificar que el usuario está en el estacionamiento | **Funciona en el servidor; sin coordenadas reales** | `haversine_m` (`0001_init.sql:200`) contra `lots.lat/lng/radio_m`; cliente `ILocationService`. **Las coordenadas del seed son 0,0 (marcador):** hasta capturar las reales en Administración > Configuración, solo valida un dispositivo que reporte ~0,0. No probado con GPS real |
| Cancelar la reserva | **Funciona** (SQL y bUnit; la interfaz de cancelar se capturó pero no se confirmó la acción en E2E) | `Pages/App/Cancelar.razor`; función `cancel_reservation` (`0002_hardening_and_features.sql:463`); solo si está pendiente |
| Extender la reserva | **Funciona** (pruebas SQL; captura 13) | `Pages/App/Extender.razor`; función `extend_reservation` (`0002…:487`); solo activa/excedida, y rechaza si otra persona reservó después (`cajon_reservado_despues`) |
| Plataformas: .NET MAUI / Hybrid Blazor | **Funciona (compila); no corrido en dispositivo** | `src/Upark.App` (MAUI Blazor Hybrid, Android y Windows) y `src/Upark.Web` (WASM PWA) comparten `src/Upark.Shared` |
| Capacidad: Scan QR | Ver arriba | — |
| Capacidad: GPS | Ver arriba | — |

## Funciona de verdad · parcial · no funciona

**Funciona (con evidencia de hoy):** registro y login (código por correo, bloqueo tras 5 fallos), catálogo IMM/UMAD con 2 secciones, mapa con Realtime, reservar ahora/programar, pase, llegada por QR (cámara falsa) y manual, extender, salida, expiración con falta y bloqueo, avisos, panel de administración (resumen, mapa en vivo, caseta, reservas, reportes, usuarios, avisos, configuración, hoja de QR), estados sin conexión / cerrado / bloqueado, accesibilidad sin violaciones serias (axe).

**Parcial:** el QR de «confirmación» (ver tabla); GPS (falta coordenadas reales); notificaciones (solo dentro de la app; sin push con la app cerrada); pantalla «Pase» pendiente rotulada «Activa».

**No funciona / no existe:** push con la app cerrada; editor de cajones y plano en Administración (hoy se cargan por SQL/seed); iOS nativo (fuera de alcance; en iPhone se usa la PWA).

## Defectos encontrados hoy al preparar el paquete

1. **Corregido — indicador «En vivo» nunca aparecía** en el mapa del usuario, el mapa de administración y la selección cuando Realtime ya estaba conectado antes de abrir la pantalla (solo se enteraba por evento). Causa: `IRealtimeClient` no exponía el estado actual. Arreglo: propiedad `IsConnected` leída al iniciar; prueba nueva en `MapaVivoTests`. Los datos sí se actualizaban; solo faltaba la etiqueta.
2. **Corregido — cámara encendida sola** al abrir Escanear: ahora hay botón «Escanear QR» y «Detener cámara».
3. **Sin corregir —** en pantallas de 390 px los botones de zoom del mapa (+/−) tapan parcialmente el último cajón de la fila superior (A-10).
4. **Sin corregir —** un pase en estado `pendiente` muestra la etiqueta «Activa» (está escrito así en `Reserva.razor`); tras la llegada cambia a «Confirmada». Puede confundir con el estado SQL `activa`.

## Lo que NO está verificado

- La app MAUI **ejecutándose** en Android o Windows (solo se compiló Windows hoy; Android se compiló en una sesión previa, no hoy).
- Escaneo con **cámara física** y en **iPhone**; GPS físico.
- Despliegue en Vercel y la ejecución del flujo de CI (el repositorio no tiene remoto configurado en esta máquina).
- Un proyecto Supabase **hospedado**. Riesgo documentado: la imagen local de Postgres 17.6.1.106 se cae (señal 11) al llamar una función sin permiso EXECUTE; no es código de uPark y falta confirmarlo en un proyecto hospedado (ver `docs/PENDIENTES.md`).
- Rendimiento bajo carga: no hay prueba de carga.
- Reservas simultáneas reales (dos clientes a la vez): la restricción de exclusión lo garantiza en la base, pero no hay una prueba de concurrencia en paralelo.
- Datos oficiales: cajones, planos, coordenadas, nombres de secciones, teléfono, textos legales, SMTP, autorización de la universidad.
