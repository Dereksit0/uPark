-- Pruebas de seguridad: RLS, privilegios de funciones y de columnas, secretos del QR.
\set ON_ERROR_STOP on
begin;

select t.mkuser('11111111-1111-1111-1111-111111111111', 'u1@test.mx', 'Usuaria Uno');
select t.mkuser('22222222-2222-2222-2222-222222222222', 'u2@test.mx', 'Usuario Dos');
select t.mkuser('44444444-4444-4444-4444-444444444444', 'guardia@test.mx', 'Guardia', 'guardia');
select t.mkuser('55555555-5555-5555-5555-555555555555', 'admin@test.mx', 'Admin', 'admin');
update lots set lat = 19.0, lng = -98.2, radio_m = 150;
select t.now_at('2026-11-09 10:00:00-06');
select set_config('t.s1', t.slot('UMAD', 'Sección 1', 'A-01')::text, true);

-- u1 y u2 tienen una reserva cada uno
do $$
declare u1 uuid := '11111111-1111-1111-1111-111111111111'; u2 uuid := '22222222-2222-2222-2222-222222222222'; r reservations;
begin
  perform t.as_user(u1);
  select * into r from create_reservation(t.slot('UMAD','Sección 1','A-01'), t.veh(u1), null, 60);
  perform t.back();
  perform set_config('t.r1', r.id::text, true);
  perform t.as_user(u2);
  select * into r from create_reservation(t.slot('UMAD','Sección 1','A-02'), t.veh(u2), null, 60);
  perform t.back();
  perform set_config('t.r2', r.id::text, true);
  insert into strikes (user_id, motivo, vence_en) values (u2, 'reserva_expirada', now() + interval '10 days');
  insert into reports (user_id, slot_id, tipo) values (u2, t.slot('UMAD','Sección 1','A-02'), 'ocupado');
end $$;

-- ============ Sin sesión (anon) ============
do $$
begin
  perform t.as_anon();
  perform t.expect('anon no lee perfiles', 'select count(*) from profiles', 'permission denied for table profiles');
  perform t.expect('anon no lee lots', 'select count(*) from lots', 'permission denied for table lots');
  perform t.expect('anon no lee slot_map', 'select count(*) from slot_map', 'permission denied for view slot_map');
  perform t.expect('anon no lee section_counts', 'select count(*) from section_counts', 'permission denied for view section_counts');
  perform t.expect('anon no reserva', format('select create_reservation(%L,%L,null,60)', current_setting('t.s1')::uuid, gen_random_uuid()), 'permission denied for function create_reservation');
  perform t.expect('anon no ejecuta trabajos', 'select job_tick()', 'permission denied for function job_tick');
  perform t.check('anon sí ve el estado de la plataforma', get_app_status() ? 'mantenimiento');
  perform t.back();
end $$;

-- ============ Usuario autenticado: lo ajeno y lo interno ============
do $$
declare u1 uuid := '11111111-1111-1111-1111-111111111111'; u2 uuid := '22222222-2222-2222-2222-222222222222';
        r1 uuid := current_setting('t.r1')::uuid; r2 uuid := current_setting('t.r2')::uuid; n int;
begin
  perform t.as_user(u1);
  select count(*) into n from profiles;                     perform t.eq('u1 solo ve su perfil', n, 1);
  select count(*) into n from vehicles;                     perform t.eq('u1 solo ve sus vehículos', n, 1);
  select count(*) into n from reservations;                 perform t.eq('u1 solo ve sus reservas (tabla)', n, 1);
  select count(*) into n from reservations_detail;          perform t.eq('u1 solo ve sus reservas (vista)', n, 1);
  select count(*) into n from reservations_detail where id = r2; perform t.eq('u1 no ve la reserva de u2', n, 0);
  select count(*) into n from reservation_events;           perform t.check('u1 solo ve eventos propios', n >= 1 and not exists (select 1 from reservation_events where reservation_id = r2));
  select count(*) into n from notifications;                perform t.eq('u1 solo ve sus avisos', n, 1);
  select count(*) into n from strikes;                      perform t.eq('u1 no ve las faltas de u2', n, 0);
  select count(*) into n from reports;                      perform t.eq('u1 no ve los reportes de u2', n, 0);
  select count(*) into n from reports_detail;               perform t.eq('u1 no ve reportes en la vista de personal', n, 0);
  select count(*) into n from users_admin;                  perform t.eq('u1 no ve la vista de usuarios admin', n, 0);
  select count(*) into n from audit_log;                    perform t.eq('u1 no ve la bitácora', n, 0);
  select count(*) into n from settings;                     perform t.eq('u1 no lee la tabla settings', n, 0);
  select count(*) into n from public_settings;              perform t.check('u1 lee los ajustes públicos', n >= 5);
  select count(*) into n from public_settings where clave in ('modo_mantenimiento', 'app_version_minima');
                                                            perform t.eq('los ajustes internos no son públicos', n, 0);
  select count(*) into n from slot_map;                     perform t.check('u1 ve el mapa', n > 100);
  perform t.expect('u1 no lee slots (qr_secret)', 'select qr_secret from slots', 'permission denied for table slots');
  perform t.check('la vista slot_map no expone secretos', not exists (
    select 1 from information_schema.columns where table_name in ('slot_map','slots_public','section_counts') and column_name in ('qr_secret','qr_version')));
  perform t.expect('u1 no genera tokens QR', format('select slot_qr_token(%L)', current_setting('t.s1')::uuid), 'permission denied for function slot_qr_token');
  perform t.expect('u1 no pide tokens como admin', format('select admin_slot_qr_token(%L)', current_setting('t.s1')::uuid), 'solo_admin');
  perform t.expect('u1 no imprime la hoja de QR', 'select * from admin_qr_sheet()', 'solo_admin');
  perform t.expect('u1 no rota QR', format('select admin_rotate_qr(%L)', current_setting('t.s1')::uuid), 'solo_admin');
  perform t.back();
end $$;

-- ============ Escrituras directas prohibidas ============
do $$
declare u1 uuid := '11111111-1111-1111-1111-111111111111'; u2 uuid := '22222222-2222-2222-2222-222222222222'; r1 uuid := current_setting('t.r1')::uuid;
begin
  perform t.as_user(u1);
  perform t.expect('no se inserta una reserva a mano', format('insert into reservations (user_id, vehicle_id, slot_id, inicio, fin, tolerancia_hasta) values (%L,%L,%L, now(), now() + interval ''1 hour'', now())', u1, t.veh(u1), current_setting('t.s1')::uuid), 'permission denied for table reservations');
  perform t.expect('no se edita una reserva a mano', format('update reservations set estado = ''activa'' where id = %L', r1), 'permission denied for table reservations');
  perform t.expect('no se borra una reserva', format('delete from reservations where id = %L', r1), 'permission denied for table reservations');
  perform t.expect('no se escribe en slot_live', 'update slot_live set estado = ''libre''', 'permission denied for table slot_live');
  perform t.expect('no se crean avisos', format('insert into notifications (user_id, tipo, titulo) values (%L, ''x'', ''x'')', u2), 'permission denied for table notifications');
  perform t.expect('no se crean faltas', format('insert into strikes (user_id, motivo, vence_en) values (%L, ''x'', now())', u1), 'permission denied for table strikes');
  perform t.expect('no se escribe en la bitácora', 'insert into audit_log (accion, entidad) values (''x'', ''x'')', 'permission denied for table audit_log');
  perform t.expect('no se invoca log_event', format('select log_event(%L, ''x'')', current_setting('t.r2')::uuid), 'permission denied for function log_event');
  perform t.expect('no se invocan trabajos', 'select job_expire_reservations()', 'permission denied for function job_expire_reservations');
  perform t.expect('no se invoca refresh_slot_live', 'select refresh_slot_live()', 'permission denied for function refresh_slot_live');
  perform t.expect('no se anonimiza a mano', 'select job_anonymize_old()', 'permission denied for function job_anonymize_old');
  perform t.expect('no se usa el control del inicio de sesión', 'select auth_attempt_ok(''x'')', 'permission denied for function auth_attempt_ok');
  -- perfil: solo columnas permitidas
  update profiles set nombre = 'Nombre Nuevo' where id = u1;
  perform t.check('u1 edita su nombre', (select nombre from profiles where id = u1) = 'Nombre Nuevo');
  update profiles set tipo_acceso = 'invitado' where id = u1;
  perform t.check('u1 cambia su tipo de acceso', (select tipo_acceso from profiles where id = u1) = 'invitado');
  perform t.expect('u1 no se hace admin', format('update profiles set role = ''admin'' where id = %L', u1), 'permission denied for table profiles');
  perform t.expect('u1 no se desbloquea', format('update profiles set estado = ''activo'', bloqueado_hasta = null where id = %L', u1), 'permission denied for table profiles');
  perform t.expect('u1 no cambia su correo de perfil', format('update profiles set email = ''x@x.com'' where id = %L', u1), 'permission denied for table profiles');
  update profiles set nombre = 'Hackeado' where id = u2;
  perform t.back();
  perform t.eq('u1 no puede editar el perfil de u2', (select nombre from profiles where id = u2), 'Usuario Dos');
  perform t.as_user(u1);
  -- avisos propios: marcar leído sí, de otra persona no
  update notifications set leida_en = now();
  perform t.check('u1 marca sus avisos como leídos', (select count(*) from notifications where leida_en is not null) = 1);
  perform t.expect('no se edita el contenido del aviso', 'update notifications set titulo = ''x''', 'permission denied for table notifications');
  perform t.back();
  perform t.eq('los avisos de u2 siguen sin leer', (select count(*) from notifications where user_id = u2 and leida_en is null)::int, 1);
  -- vehículos
  perform t.as_user(u1);
  insert into vehicles (user_id, placas) values (u1, ' xyz 123 ');
  perform t.check('placas normalizadas', exists (select 1 from vehicles where placas = 'XYZ123'));
  insert into vehicles (user_id, placas) values (u1, 'qwe-456');
  perform t.expect('máximo 3 vehículos', format('insert into vehicles (user_id, placas) values (%L, %L)', u1, 'ZZZ-999'), 'limite_vehiculos');
  perform t.expect('no se crea un vehículo a nombre de otra persona', format('insert into vehicles (user_id, placas) values (%L, %L)', u2, 'HHH-111'), 'new row violates row-level security policy for table "vehicles"');
  perform t.expect('no se borra el vehículo de una reserva vigente', format('delete from vehicles where id = %L', t.veh(u1)), 'vehiculo_en_uso');
  perform t.back();
end $$;

-- ============ Personal ============
do $$
declare g uuid := '44444444-4444-4444-4444-444444444444'; adm uuid := '55555555-5555-5555-5555-555555555555'; n int; ns int := (select count(*) from slots);
begin
  perform t.as_user(g);
  select count(*) into n from reservations_detail;  perform t.eq('guardia ve todas las reservas', n, 2);
  select count(*) into n from reports_detail;       perform t.eq('guardia ve los reportes', n, 1);
  select count(*) into n from profiles;             perform t.check('guardia ve perfiles', n >= 4);
  select count(*) into n from users_admin;          perform t.eq('guardia no ve la administración de usuarios', n, 0);
  select count(*) into n from settings;             perform t.eq('guardia no lee settings', n, 0);
  perform t.expect('guardia no puede publicar avisos', 'insert into announcements (titulo, mensaje) values (''x'', ''x'')', 'new row violates row-level security policy for table "announcements"');
  perform t.expect('guardia no genera la hoja de QR', 'select * from admin_qr_sheet()', 'solo_admin');
  perform t.back();

  perform t.as_user(adm);
  select count(*) into n from settings;             perform t.check('admin lee settings', n >= 10);
  select count(*) into n from users_admin;          perform t.check('admin ve usuarios', n >= 4);
  perform t.expect('admin no escribe settings directo', 'update settings set valor = ''1'' where clave = ''tolerancia_min''', 'permission denied for table settings');
  insert into announcements (titulo, mensaje, audiencia) values ('Cierre', 'Sección 2 cerrada', 'umad');
  perform t.check('admin publica un aviso', (select creado_por from announcements limit 1) = adm);
  select count(*) into n from admin_qr_sheet();     perform t.eq('hoja de QR con todos los cajones', n, ns);
  perform t.check('token del QR con formato id.versión.firma', (select token ~ '^[0-9a-f-]{36}\.1\.[0-9a-f]{64}$' from admin_qr_sheet() limit 1));
  perform admin_rotate_qr(current_setting('t.s1')::uuid);
  perform t.back();
  perform t.eq('rotar el QR sube la versión', (select qr_version from slots where id = current_setting('t.s1')::uuid), 2);
  perform t.check('el token viejo deja de valer', not verify_slot_qr_token(current_setting('t.s1')::uuid,
    current_setting('t.s1') || '.1.' || encode(extensions.hmac(convert_to(current_setting('t.s1') || '.1', 'UTF8'), (select qr_secret from slots where id = current_setting('t.s1')::uuid), 'sha256'), 'hex')));
  perform t.as_user('11111111-1111-1111-1111-111111111111');
  select count(*) into n from announcements; perform t.eq('un usuario ve avisos vigentes', n, 1);
  perform t.back();
end $$;

-- ============ Control de inicio de sesión (solo service_role) ============
do $$
declare h text := 'hash-prueba'; r timestamptz; i int;
begin
  perform t.as_service();
  perform t.check('sin intentos no hay bloqueo', auth_attempt_check(h) is null);
  for i in 1..4 loop r := auth_attempt_fail(h); end loop;
  perform t.check('4 fallos no bloquean', r is null and auth_attempt_check(h) is null);
  r := auth_attempt_fail(h);
  perform t.check('5 fallos bloquean 15 minutos', r is not null and r > now() + interval '14 minutes' and auth_attempt_check(h) is not null);
  perform auth_attempt_ok(h);
  perform t.check('un acceso correcto reinicia el contador', auth_attempt_check(h) is null);
  perform t.back();
end $$;

-- ============ Eliminar cuenta ============
do $$
declare u1 uuid := '11111111-1111-1111-1111-111111111111'; r1 uuid := current_setting('t.r1')::uuid;
begin
  perform t.as_user(u1);
  perform t.expect('eliminar cuenta sin reautenticar', 'select delete_my_account()', 'reautenticacion_requerida');
  perform t.back();
  perform t.as_user_amr(u1, extract(epoch from now())::bigint - 900);
  perform t.expect('reautenticación vieja (15 min)', 'select delete_my_account()', 'reautenticacion_requerida');
  perform t.back();
  perform t.as_user_amr(u1, extract(epoch from now())::bigint - 30);
  perform delete_my_account();
  perform t.back();
  perform t.eq('se borra el perfil', (select count(*) from profiles where id = u1)::int, 0);
  perform t.eq('se borran los vehículos', (select count(*) from vehicles where user_id = u1)::int, 0);
  perform t.eq('se borran los avisos', (select count(*) from notifications where user_id = u1)::int, 0);
  perform t.eq('la reserva queda anónima', (select user_id is null and vehicle_id is null from reservations where id = r1), true);
  perform t.eq('la reserva pendiente se canceló', (select estado::text from reservations where id = r1), 'cancelada');
end $$;

-- ============ Realtime y privilegios generales ============
do $$
begin
  perform t.check('Realtime publica slot_live', exists (select 1 from pg_publication_tables where pubname = 'supabase_realtime' and tablename = 'slot_live'));
  perform t.check('Realtime publica notifications', exists (select 1 from pg_publication_tables where pubname = 'supabase_realtime' and tablename = 'notifications'));
  perform t.check('Ninguna otra tabla se publica por Realtime', not exists (select 1 from pg_publication_tables where pubname = 'supabase_realtime' and tablename not in ('slot_live','notifications')));
  perform t.check('Todas las tablas de public tienen RLS', not exists (
    select 1 from pg_class c join pg_namespace n on n.oid = c.relnamespace
     where n.nspname = 'public' and c.relkind = 'r' and not c.relrowsecurity));
  perform t.check('anon no tiene EXECUTE sobre funciones salvo get_app_status', not exists (
    select 1 from pg_proc p join pg_namespace n on n.oid = p.pronamespace
     where n.nspname = 'public' and p.proname <> 'get_app_status' and has_function_privilege('anon', p.oid, 'execute')));
  perform t.check('authenticated no ejecuta funciones internas', not exists (
    select 1 from pg_proc p join pg_namespace n on n.oid = p.pronamespace
     where n.nspname = 'public' and p.proname in ('job_tick','job_expire_reservations','job_close_reservations','job_apply_blocks',
        'job_anonymize_old','job_notify_upcoming','refresh_slot_live','log_event','slot_qr_token','push_notification','audit','rate_check',
        'auth_attempt_check','auth_attempt_fail','auth_attempt_ok','compute_slot_state','verify_slot_qr_token','lot_of_slot','_arrival_check')
       and has_function_privilege('authenticated', p.oid, 'execute')));
end $$;

rollback;
