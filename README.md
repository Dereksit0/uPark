# uPark

Disponibilidad y reserva de cajones de estacionamiento (IMM y UMAD, Universidad Madero, Puebla).
Blazor (RCL compartida) con dos cabezas —**Web PWA** y **MAUI Android/Windows**— sobre **Supabase** (Postgres, Auth, Realtime,
Edge Functions, pg_cron). Las reglas de negocio viven en el servidor (SQL); el cliente solo presenta.

```
src/Upark.Core     modelos, reglas puras, interfaces
src/Upark.Shared   RCL: pantallas, componentes, servicios (REST de Supabase, Realtime)
src/Upark.Web      Blazor WebAssembly PWA (Vercel)
src/Upark.App      .NET MAUI Blazor Hybrid (Android, Windows)
supabase/          migraciones, seed (solo desarrollo), Edge Functions, plantillas de correo, pruebas SQL
tests/             Core, bUnit, E2E (Playwright .NET)
docs/              SETUP, SETUP_HUMANO, DECISIONES, PENDIENTES, reglamento
```

- Empezar: [docs/SETUP.md](docs/SETUP.md) · pasos manuales: [docs/SETUP_HUMANO.md](docs/SETUP_HUMANO.md)
- Especificación y reglas de oro: [CLAUDE.md](CLAUDE.md) · diseño de referencia: `design/`
- La disponibilidad se muestra siempre «según la app» (no hay sensores).
