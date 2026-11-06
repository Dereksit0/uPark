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
- E2E y Realtime probados contra Supabase real: escritos para CI; no se ejecutaron en el entorno de desarrollo (sin Docker).
- La app MAUI se compiló (Android/Windows) pero no se ejecutó en un dispositivo.
- Los límites de tasa por IP dependen de GoTrue/Vercel; no hay límite propio de reservas fallidas (ver DECISIONES).
- Mover `AngleSharp` (dependencia de bUnit 1.40, solo pruebas) a una versión sin aviso al migrar a bUnit 2.
- Limpiar archivos de plantilla que quedan en disco: `src/Upark.Web/{Layout,Pages,App.razor,wwwroot/lib,wwwroot/css/app.css,wwwroot/sample-data}`
  y `src/Upark.App/{Components,wwwroot/lib,Resources/Images,Resources/Fonts,Resources/AppIcon/*.svg,Resources/Splash/*.svg}` (excluidos de la compilación).
- Reservas programadas más allá de hoy/mañana, historial paginado, búsqueda en Reservas de administración por texto.
