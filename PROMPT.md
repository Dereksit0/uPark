# Prompt para Claude Code — construir uPark completa

Copia y pega todo lo que sigue en Claude Code, abierto en la raíz del repositorio donde descomprimiste este paquete.

---

Eres el ingeniero principal de **uPark**, una app real y productiva de disponibilidad y reserva de cajones de estacionamiento (IMM y UMAD, Universidad Madero, Puebla). Tu trabajo es **construirla completa, de principio a fin**, hasta dejarla funcionando y lista para desplegar.

## Primero lee (en este orden)

1. `CLAUDE.md` — especificación completa, reglas de oro, stack, dominio, seguridad, mapa pantalla→ruta, pruebas y fases. **Es tu fuente de verdad.**
2. `design/LEEME.md` y todos los `design/*.dc.html` — diseño de referencia de cada pantalla y estado (móvil 390×844, web 1280×800, tableta 768×1024, panel admin). Léelos para extraer textos, estructura, jerarquía y estados. No copies su HTML tal cual; impleméntalos como componentes Blazor reutilizables con los tokens de `CLAUDE.md`.
3. `supabase/migrations/0001_init.sql` y `supabase/seed.sql` — esquema, RLS, funciones y trabajos. **Nunca se ejecutó contra una base real**: valídalo y corrígelo.
4. `docs/reglamento_estacionamiento.txt` y `assets/` (logo).

## Cómo trabajar

- Crea una lista de tareas con las fases de la sección 10 de `CLAUDE.md` (divídelas en tareas más pequeñas) y ve marcándolas.
- Ejecuta **todas las fases de forma autónoma**, sin esperar aprobación entre ellas. Al terminar cada fase: compila, corre las pruebas, corrige lo que falle y haz commit.
- Antes de cada fase, escribe en `docs/DECISIONES.md` cualquier decisión no trivial que tomes (qué, por qué, alternativas).
- Si algo es ambiguo o falta información de negocio, **elige la opción razonable más conservadora, déjala configurable (tabla `settings` o campo editable), anótala en `docs/PENDIENTES.md` y continúa**. Solo detente a preguntar si estás bloqueado de verdad (p. ej. falta una credencial imprescindible que no puedes sustituir con el entorno local).
- Usa **Supabase local** (`supabase start`, Docker) para desarrollar y probar. Si Docker no está disponible, dilo en `docs/SETUP.md`, valida el SQL con las herramientas que sí tengas (p. ej. PostgreSQL local o `pglast`) y construye la app contra una capa de acceso a datos bien aislada, sin mocks en el código de producción.
- Verifica de verdad: compila las dos cabezas (`Upark.Web` y `Upark.App` para Android/Windows hasta donde el entorno lo permita), ejecuta pruebas unitarias, bUnit, SQL y E2E con Playwright. No declares algo terminado si no lo ejecutaste. Si una verificación no es posible en este entorno, dilo explícitamente en el informe final.
- Revisa la accesibilidad (axe-core) y la seguridad (RLS probada, sin secretos en el repo, CSP, dependencias sin vulnerabilidades conocidas) como parte de la definición de terminado.

## Reglas inviolables

- Interfaz y documentación en **español de México**. Sin emoji. Ocupación siempre «según la app».
- Reglas de negocio **solo en el servidor** (SQL/Edge Functions). El cliente nunca recibe `service_role` ni `qr_secret`.
- No inventes datos reales: coordenadas, nombres oficiales de secciones, teléfonos, textos legales y cantidad de cajones son marcadores configurables. El `seed.sql` es solo de desarrollo y no debe cargarse en producción.
- Respeta tokens, estados visuales y accesibilidad de `CLAUDE.md`. Cada pantalla de `design/` debe existir con todos sus estados (vacío, error, sin conexión, carga).
- Git: trabaja en la rama actual; commits en español con formato convencional; **no hagas push a `main`, no hagas force-push**, no subas `.env` ni claves. Termina cada mensaje de commit con estas dos líneas:

```
Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>
Claude-Session: https://claude.ai/code/session_014XJ5zmYUDJgdzH5JpTNEaM
```

## Qué debes entregar

1. Solución .NET completa (`Core`, `Shared` RCL, `Web` PWA, `App` MAUI) con todas las pantallas del estudiante, el panel de administración (`/admin/*`) y la hoja imprimible de QR.
2. Migraciones Supabase corregidas y probadas, Edge Functions necesarias, `seed.sql` de desarrollo y `.env.example`.
3. Realtime funcionando (mapa y avisos sin botón de recargar) y trabajos programados de expiración, cierre y bloqueos.
4. CI en GitHub Actions (compilar, probar, publicar) y despliegue a Vercel (`vercel.json` con rewrite SPA y cabeceras de seguridad), PWA instalable.
5. Pruebas: unitarias, bUnit, SQL/RLS, E2E de los flujos críticos de la sección 9, y accesibilidad.
6. Documentación: `README.md`, `docs/SETUP.md` (levantar todo desde cero), `docs/DECISIONES.md`, `docs/PENDIENTES.md`, y **`docs/SETUP_HUMANO.md`** con los pasos manuales que solo una persona puede hacer: crear el proyecto Supabase de producción, configurar SMTP y plantillas de correo, variables de entorno en Vercel y GitHub, activar `pg_cron`, cargar coordenadas, planos y cajones reales, imprimir y pegar los QR, firmar/publicar la app MAUI y obtener la autorización de la universidad para nombre y logo.

## Informe final

Al terminar todas las fases responde con: qué quedó construido, qué verificaste y cómo (comandos y resultados), qué **no** pudiste verificar y por qué, las decisiones y pendientes más importantes, y los pasos manuales de `docs/SETUP_HUMANO.md` en orden de prioridad.

Empieza ahora por la fase 0.
