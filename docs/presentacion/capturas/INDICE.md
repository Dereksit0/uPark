# Índice de capturas

Todas se generaron con la app real y Supabase local (prueba `tests/Upark.E2E/CapturasTests.cs`, Playwright/Chromium).
Móvil = 390×844 a 2× (780×1688 px). Web y administración = 1280×800. Datos: seed de demostración (IMM 90 cajones, UMAD 72).
Las cuentas, correos y la placa «E2E-123-X» son de prueba; no hay datos reales ni secretos.

| Archivo | Qué muestra | Diapositiva sugerida |
|---|---|---|
| `01-login-movil.png` | Inicio de sesión (correo + contraseña, «¿Olvidaste tu contraseña?») | Flujo de usuario · acceso |
| `02-login-error-generico-movil.png` | Error genérico («Correo o contraseña incorrectos») y aviso de bloqueo tras 5 intentos | Seguridad · autenticación |
| `03-registro-movil.png` | Registro, paso 1 | Flujo de usuario · acceso |
| `04-recuperar-movil.png` | Recuperar contraseña (código de 6 dígitos por correo) | Seguridad · autenticación |
| `05-seleccion-estacionamiento-movil.png` | IMM y UMAD con 2 secciones, «libres de total» y «Disponibilidad según la app · En vivo» | **Requisito 1: disponibilidad por zona** |
| `06-mapa-cajones-movil.png` | Mapa SVG de UMAD · Sección 1, selector de sección, «Solo libres», zoom, leyenda | Mapa y estados accesibles (patrón + color + texto) |
| `07-mapa-hoja-del-cajon-movil.png` | Hoja del cajón seleccionado con «Reservar» | Flujo · reservar |
| `08-reservar-movil.png` | Reservar: ahora/programar, duración, vehículo | Flujo · reservar |
| `09-pase-reserva-movil.png` | Pase de reserva: cajón, cuenta regresiva de tolerancia, «Escanear QR del cajón», «Cancelar» | **Requisito: confirmación de reserva** |
| `10-escaner-lee-qr-es-tu-cajon-movil.png` | El escáner leyó el QR del cajón: «Es tu cajón» + «Confirmar llegada» | **Requisito: escanear QR al llegar** |
| `11-llegada-confirmada-movil.png` | Llegada confirmada tras QR + GPS verificados en el servidor | **Requisito: QR + GPS** |
| `12-pase-reserva-activa-movil.png` | Pase con la llegada confirmada: «Te quedan…», «Ya me fui», «Extender 30 min» | Flujo · usar el cajón |
| `13-extender-movil.png` | Hoja para extender la reserva | **Requisito: extender** |
| `14-cancelar-movil.png` | Diálogo «¿Cancelar la reserva?» (reserva pendiente; no se confirmó) | **Requisito: cancelar** |
| `15-salida-ya-me-fui-movil.png` | «Ya me fui»: libera el cajón (check-out) | Disponibilidad veraz sin sensores |
| `16-mis-reservas-movil.png` | Mis reservas: vigentes e historial | Flujo · historial |
| `17-avisos-movil.png` | Avisos (notificaciones dentro de la app) | Notificaciones |
| `18-modulo-escanear-qr-movil.png` | Módulo dedicado «Escanear QR»: la cámara se enciende solo al pulsar el botón | Escaneo · privacidad de la cámara |
| `18b-escaner-camara-visor-movil.png` | Visor con la cámara activa leyendo un QR ajeno a uPark («Ese QR no es de uPark») y botón «Detener cámara» | Escaneo · validación |
| `19-estado-sin-conexion-movil.png` | Estado sin conexión: últimos datos y acciones deshabilitadas | Estados de la app |
| `20-estado-cerrado-movil.png` | «Estacionamiento cerrado» con horarios del reglamento | Estados de la app · horarios |
| `21-estado-bloqueado-movil.png` | «Reservas pausadas» por faltas (estado forzado con un script para la captura) | Reglas · faltas y bloqueo |
| `22-seleccion-web.png` | Versión web: selección de estacionamiento | Responsivo |
| `23-mapa-panel-lateral-web.png` | Versión web: mapa con panel lateral del cajón («Reservar este cajón», «Asígname uno») | Responsivo |
| `24-reservas-web.png` | Versión web: Mis reservas | Responsivo |
| `25-admin-resumen.png` | Administración · Resumen (KPIs, ocupación, atención) | Panel de administración |
| `26-admin-mapa-en-vivo.png` | Administración · Mapa en vivo (cambiar estado, mantenimiento, rotar QR) | Panel de administración · tiempo real |
| `27-admin-caseta.png` | Administración · Caseta (buscar placas, validar reserva, llegada manual) | Panel de administración · guardia |
| `28-admin-reportes.png` | Administración · Reportes de usuarios, **en su estado vacío** («No hay reportes»); la pantalla verifica GPS, reasigna y cierra reportes cuando los hay (no se generó un reporte para la captura) | Panel de administración |
| `29-admin-reservas.png` | Administración · Reservas con filtros | Panel de administración |
| `30-admin-usuarios.png` | Administración · Usuarios (faltas, bloquear/desbloquear) | Panel de administración |
| `31-tiempo-real-1-usuario-antes-movil.png` | Secuencia en vivo 1/4: mapa del usuario, A-06 libre | **Requisito: tiempo real** |
| `32-tiempo-real-2-admin-marca-ocupado.png` | Secuencia 2/4: el admin selecciona A-06 y marca «ocupado» | **Requisito: tiempo real** |
| `33-tiempo-real-3-usuario-despues-movil.png` | Secuencia 3/4: el mapa del usuario ya muestra A-06 ocupado, sin recargar | **Requisito: tiempo real** |
| `34-tiempo-real-4-admin-despues.png` | Secuencia 4/4: el admin ve la confirmación y la bitácora | Auditoría de cambios manuales |
| `35-arquitectura.png` / `35-arquitectura.svg` | Diagrama de arquitectura (cabezas Web y MAUI, RCL, Supabase) | Arquitectura |
| `36-tiempo-real.gif` | GIF de 2 cuadros: antes/después con usuario y administrador lado a lado | **Requisito: tiempo real** (si el formato lo permite) |
| `36a-tiempo-real-antes.png`, `36b-tiempo-real-despues.png` | Los dos cuadros del GIF como imágenes fijas (usuario a la izquierda, admin a la derecha) | Alternativa al GIF |

## No se pudo capturar

- Pantallas de permisos de cámara y ubicación, pantalla «Llegada fuera del estacionamiento» y «Pase expirada»: existen (hay pruebas bUnit), pero no las provoqué en las capturas de esta corrida.
- Escaneo con **cámara física** o iPhone: la cámara de estas capturas es falsa (un video con el QR firmado del cajón).
- App MAUI en ejecución (Android/Windows): solo se compiló.

## Marca

En `../marca/`: `logo.png`, `logo_white.png`, `fuentes/` (Inter 400/600 y Montserrat 600/700, licencia OFL) y `PALETA.md`.
