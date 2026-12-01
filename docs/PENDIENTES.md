# Pendientes (decisión del equipo / trabajo futuro)

## Negocio (configurables; opción elegida mientras tanto)
| Tema | Mientras tanto |
|---|---|
| Número real de cajones y planos finales | Seed de demostración; cuadrícula automática |
| Nombres oficiales de secciones | «Sección 1/2», editables en Configuración |
| Coordenadas y radio por estacionamiento | 0,0 (marcador) + aviso en Configuración; **sin ellas el GPS no valida** |
| Tiempo máximo por visita | Sin límite (`sections.max_minutos`) |
| Invitados | Pueden reservar (`invitado_puede_reservar`) |
| % de cajones reservables / accesibles | 100 % de los normales; accesibles no reservables en seed |
| Validación del tarjetón | Solo en caseta; el número es opcional |
| Teléfono de Seguridad, correo de soporte, textos legales | Vacíos: la app muestra «por definir» |
| SMTP y dominio remitente | Correo de pruebas (solo desarrollo) |
| Autorización de nombre/logo/QR | Pendiente de la universidad |

## Técnico
- Editor de cajones y plano en Administración (hoy: SQL o seed; `pos_x/pos_y` ya soportados).
- Notificaciones push / locales nativas (hoy: avisos dentro de la app + Realtime).
- La app MAUI se compiló (Android/Windows) pero no se ejecutó en un dispositivo.
- Los límites de tasa por IP dependen de GoTrue/Vercel; no hay límite propio de reservas fallidas (ver DECISIONES).
- Mover `AngleSharp` (dependencia de bUnit 1.40, solo pruebas) a una versión sin aviso al migrar a bUnit 2.
- Reservas programadas más allá de hoy/mañana, historial paginado, búsqueda en Reservas de administración por texto.
- Mapa en pantallas de 390 px: los botones de zoom (+/−) tapan parcialmente el último cajón de la fila superior (p. ej. A-10). Reubicar los controles o dar margen al plano.
- Pase en estado `pendiente` se rotula «Activa» (`Reserva.razor`); puede confundirse con el estado SQL `activa` (tras la llegada dice «Confirmada»). Evaluar «Pendiente de llegada».
- El pase no muestra un QR (el QR vive en el cajón). Si la cátedra exige «confirmación con QR» literal, agregar un QR de identificación para caseta sin cambiar las reglas del servidor.

## Hallazgos de la verificación contra Supabase local real (Postgres 17.6.1.106)
- **Verificado:** migraciones 0001-0005, `pg_cron` (3 trabajos), publicación Realtime, 215 verificaciones SQL, Edge Function
  `auth-login` (bloqueo al 5.º fallo, también con la contraseña correcta), `tick` (401 sin secreto) y 13 pruebas E2E
  (registro con código por correo, reservar, llegada manual y por QR con cámara falsa, expiración con falta, sin conexión,
  Realtime admin -> mapa de usuario, accesibilidad con axe) en 3 corridas seguidas.
- **RIESGO A REVISAR ANTES DE PUBLICAR:** en la imagen local `supabase/postgres:17.6.1.106`, cualquier llamada a una función
  **sin permiso EXECUTE** (incluso `pg_read_file`) termina el servidor con una violación de segmento (señal 11), no con
  «permission denied». Con PostgREST, `POST /rest/v1/rpc/job_tick` con la clave anónima podría provocar lo mismo.
  No es código de uPark (se reproduce con una función nativa). Pasos: (1) probar en un proyecto Supabase de pruebas hospedado;
  (2) actualizar el Supabase CLI/imagen y repetir; (3) si persiste, reportarlo a Supabase y, como mitigación, conceder
  EXECUTE a `anon`/`authenticated` en las RPC públicas (todas validan la sesión por dentro) y mover las funciones internas a un
  esquema no expuesto. Las pruebas SQL verifican permisos de funciones con `has_function_privilege` para no provocar el fallo.
- Windows: Docker Desktop (instalación por usuario) deja `docker.exe` en `%LOCALAPPDATA%\Programs\DockerDesktop\resources\bin`;
  agrégalo al PATH de la terminal si `docker` no se reconoce.
