# Pasos manuales (solo una persona puede hacerlos), por prioridad

1. **Autorización de la universidad** para usar el nombre y el logo «UMAD/IMM» en la app y para pegar QR en los cajones.
   Sin esto no publiques. El logo incluido (`assets/`) es el de uPark.
2. **Proyecto Supabase de producción**: crear en supabase.com; elegir región cercana (EE. UU. Este/Oeste).
   Guardar la URL y la clave *anon/publishable* (públicas) y la `service_role` (secreta; nunca al repo ni al cliente).
3. **Aplicar migraciones**: `supabase link --project-ref <ref>` y `supabase db push`. **No** ejecutar `seed.sql`.
4. **Activar `pg_cron`** (Database > Extensions) y volver a aplicar `0003_cron.sql` (o `supabase db push`). Verificar en
   `select * from cron.job;` los trabajos `upark-*`. Si no puedes activarlo, programa `supabase/functions/tick` cada minuto
   (`supabase secrets set TICK_SECRET=<aleatorio>`; `supabase functions deploy tick --no-verify-jwt`).
5. **Edge Function de login**: `supabase functions deploy auth-login --no-verify-jwt` y
   `supabase secrets set ALLOWED_ORIGINS=https://<tu-dominio>`.
6. **Auth (Dashboard > Authentication)**: confirmación de correo activa; contraseña mínima 8 con mayúscula/minúscula/número;
   vigencia del código 600 s; límites de tasa (token_verifications bajo); URL del sitio y *redirect URLs*.
7. **SMTP propio** (Authentication > SMTP): el correo de pruebas de Supabase no sirve en producción. Definir el remitente/dominio
   y pegar las plantillas en español de `supabase/templates/*.html` (asunto «Tu código de verificación de uPark» / «Recupera tu
   contraseña de uPark»). Las plantillas deben mostrar `{{ .Token }}`.
8. **Primer administrador**: registrarte en la app y ejecutar en el SQL editor
   `update profiles set role='admin' where email='tu@correo';` (los guardias se asignan luego desde Administración > Usuarios).
9. **Datos reales**: en Administración > Configuración captura coordenadas y radio de cada estacionamiento, nombres de
   secciones, tiempo máximo por visita, horarios, festivos, teléfono de Seguridad, correo de soporte y textos legales
   (privacidad y términos). Carga los **cajones reales** (insert en `slots`; opcional `pos_x/pos_y/ancho/alto` para el plano)
   y marca cuáles son reservables/accesibles.
10. **Imprimir y pegar los QR**: Administración > Hoja de QR, imprimir en A4 (6 por hoja), pegar uno por cajón con el número
    pintado al lado. Si rotas un QR, imprime el nuevo.
11. **Vercel**: crear el proyecto; en GitHub (Settings > Secrets and variables) definir `VERCEL_TOKEN`, `VERCEL_ORG_ID`,
    `VERCEL_PROJECT_ID` (secrets) y `UPARK_SUPABASE_URL`, `UPARK_SUPABASE_ANON_KEY` (variables). El workflow publica en
    cada push a `main`. Ajusta el dominio en `ALLOWED_ORIGINS` y, si usas dominio propio de Supabase, `connect-src` se
    completa solo en `finalize-web.py`.
12. **Protección de ramas** en GitHub para `main` (revisiones obligatorias y CI verde).
13. **App MAUI**: Android — generar *keystore* de firma, `dotnet publish -f net10.0-android -c Release -p:AndroidKeyStore=true ...`
    y subir el AAB a Play Console; Windows — firmar (MSIX/ certificado) o distribuir el instalador. Definir el
    `ApplicationId` definitivo en `Upark.App.csproj`. iOS está fuera de alcance.
14. **Revisión legal/privacidad** del aviso, términos y retención (12 meses) con la universidad.
