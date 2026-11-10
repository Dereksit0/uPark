-- uPark: migración 0002 — correcciones de seguridad, funciones faltantes y vistas para la app.
-- Se probó contra PostgreSQL 16 con el arnés de supabase/tests (roles anon/authenticated/service_role).
--
-- Hallazgos corregidos respecto de 0001:
--  * Las funciones internas (job_*, log_event, refresh_slot_live...) eran ejecutables por cualquier usuario
--    autenticado, porque Supabase concede EXECUTE por defecto y 0001 solo revocaba de public/anon.
--  * Un bloqueo de 7 días se volvía a aplicar de inmediato (las mismas 3 faltas seguían dentro de 30 días).
--  * Quitar un bloqueo desde admin se revertía en el siguiente trabajo horario.
--  * Faltaban: confirmación de llegada por caseta, reasignación, asignación automática, bitácora de cambios
--    manuales, preferencias de avisos, alertas «avísame», vistas con datos para la app, eliminar cuenta, etc.

-- ============ Reloj de la aplicación (permite pruebas deterministas) ============
-- En producción siempre devuelve now(). Solo una conexión directa como `postgres` (migraciones, SQL editor,
-- pruebas) puede fijar `upark.now`; los roles de la API (authenticator -> authenticated) no pueden.
create or replace function app_now() returns timestamptz
language sql stable as $$
  select case
    when session_user = 'postgres' and coalesce(current_setting('upark.now', true), '') <> ''
      then current_setting('upark.now', true)::timestamptz
    else now() end
$$;

-- Las marcas de tiempo de dominio usan el reloj de la aplicación (idéntico a now() en producción)
alter table reservations alter column created_at set default app_now();
alter table reservation_events alter column created_at set default app_now();
alter table strikes alter column created_at set default app_now();
alter table reports alter column created_at set default app_now();
alter table notifications alter column created_at set default app_now();

-- ============ Columnas nuevas ============
alter table profiles add column email text;
alter table profiles add column notif_prefs jsonb not null default
  '{"por_empezar":true,"expirada":true,"lugar":true,"universidad":true}'::jsonb;
alter table profiles add column acepto_terminos_en timestamptz;

alter table slots add column estado_manual text check (estado_manual in ('ocupado'));
alter table slots add column pos_x integer;
alter table slots add column pos_y integer;
alter table slots add column ancho integer;
alter table slots add column alto integer;

alter table slot_live add column hasta timestamptz;

alter table strikes add column bloqueo_aplicado boolean not null default false;
create unique index strikes_one_per_reservation on strikes(reservation_id, motivo) where reservation_id is not null;

alter table reports add column reservation_id uuid references reservations(id) on delete set null;
alter table reports add column detalle jsonb;

create table audit_log (
  id bigint generated always as identity primary key,
  actor uuid,
  accion text not null,
  entidad text not null,
  entidad_id text,
  slot_id uuid references slots(id) on delete set null,
  detalle jsonb,
  created_at timestamptz not null default now()
);
alter table audit_log alter column created_at set default app_now();
create index audit_log_slot_idx on audit_log(slot_id, created_at desc);
alter table audit_log enable row level security;
create policy audit_staff_read on audit_log for select to authenticated using (is_staff());

create table rate_events (
  id bigint generated always as identity primary key,
  clave text not null,
  created_at timestamptz not null default now()
);
create index rate_events_idx on rate_events(clave, created_at);
alter table rate_events enable row level security; -- sin políticas: solo funciones definer

create table auth_attempts (
  email_hash text primary key,
  fallos integer not null default 0,
  ventana_desde timestamptz,
  bloqueado_hasta timestamptz
);
alter table auth_attempts enable row level security; -- sin políticas: solo service_role (Edge Function)

-- ============ Utilidades ============
create or replace function setting_text(k text, d text) returns text
language sql stable security definer set search_path = public as $$
  select coalesce((select valor #>> '{}' from settings where clave = k), d)
$$;

create or replace function audit(p_accion text, p_entidad text, p_entidad_id text, p_slot uuid default null, p_detalle jsonb default null)
returns void language sql security definer set search_path = public as $$
  insert into audit_log (actor, accion, entidad, entidad_id, slot_id, detalle)
  values (auth.uid(), p_accion, p_entidad, p_entidad_id, p_slot, p_detalle)
$$;

create or replace function rate_check(p_clave text, p_max int, p_ventana interval) returns void
language plpgsql security definer set search_path = public as $$
begin
  if (select count(*) from rate_events where clave = p_clave and created_at > now() - p_ventana) >= p_max then
    raise exception 'demasiados_intentos';
  end if;
  insert into rate_events (clave) values (p_clave);
end $$;

-- Avisos del usuario respetando sus preferencias. Los avisos de una reserva activa no se pueden apagar.
create or replace function push_notification(p_user uuid, p_tipo text, p_titulo text, p_cuerpo text default null)
returns int language plpgsql security definer set search_path = public as $$
declare v_key text; v_prefs jsonb;
begin
  if p_user is null then return 0; end if;
  v_key := case p_tipo
    when 'por_vencer' then 'por_empezar'
    when 'expirada' then 'expirada'
    when 'cancelada' then 'expirada'
    when 'lugar' then 'lugar'
    when 'aviso' then 'universidad'
    else null end;
  if v_key is not null then
    select notif_prefs into v_prefs from profiles where id = p_user;
    if coalesce((v_prefs ->> v_key)::boolean, true) = false then return 0; end if;
  end if;
  insert into notifications (user_id, tipo, titulo, cuerpo) values (p_user, p_tipo, p_titulo, p_cuerpo);
  return 1;
end $$;

create or replace function lot_of_slot(p_slot uuid) returns lots
language sql stable security definer set search_path = public as $$
  select l.* from slots s join sections se on se.id = s.section_id join lots l on l.id = se.lot_id where s.id = p_slot
$$;

-- ============ Perfiles: correo, protección de columnas ============
create or replace function handle_new_user() returns trigger
language plpgsql security definer set search_path = public as $$
begin
  insert into profiles (id, nombre, email)
  values (new.id, coalesce(nullif(trim(new.raw_user_meta_data ->> 'nombre'), ''), 'Usuario'), lower(new.email));
  return new;
end $$;

create or replace function sync_profile_email() returns trigger
language plpgsql security definer set search_path = public as $$
begin
  update profiles set email = lower(new.email) where id = new.id;
  return null;
end $$;
create trigger on_auth_user_email_changed after update of email on auth.users
  for each row execute function sync_profile_email();

create or replace function protect_profile_columns() returns trigger
language plpgsql security definer set search_path = public as $$
begin
  if auth.uid() is not null and not is_admin() and (
       new.role is distinct from old.role
    or new.estado is distinct from old.estado
    or new.bloqueado_hasta is distinct from old.bloqueado_hasta
    or new.email is distinct from old.email) then
    raise exception 'columnas_protegidas';
  end if;
  return new;
end $$;

-- ============ Vehículos: normalización y protección ============
create or replace function normalize_vehicle() returns trigger
language plpgsql as $$
begin
  new.placas := upper(regexp_replace(coalesce(new.placas, ''), '\s+', '', 'g'));
  new.tarjeton_num := nullif(trim(new.tarjeton_num), '');
  return new;
end $$;
create trigger t_vehicles_normalize before insert or update on vehicles
  for each row execute function normalize_vehicle();

create or replace function protect_vehicle_delete() returns trigger
language plpgsql security definer set search_path = public as $$
begin
  if exists (select 1 from reservations where vehicle_id = old.id and estado in ('pendiente','activa','excedida')) then
    raise exception 'vehiculo_en_uso';
  end if;
  return old;
end $$;
create trigger t_vehicles_protect_delete before delete on vehicles
  for each row execute function protect_vehicle_delete();

-- ============ Estado en vivo (con «hasta» y bloqueo manual) ============
create or replace function compute_slot_state(p_slot uuid)
returns table (estado text, hasta timestamptz)
language plpgsql stable security definer set search_path = public as $$
declare s slots; v_now timestamptz := app_now(); v_h timestamptz;
begin
  select * into s from slots where id = p_slot;
  if not found then return; end if;
  if s.estado_base = 'mantenimiento' then
    return query select 'mantenimiento'::text, null::timestamptz; return;
  end if;
  select max(r.fin) into v_h from reservations r where r.slot_id = p_slot and r.estado in ('activa','excedida');
  if v_h is not null then return query select 'ocupado'::text, v_h; return; end if;
  if s.estado_manual = 'ocupado' then return query select 'ocupado'::text, null::timestamptz; return; end if;
  select max(r.fin) into v_h from reservations r
   where r.slot_id = p_slot and r.estado = 'pendiente'
     and v_now >= r.inicio - make_interval(mins => setting_num('llegada_anticipada_min', 15)::int)
     and v_now < r.tolerancia_hasta;
  if v_h is not null then return query select 'reservado'::text, v_h; return; end if;
  return query select 'libre'::text, null::timestamptz;
end $$;

create or replace function refresh_slot_live(p_slot uuid default null) returns void
language plpgsql security definer set search_path = public as $$
begin
  insert into slot_live (slot_id, estado, hasta, updated_at)
  select s.id, c.estado, c.hasta, app_now()
    from slots s cross join lateral compute_slot_state(s.id) c
   where p_slot is null or s.id = p_slot
  on conflict (slot_id) do update set estado = excluded.estado, hasta = excluded.hasta, updated_at = excluded.updated_at
   where slot_live.estado is distinct from excluded.estado or slot_live.hasta is distinct from excluded.hasta;
end $$;
drop function if exists compute_slot_estado(uuid);

-- Cuando un cajón libre aparece en una sección que estaba llena, avisa a quien pidió «Avísame».
create or replace function trg_slot_live_alerts() returns trigger
language plpgsql security definer set search_path = public as $$
declare v_sec uuid; v_sec_nombre text; v_lot_nombre text; v_libres int; v_n int;
begin
  if new.estado = 'libre' and old.estado is distinct from 'libre' then
    select s.section_id into v_sec from slots s where s.id = new.slot_id and s.reservable;
    if v_sec is null then return null; end if;
    select count(*) into v_libres from slot_live sl join slots s on s.id = sl.slot_id
     where s.section_id = v_sec and s.reservable and sl.estado = 'libre';
    if v_libres = 1 then
      select se.nombre, l.nombre into v_sec_nombre, v_lot_nombre from sections se join lots l on l.id = se.lot_id where se.id = v_sec;
      with subs as (
        update alerts_subscriptions set activa = false where section_id = v_sec and activa returning user_id)
      select coalesce(sum(push_notification(user_id, 'lugar', 'Hay lugar disponible',
               'Se liberó un cajón en ' || v_lot_nombre || ' · ' || v_sec_nombre || '.')), 0) into v_n from subs;
    end if;
  end if;
  return null;
end $$;
create trigger t_slot_live_alerts after update on slot_live for each row execute function trg_slot_live_alerts();

create or replace view section_counts as
  select se.id as section_id, se.lot_id, se.nombre,
         count(*) filter (where sl.estado = 'libre' and s.reservable) as libres,
         count(*) filter (where s.estado_base = 'activo') as total
  from sections se
  join slots s on s.section_id = se.id
  left join slot_live sl on sl.slot_id = s.id
  group by se.id;

-- Mapa: cajones con su estado (sin secretos)
create view slot_map as
  select s.id, s.section_id, s.codigo, s.tipo, s.estado_base, s.reservable, s.pos_x, s.pos_y, s.ancho, s.alto,
         coalesce(l.estado, 'libre') as estado, l.hasta
    from slots s left join slot_live l on l.slot_id = s.id;

-- ============ QR ============
create or replace function verify_slot_qr_token(p_slot uuid, p_token text) returns boolean
language sql stable security definer set search_path = public, extensions as $$
  select p_token is not null and length(p_token) = length(slot_qr_token(p_slot)) and p_token = slot_qr_token(p_slot)
$$;

create or replace function admin_rotate_qr(p_slot uuid) returns void
language plpgsql security definer set search_path = public as $$
begin
  if not is_admin() then raise exception 'solo_admin'; end if;
  update slots set qr_version = qr_version + 1 where id = p_slot;
  perform audit('rotar_qr', 'slot', p_slot::text, p_slot);
end $$;

-- Todos los tokens para la hoja imprimible (solo admin)
create or replace function admin_qr_sheet(p_section uuid default null)
returns table (slot_id uuid, codigo text, section_nombre text, lot_nombre text, token text)
language plpgsql stable security definer set search_path = public as $$
begin
  if not is_admin() then raise exception 'solo_admin'; end if;
  return query
    select s.id, s.codigo, se.nombre, l.nombre, slot_qr_token(s.id)
      from slots s join sections se on se.id = s.section_id join lots l on l.id = se.lot_id
     where p_section is null or s.section_id = p_section
     order by l.nombre, se.nombre, s.codigo;
end $$;

-- ============ Reservas ============
create or replace function log_event(p_res uuid, p_evento text, p_detalle jsonb default null) returns void
language sql security definer set search_path = public as $$
  insert into reservation_events (reservation_id, actor, evento, detalle) values (p_res, auth.uid(), p_evento, p_detalle)
$$;

create or replace function create_reservation(p_slot uuid, p_vehicle uuid, p_inicio timestamptz, p_minutos int)
returns reservations language plpgsql security definer set search_path = public as $$
declare
  v_uid uuid := auth.uid();
  v_now timestamptz := app_now();
  v_prof profiles; v_slot slots; v_sec sections; v_veh vehicles;
  v_inicio timestamptz; v_fin timestamptz; v_row reservations;
  tz constant text := 'America/Mexico_City';
begin
  if v_uid is null then raise exception 'no_autenticado'; end if;
  perform rate_check('reservar:' || v_uid, 20, interval '1 hour');
  select * into v_prof from profiles where id = v_uid;
  if v_prof.estado = 'bloqueado' and (v_prof.bloqueado_hasta is null or v_prof.bloqueado_hasta > v_now) then
    raise exception 'usuario_bloqueado';
  end if;
  if v_prof.tipo_acceso = 'invitado' and not setting_bool('invitado_puede_reservar', true) then
    raise exception 'invitado_sin_reservas';
  end if;
  select * into v_veh from vehicles where id = p_vehicle and user_id = v_uid;
  if not found or v_veh.tipo <> 'auto' then raise exception 'vehiculo_invalido'; end if;
  select * into v_slot from slots where id = p_slot;
  if not found or not v_slot.reservable or v_slot.estado_base <> 'activo' or v_slot.estado_manual is not null then
    raise exception 'cajon_no_disponible';
  end if;
  select * into v_sec from sections where id = v_slot.section_id;
  v_inicio := coalesce(p_inicio, v_now);
  if v_inicio < v_now - interval '1 minute' then raise exception 'inicio_pasado'; end if;
  if v_inicio < v_now then v_inicio := v_now; end if;
  if v_inicio > v_now + make_interval(hours => setting_num('anticipacion_max_h', 24)::int) then
    raise exception 'fuera_de_anticipacion';
  end if;
  if p_minutos is null or p_minutos < 15 then raise exception 'duracion_invalida'; end if;
  if v_sec.max_minutos is not null and p_minutos > v_sec.max_minutos then raise exception 'excede_maximo'; end if;
  v_fin := v_inicio + make_interval(mins => p_minutos);
  if not lot_is_open(v_sec.lot_id, v_inicio)
     or not lot_is_open(v_sec.lot_id, v_fin - interval '1 minute')
     or (v_inicio at time zone tz)::date <> ((v_fin - interval '1 minute') at time zone tz)::date then
    raise exception 'fuera_de_horario';
  end if;
  begin
    insert into reservations (user_id, vehicle_id, slot_id, inicio, fin, tolerancia_hasta, creada_por)
    values (v_uid, p_vehicle, p_slot, v_inicio, v_fin,
            v_inicio + make_interval(mins => setting_num('tolerancia_min', 15)::int), v_uid)
    returning * into v_row;
  exception
    when exclusion_violation then raise exception 'cajon_ocupado';
    when unique_violation then raise exception 'ya_tienes_reserva';
  end;
  perform log_event(v_row.id, 'creada');
  perform push_notification(v_uid, 'reserva', 'Reserva confirmada',
    'Cajón ' || v_slot.codigo || ' de ' || to_char(v_inicio at time zone tz, 'HH24:MI') || ' a ' ||
    to_char(v_fin at time zone tz, 'HH24:MI') || '.');
  return v_row;
end $$;

-- Cajones parecidos y libres para la ventana pedida (pantalla «Alguien reservó este cajón»)
create or replace function suggest_slots(p_slot uuid, p_inicio timestamptz, p_minutos int)
returns table (slot_id uuid, codigo text, descripcion text)
language plpgsql stable security definer set search_path = public as $$
declare v_ini timestamptz; v_fin timestamptz; v_sec uuid; v_cod text; v_row text; v_num int;
begin
  if auth.uid() is null then raise exception 'no_autenticado'; end if;
  v_ini := coalesce(p_inicio, app_now());
  v_fin := v_ini + make_interval(mins => greatest(coalesce(p_minutos, 60), 15));
  select s.section_id, s.codigo into v_sec, v_cod from slots s where s.id = p_slot;
  v_row := substring(v_cod from '^[A-Za-z]+');
  v_num := coalesce(substring(v_cod from '[0-9]+$')::int, 0);
  return query
    select s.id, s.codigo,
      case when substring(s.codigo from '^[A-Za-z]+') = v_row and abs(coalesce(substring(s.codigo from '[0-9]+$')::int, 0) - v_num) = 1 then 'Al lado'
           when substring(s.codigo from '^[A-Za-z]+') = v_row then 'Misma fila'
           else 'Otra fila' end
    from slots s
    where s.section_id = v_sec and s.id <> p_slot and s.reservable and s.estado_base = 'activo' and s.estado_manual is null
      and not exists (select 1 from reservations r where r.slot_id = s.id
                        and r.estado in ('pendiente','activa','excedida') and tstzrange(r.inicio, r.fin) && tstzrange(v_ini, v_fin))
      and (v_ini > app_now() + interval '15 minutes' or coalesce((select sl.estado from slot_live sl where sl.slot_id = s.id), 'libre') = 'libre')
    order by (substring(s.codigo from '^[A-Za-z]+') = v_row) desc,
             abs(coalesce(substring(s.codigo from '[0-9]+$')::int, 0) - v_num), s.codigo
    limit 3;
end $$;

-- «Asígname uno»: elige un cajón libre de la sección y reserva
create or replace function assign_slot(p_section uuid, p_vehicle uuid, p_inicio timestamptz, p_minutos int)
returns reservations language plpgsql security definer set search_path = public as $$
declare v_ini timestamptz; v_fin timestamptz; v_cand record; v_row reservations; v_tries int := 0;
begin
  if auth.uid() is null then raise exception 'no_autenticado'; end if;
  v_ini := coalesce(p_inicio, app_now());
  v_fin := v_ini + make_interval(mins => greatest(coalesce(p_minutos, 60), 15));
  for v_cand in
    select s.id from slots s
     where s.section_id = p_section and s.reservable and s.estado_base = 'activo' and s.estado_manual is null and s.tipo = 'normal'
       and not exists (select 1 from reservations r where r.slot_id = s.id
                         and r.estado in ('pendiente','activa','excedida') and tstzrange(r.inicio, r.fin) && tstzrange(v_ini, v_fin))
       and (v_ini > app_now() + interval '15 minutes' or coalesce((select sl.estado from slot_live sl where sl.slot_id = s.id), 'libre') = 'libre')
     order by s.codigo
  loop
    v_tries := v_tries + 1;
    begin
      select * into v_row from create_reservation(v_cand.id, p_vehicle, p_inicio, p_minutos);
      return v_row;
    exception when others then
      if sqlerrm <> 'cajon_ocupado' or v_tries >= 5 then raise; end if;
    end;
  end loop;
  raise exception 'sin_cajones';
end $$;

create or replace function _arrival_check(p_res reservations, p_lat float8, p_lng float8) returns float8
language plpgsql security definer set search_path = public as $$
declare v_lot lots; v_now timestamptz := app_now(); v_dist float8;
begin
  if p_res.id is null or p_res.estado <> 'pendiente' then raise exception 'reserva_invalida'; end if;
  if v_now < p_res.inicio - make_interval(mins => setting_num('llegada_anticipada_min', 15)::int) then raise exception 'muy_temprano'; end if;
  if v_now > p_res.tolerancia_hasta then raise exception 'tolerancia_vencida'; end if;
  if p_lat is null or p_lng is null then raise exception 'fuera_del_estacionamiento'; end if;
  select * into v_lot from lot_of_slot(p_res.slot_id);
  v_dist := haversine_m(p_lat, p_lng, v_lot.lat, v_lot.lng);
  if v_dist > v_lot.radio_m then raise exception 'fuera_del_estacionamiento'; end if;
  return v_dist;
end $$;

create or replace function confirm_arrival(p_reservation uuid, p_token text, p_lat float8, p_lng float8)
returns reservations language plpgsql security definer set search_path = public as $$
declare v_r reservations; v_dist float8; v_tok_slot uuid;
begin
  if auth.uid() is null then raise exception 'no_autenticado'; end if;
  perform rate_check('llegada:' || auth.uid(), 15, interval '10 minutes');
  select * into v_r from reservations where id = p_reservation and user_id = auth.uid() for update;
  if not found or v_r.estado <> 'pendiente' then raise exception 'reserva_invalida'; end if;
  -- El servidor distingue QR de otro cajón (mensaje «Ese no es tu cajón») de un QR falso.
  if not verify_slot_qr_token(v_r.slot_id, p_token) then
    begin
      v_tok_slot := split_part(coalesce(p_token, ''), '.', 1)::uuid;
    exception when others then v_tok_slot := null; end;
    if v_tok_slot is not null and v_tok_slot <> v_r.slot_id and verify_slot_qr_token(v_tok_slot, p_token) then
      raise exception 'cajon_equivocado';
    end if;
    raise exception 'qr_invalido';
  end if;
  v_dist := _arrival_check(v_r, p_lat, p_lng);
  update reservations set estado = 'activa', llegada_en = app_now() where id = v_r.id returning * into v_r;
  perform log_event(v_r.id, 'llegada_qr', jsonb_build_object('distancia_m', round(v_dist)));
  return v_r;
end $$;

create or replace function confirm_arrival_manual(p_reservation uuid, p_codigo text, p_lat float8, p_lng float8)
returns reservations language plpgsql security definer set search_path = public as $$
declare v_r reservations; v_dist float8; v_cod text;
begin
  if auth.uid() is null then raise exception 'no_autenticado'; end if;
  perform rate_check('llegada:' || auth.uid(), 15, interval '10 minutes');
  select * into v_r from reservations where id = p_reservation and user_id = auth.uid() for update;
  if not found or v_r.estado <> 'pendiente' then raise exception 'reserva_invalida'; end if;
  select codigo into v_cod from slots where id = v_r.slot_id;
  if upper(trim(coalesce(p_codigo, ''))) <> upper(v_cod) then raise exception 'cajon_equivocado'; end if;
  v_dist := _arrival_check(v_r, p_lat, p_lng);
  update reservations set estado = 'activa', llegada_en = app_now() where id = v_r.id returning * into v_r;
  perform log_event(v_r.id, 'llegada_manual', jsonb_build_object('distancia_m', round(v_dist)));
  return v_r;
end $$;

-- Caseta: el personal confirma la llegada (queda en bitácora)
create or replace function staff_confirm_arrival(p_reservation uuid, p_notas text default null)
returns reservations language plpgsql security definer set search_path = public as $$
declare v_r reservations;
begin
  if not is_staff() then raise exception 'solo_personal'; end if;
  select * into v_r from reservations where id = p_reservation for update;
  if not found or v_r.estado <> 'pendiente' then raise exception 'reserva_invalida'; end if;
  if app_now() > v_r.fin then raise exception 'tolerancia_vencida'; end if;
  update reservations set estado = 'activa', llegada_en = app_now() where id = v_r.id returning * into v_r;
  perform log_event(v_r.id, 'llegada_caseta', jsonb_build_object('notas', p_notas));
  perform audit('confirmar_llegada', 'reserva', v_r.id::text, v_r.slot_id, jsonb_build_object('notas', p_notas));
  return v_r;
end $$;

create or replace function cancel_reservation(p_reservation uuid) returns reservations
language plpgsql security definer set search_path = public as $$
declare v_r reservations;
begin
  update reservations set estado = 'cancelada'
   where id = p_reservation and user_id = auth.uid() and estado = 'pendiente' returning * into v_r;
  if not found then raise exception 'reserva_invalida'; end if;
  perform log_event(v_r.id, 'cancelada');
  return v_r;
end $$;

create or replace function checkout_reservation(p_reservation uuid) returns reservations
language plpgsql security definer set search_path = public as $$
declare v_r reservations;
begin
  update reservations set estado = 'finalizada', salida_en = app_now()
   where id = p_reservation and user_id = auth.uid() and estado in ('activa','excedida') returning * into v_r;
  if not found then raise exception 'reserva_invalida'; end if;
  perform log_event(v_r.id, 'salida');
  -- Una salida confirmada limpia un bloqueo manual de «ocupado» sobre ese cajón
  update slots set estado_manual = null where id = v_r.slot_id and estado_manual is not null;
  return v_r;
end $$;

create or replace function extend_reservation(p_reservation uuid, p_minutos int) returns reservations
language plpgsql security definer set search_path = public as $$
declare v_r reservations; v_new timestamptz; v_lot uuid; v_max int;
begin
  select * into v_r from reservations where id = p_reservation and user_id = auth.uid()
    and estado in ('activa','excedida') for update;
  if not found then raise exception 'reserva_invalida'; end if;
  if p_minutos is null or p_minutos not between 15 and 240 then raise exception 'duracion_invalida'; end if;
  v_new := greatest(v_r.fin, app_now()) + make_interval(mins => p_minutos);
  select se.lot_id, se.max_minutos into v_lot, v_max from slots s join sections se on se.id = s.section_id where s.id = v_r.slot_id;
  if v_max is not null and extract(epoch from (v_new - v_r.inicio)) / 60 > v_max then raise exception 'excede_maximo'; end if;
  if not lot_is_open(v_lot, v_new - interval '1 minute')
     or ((v_new - interval '1 minute') at time zone 'America/Mexico_City')::date <> (v_r.inicio at time zone 'America/Mexico_City')::date then
    raise exception 'fuera_de_horario';
  end if;
  begin
    update reservations set fin = v_new, estado = 'activa' where id = v_r.id returning * into v_r;
  exception when exclusion_violation then raise exception 'cajon_reservado_despues';
  end;
  perform log_event(v_r.id, 'extendida', jsonb_build_object('minutos', p_minutos));
  return v_r;
end $$;

-- ============ Reportes ============
create or replace function report_slot_issue(p_slot uuid, p_tipo report_type, p_lat float8, p_lng float8)
returns reports language plpgsql security definer set search_path = public as $$
declare v_rep reports; v_lot lots; v_dist float8;
begin
  if auth.uid() is null then raise exception 'no_autenticado'; end if;
  if (select count(*) from reports where user_id = auth.uid() and created_at > app_now() - interval '1 hour') >= 5 then
    raise exception 'demasiados_reportes';
  end if;
  select * into v_lot from lot_of_slot(p_slot);
  if v_lot.id is null then raise exception 'cajon_no_disponible'; end if;
  v_dist := case when p_lat is null or p_lng is null then null else haversine_m(p_lat, p_lng, v_lot.lat, v_lot.lng) end;
  insert into reports (user_id, slot_id, tipo, lat, lng, distancia_m, verificado)
  values (auth.uid(), p_slot, p_tipo, p_lat, p_lng, round(v_dist), coalesce(v_dist <= v_lot.radio_m, false))
  returning * into v_rep;
  return v_rep;
end $$;

-- «Mi cajón está ocupado»: reporte con GPS; si es verificable se reasigna otro cajón sin falta.
create or replace function report_and_reassign(p_reservation uuid, p_tipo report_type, p_lat float8, p_lng float8)
returns jsonb language plpgsql security definer set search_path = public as $$
declare
  v_r reservations; v_lot lots; v_dist float8; v_ok boolean; v_rep_id uuid; v_new reservations; v_cod text; v_new_cod text;
  v_now timestamptz := app_now(); v_cand uuid; v_nuevo_inicio timestamptz;
begin
  if auth.uid() is null then raise exception 'no_autenticado'; end if;
  if (select count(*) from reports where user_id = auth.uid() and created_at > app_now() - interval '1 hour') >= 5 then
    raise exception 'demasiados_reportes';
  end if;
  select * into v_r from reservations where id = p_reservation and user_id = auth.uid() and estado = 'pendiente' for update;
  if not found then raise exception 'reserva_invalida'; end if;
  select * into v_lot from lot_of_slot(v_r.slot_id);
  select codigo into v_cod from slots where id = v_r.slot_id;
  v_dist := case when p_lat is null or p_lng is null then null else haversine_m(p_lat, p_lng, v_lot.lat, v_lot.lng) end;
  v_ok := coalesce(v_dist <= v_lot.radio_m, false);
  insert into reports (user_id, slot_id, tipo, lat, lng, distancia_m, verificado, reservation_id)
  values (auth.uid(), v_r.slot_id, p_tipo, p_lat, p_lng, round(v_dist), v_ok, v_r.id)
  returning id into v_rep_id;
  if not v_ok then
    return jsonb_build_object('reporte_id', v_rep_id, 'verificado', false, 'reasignada', false, 'motivo', 'fuera_del_estacionamiento');
  end if;

  -- Libera la reserva original (sin falta) y busca otro cajón libre en la misma sección
  v_nuevo_inicio := greatest(v_r.inicio, v_now);
  select s2.id into v_cand from slots s2
   where s2.section_id = (select section_id from slots where id = v_r.slot_id)
     and s2.id <> v_r.slot_id and s2.reservable and s2.estado_base = 'activo' and s2.estado_manual is null and s2.tipo = 'normal'
     and not exists (select 1 from reservations x where x.slot_id = s2.id and x.estado in ('pendiente','activa','excedida')
                       and tstzrange(x.inicio, x.fin) && tstzrange(v_nuevo_inicio, v_r.fin))
     and coalesce((select sl.estado from slot_live sl where sl.slot_id = s2.id), 'libre') = 'libre'
   order by s2.codigo limit 1;
  if v_cand is null then
    update reports set detalle = jsonb_build_object('reasignado', false, 'motivo', 'sin_cajones') where id = v_rep_id;
    return jsonb_build_object('reporte_id', v_rep_id, 'verificado', true, 'reasignada', false, 'motivo', 'sin_cajones');
  end if;
  update reservations set estado = 'reasignada' where id = v_r.id;
  perform log_event(v_r.id, 'reasignada', jsonb_build_object('motivo', p_tipo));
  if p_tipo in ('ocupado','otro') then
    update slots set estado_manual = 'ocupado' where id = v_r.slot_id and estado_manual is null;
  end if;
  insert into reservations (user_id, vehicle_id, slot_id, inicio, fin, tolerancia_hasta, creada_por)
  values (v_r.user_id, v_r.vehicle_id, v_cand, v_nuevo_inicio, v_r.fin,
          v_now + make_interval(mins => setting_num('tolerancia_min', 15)::int), v_r.user_id)
  returning * into v_new;
  perform log_event(v_new.id, 'creada_por_reasignacion', jsonb_build_object('origen', v_r.id));
  select codigo into v_new_cod from slots where id = v_cand;
  update reports set detalle = jsonb_build_object('reasignado', true, 'cajon_nuevo', v_new_cod, 'reserva_nueva', v_new.id) where id = v_rep_id;
  perform push_notification(v_r.user_id, 'reserva', 'Te asignamos otro cajón',
    'Tu nuevo cajón es ' || v_new_cod || '. Escanea su QR al llegar.');
  return jsonb_build_object('reporte_id', v_rep_id, 'verificado', true, 'reasignada', true,
                            'reserva_id', v_new.id, 'cajon', v_new_cod);
end $$;

-- ============ Operación (personal) ============
create or replace function admin_set_slot_estado(p_slot uuid, p_accion text) returns void
language plpgsql security definer set search_path = public as $$
declare n int;
begin
  if not is_staff() then raise exception 'solo_personal'; end if;
  if p_accion in ('mantenimiento','activo') and not is_admin() then raise exception 'solo_admin'; end if;
  if p_accion = 'ocupado' then update slots set estado_manual = 'ocupado' where id = p_slot;
  elsif p_accion = 'liberar' then update slots set estado_manual = null where id = p_slot;
  elsif p_accion = 'mantenimiento' then
    update slots set estado_base = 'mantenimiento' where id = p_slot;
    -- Las reservas pendientes sobre un cajón en mantenimiento se cancelan y se avisa
    with c as (update reservations set estado = 'cancelada' where slot_id = p_slot and estado = 'pendiente' returning id, user_id)
    select coalesce(sum(push_notification(user_id, 'cancelada', 'Tu reserva se canceló',
           'El cajón entró en mantenimiento. Puedes reservar otro.')), 0) into n from c;
  elsif p_accion = 'activo' then update slots set estado_base = 'activo' where id = p_slot;
  else raise exception 'accion_invalida'; end if;
  if not found then raise exception 'cajon_no_disponible'; end if;
  perform audit('cajon_' || p_accion, 'slot', p_slot::text, p_slot);
end $$;

create or replace function admin_resolve_report(p_report uuid, p_accion text, p_notas text default null) returns void
language plpgsql security definer set search_path = public as $$
declare v_rep reports;
begin
  if not is_staff() then raise exception 'solo_personal'; end if;
  select * into v_rep from reports where id = p_report for update;
  if not found then raise exception 'reporte_invalido'; end if;
  if p_accion = 'marcar_ocupado' then
    update slots set estado_manual = 'ocupado' where id = v_rep.slot_id;
    update reports set estado = 'resuelto', resuelto_por = auth.uid(), notas = p_notas where id = p_report;
  elsif p_accion = 'cerrar' then
    update reports set estado = 'resuelto', resuelto_por = auth.uid(), notas = p_notas where id = p_report;
  elsif p_accion = 'falso' then
    update reports set estado = 'falso', resuelto_por = auth.uid(), notas = p_notas where id = p_report;
  else raise exception 'accion_invalida'; end if;
  perform audit('reporte_' || p_accion, 'reporte', p_report::text, v_rep.slot_id, jsonb_build_object('notas', p_notas));
end $$;

create or replace function admin_block_user(p_user uuid, p_dias int, p_motivo text default null) returns void
language plpgsql security definer set search_path = public as $$
declare v_hasta timestamptz;
begin
  if not is_admin() then raise exception 'solo_admin'; end if;
  if p_user = auth.uid() then raise exception 'accion_invalida'; end if;
  v_hasta := app_now() + make_interval(days => greatest(coalesce(p_dias, 7), 1));
  update profiles set estado = 'bloqueado', bloqueado_hasta = v_hasta where id = p_user and role = 'user';
  if not found then raise exception 'usuario_invalido'; end if;
  perform push_notification(p_user, 'reserva', 'Reservas pausadas', 'Tus reservas están pausadas por seguridad hasta el ' ||
          to_char(v_hasta at time zone 'America/Mexico_City', 'DD/MM/YYYY') || '.');
  perform audit('bloquear_usuario', 'usuario', p_user::text, null, jsonb_build_object('dias', p_dias, 'motivo', p_motivo));
end $$;

create or replace function admin_unblock_user(p_user uuid) returns void
language plpgsql security definer set search_path = public as $$
begin
  if not is_admin() then raise exception 'solo_admin'; end if;
  update profiles set estado = 'activo', bloqueado_hasta = null where id = p_user;
  update strikes set bloqueo_aplicado = true where user_id = p_user and not bloqueo_aplicado;
  perform audit('desbloquear_usuario', 'usuario', p_user::text);
end $$;

create or replace function admin_set_role(p_user uuid, p_role text) returns void
language plpgsql security definer set search_path = public as $$
begin
  if not is_admin() then raise exception 'solo_admin'; end if;
  if p_role not in ('user','guardia','admin') then raise exception 'accion_invalida'; end if;
  if p_user = auth.uid() then raise exception 'accion_invalida'; end if;
  update profiles set role = p_role where id = p_user;
  perform audit('cambiar_rol', 'usuario', p_user::text, null, jsonb_build_object('role', p_role));
end $$;

create or replace function admin_update_setting(p_clave text, p_valor jsonb) returns void
language plpgsql security definer set search_path = public as $$
declare v_num numeric;
begin
  if not is_admin() then raise exception 'solo_admin'; end if;
  if p_clave in ('tolerancia_min','max_vehiculos','faltas_para_bloqueo','ventana_faltas_dias','dias_bloqueo','gracia_min',
                 'anticipacion_max_h','retencion_meses','llegada_anticipada_min') then
    v_num := (p_valor #>> '{}')::numeric;
    if v_num is null or v_num < 0 or v_num > 1000 or (p_clave <> 'gracia_min' and v_num < 1) then raise exception 'valor_invalido'; end if;
  elsif p_clave = 'invitado_puede_reservar' or p_clave = 'modo_mantenimiento' then
    perform (p_valor #>> '{}')::boolean;
  elsif p_clave in ('telefono_seguridad','texto_privacidad','texto_terminos','app_version_minima') then
    if jsonb_typeof(p_valor) <> 'string' then raise exception 'valor_invalido'; end if;
  else raise exception 'clave_invalida'; end if;
  insert into settings (clave, valor, updated_at) values (p_clave, p_valor, now())
  on conflict (clave) do update set valor = excluded.valor, updated_at = now();
  perform audit('configuracion', 'setting', p_clave, null, jsonb_build_object('valor', p_valor));
end $$;

create or replace function admin_update_section(p_section uuid, p_nombre text, p_max_minutos int) returns void
language plpgsql security definer set search_path = public as $$
begin
  if not is_admin() then raise exception 'solo_admin'; end if;
  update sections set nombre = coalesce(nullif(trim(p_nombre), ''), nombre), max_minutos = p_max_minutos where id = p_section;
  perform audit('editar_seccion', 'seccion', p_section::text, null, jsonb_build_object('nombre', p_nombre, 'max_minutos', p_max_minutos));
end $$;

create or replace function admin_update_lot_geo(p_lot uuid, p_lat float8, p_lng float8, p_radio int) returns void
language plpgsql security definer set search_path = public as $$
begin
  if not is_admin() then raise exception 'solo_admin'; end if;
  update lots set lat = p_lat, lng = p_lng, radio_m = p_radio where id = p_lot;
  perform audit('editar_geocerca', 'estacionamiento', p_lot::text, null, jsonb_build_object('lat', p_lat, 'lng', p_lng, 'radio_m', p_radio));
end $$;

create or replace function admin_set_reservable_pct(p_section uuid, p_pct int) returns int
language plpgsql security definer set search_path = public as $$
declare v_total int; v_target int; n int;
begin
  if not is_admin() then raise exception 'solo_admin'; end if;
  if p_pct not between 0 and 100 then raise exception 'valor_invalido'; end if;
  select count(*) into v_total from slots where section_id = p_section and tipo = 'normal';
  v_target := ceil(v_total * p_pct / 100.0);
  update slots s set reservable = r.rn <= v_target
    from (select id, row_number() over (order by codigo) rn from slots where section_id = p_section and tipo = 'normal') r
   where s.id = r.id;
  get diagnostics n = row_count;
  perform audit('cajones_reservables', 'seccion', p_section::text, null, jsonb_build_object('pct', p_pct, 'reservables', v_target));
  return v_target;
end $$;

-- ============ Panel: resumen ============
create or replace function admin_summary() returns jsonb
language plpgsql stable security definer set search_path = public as $$
declare v_res jsonb; v_now timestamptz := app_now(); v_day date := (app_now() at time zone 'America/Mexico_City')::date;
begin
  if not is_staff() then raise exception 'solo_personal'; end if;
  select jsonb_build_object(
    'lots', coalesce((select jsonb_agg(jsonb_build_object('lot', l.nombre, 'libres', x.libres, 'total', x.total, 'secciones', x.secs) order by l.nombre)
        from lots l join lateral (
          select sum(c.libres)::int libres, sum(c.total)::int total,
                 jsonb_agg(jsonb_build_object('nombre', c.nombre, 'libres', c.libres, 'total', c.total) order by c.nombre) secs
          from section_counts c where c.lot_id = l.id) x on true), '[]'::jsonb),
    'pendientes', (select count(*) from reservations where estado = 'pendiente'),
    'activas', (select count(*) from reservations where estado in ('activa','excedida')),
    'excedidas', (select count(*) from reservations where estado = 'excedida'),
    'reportes_abiertos', (select count(*) from reports where estado = 'abierto'),
    'ocupacion_hora', coalesce((
      select jsonb_agg(jsonb_build_object('hora', h, 'n', (
        select count(distinct r.slot_id) from reservations r
         where r.estado in ('pendiente','activa','excedida','finalizada')
           and tstzrange(r.inicio, r.fin) && tstzrange(((v_day + make_interval(hours => h)) at time zone 'America/Mexico_City'),
                                                       ((v_day + make_interval(hours => h + 1)) at time zone 'America/Mexico_City'))))
        order by h) from generate_series(5, 22) h), '[]'::jsonb)
  ) into v_res;
  return v_res;
end $$;

-- ============ Vistas para la app ============
create view reservations_detail as
  select r.id, r.user_id, r.vehicle_id, r.slot_id, r.inicio, r.fin, r.tolerancia_hasta, r.estado, r.llegada_en, r.salida_en, r.created_at,
         s.codigo as slot_codigo, s.tipo as slot_tipo, se.id as section_id, se.nombre as section_nombre,
         l.id as lot_id, l.nombre as lot_nombre,
         v.placas, v.tipo as vehiculo_tipo, v.tarjeton_num,
         p.nombre as usuario_nombre, p.tipo_acceso, p.email as usuario_email
    from reservations r
    join slots s on s.id = r.slot_id
    join sections se on se.id = s.section_id
    join lots l on l.id = se.lot_id
    left join vehicles v on v.id = r.vehicle_id
    left join profiles p on p.id = r.user_id
   where r.user_id = auth.uid() or is_staff();

create view reports_detail as
  select rp.id, rp.user_id, rp.slot_id, rp.tipo, rp.lat, rp.lng, rp.distancia_m, rp.verificado, rp.estado, rp.notas, rp.detalle,
         rp.reservation_id, rp.created_at, s.codigo as slot_codigo, se.nombre as section_nombre, l.nombre as lot_nombre,
         p.nombre as usuario_nombre,
         exists (select 1 from reservations x where x.slot_id = rp.slot_id and x.estado in ('activa','excedida')) as hay_reserva_activa
    from reports rp
    join slots s on s.id = rp.slot_id
    join sections se on se.id = s.section_id
    join lots l on l.id = se.lot_id
    left join profiles p on p.id = rp.user_id
   where is_staff();

create view users_admin as
  select p.id, p.nombre, p.email, p.tipo_acceso, p.role, p.estado, p.bloqueado_hasta, p.created_at,
         (select count(*) from strikes st where st.user_id = p.id and st.vence_en > app_now())::int as faltas
    from profiles p
   where is_admin();

create view slot_events as
  select e.created_at, r.slot_id, e.evento as accion, 'reserva'::text as origen, e.detalle
    from reservation_events e join reservations r on r.id = e.reservation_id
   where is_staff()
  union all
  select a.created_at, a.slot_id, a.accion, 'bitacora'::text, a.detalle from audit_log a where a.slot_id is not null and is_staff();

create view public_settings as
  select clave, valor from settings where clave in (
    'tolerancia_min','gracia_min','anticipacion_max_h','max_vehiculos','faltas_para_bloqueo','ventana_faltas_dias',
    'dias_bloqueo','llegada_anticipada_min','invitado_puede_reservar','telefono_seguridad','texto_privacidad','texto_terminos');

-- Estado de la plataforma (accesible sin sesión): mantenimiento y versión mínima de la app
create or replace function get_app_status() returns jsonb
language sql stable security definer set search_path = public as $$
  select jsonb_build_object(
    'mantenimiento', setting_bool('modo_mantenimiento', false),
    'version_minima', setting_text('app_version_minima', '0.0.0'))
$$;

-- ============ Cuenta ============
create or replace function delete_my_account() returns void
language plpgsql security definer set search_path = public, auth as $$
declare v_uid uuid := auth.uid(); v_amr jsonb; v_ts bigint;
begin
  if v_uid is null then raise exception 'no_autenticado'; end if;
  -- Exige haber iniciado sesión con contraseña en los últimos 5 minutos
  v_amr := coalesce(nullif(current_setting('request.jwt.claims', true), '')::jsonb -> 'amr', '[]'::jsonb);
  select max((e ->> 'timestamp')::bigint) into v_ts from jsonb_array_elements(v_amr) e where e ->> 'method' = 'password';
  if v_ts is null or v_ts < extract(epoch from now()) - 300 then raise exception 'reautenticacion_requerida'; end if;
  update reservations set estado = 'cancelada' where user_id = v_uid and estado = 'pendiente';
  update reservations set estado = 'finalizada', salida_en = now() where user_id = v_uid and estado in ('activa','excedida');
  delete from auth.users where id = v_uid; -- cascada: perfil, vehículos, avisos, faltas; reservas quedan anónimas
end $$;

-- ============ Trabajos programados (reemplazan a los de 0001) ============
drop function if exists job_apply_blocks();
create or replace function job_apply_blocks() returns int
language plpgsql security definer set search_path = public as $$
declare n int := 0; v_now timestamptz := app_now(); r record;
begin
  for r in
    select p.id from profiles p
     where p.estado = 'activo' and p.role = 'user'
       and (select count(*) from strikes s where s.user_id = p.id and s.vence_en > v_now and not s.bloqueo_aplicado)
           >= setting_num('faltas_para_bloqueo', 3)
  loop
    update profiles set estado = 'bloqueado', bloqueado_hasta = v_now + make_interval(days => setting_num('dias_bloqueo', 7)::int)
     where id = r.id;
    -- Las faltas que originaron este bloqueo no cuentan otra vez cuando termine
    update strikes set bloqueo_aplicado = true where user_id = r.id and not bloqueo_aplicado;
    perform push_notification(r.id, 'reserva', 'Reservas pausadas',
      'Tuviste varias reservas que expiraron. Podrás reservar de nuevo en ' || setting_num('dias_bloqueo', 7)::int || ' días.');
    n := n + 1;
  end loop;
  update profiles set estado = 'activo', bloqueado_hasta = null
   where estado = 'bloqueado' and bloqueado_hasta is not null and bloqueado_hasta <= v_now;
  return n;
end $$;

create or replace function job_expire_reservations() returns int
language plpgsql security definer set search_path = public as $$
declare n int := 0; v_now timestamptz := app_now(); r record;
begin
  for r in
    with e as (
      update reservations set estado = 'expirada'
       where estado = 'pendiente' and tolerancia_hasta < v_now returning id, user_id, slot_id)
    select * from e
  loop
    insert into reservation_events (reservation_id, actor, evento) values (r.id, null, 'expirada');
    if r.user_id is not null then
      insert into strikes (user_id, reservation_id, motivo, vence_en)
      values (r.user_id, r.id, 'reserva_expirada', v_now + make_interval(days => setting_num('ventana_faltas_dias', 30)::int))
      on conflict do nothing;
      perform push_notification(r.user_id, 'expirada', 'Tu reserva expiró', 'No confirmaste tu llegada a tiempo. Liberamos el cajón.');
    end if;
    n := n + 1;
  end loop;
  perform job_apply_blocks();
  return n;
end $$;

create or replace function job_close_reservations() returns int
language plpgsql security definer set search_path = public as $$
declare n int := 0; v_now timestamptz := app_now(); xr record;
begin
  for xr in
    with x as (
      update reservations set estado = 'excedida'
       where estado = 'activa' and fin + make_interval(mins => setting_num('gracia_min', 10)::int) < v_now
       returning id, user_id)
    select * from x
  loop
    insert into reservation_events (reservation_id, actor, evento) values (xr.id, null, 'excedida');
    perform push_notification(xr.user_id, 'excedida', 'Pasó tu hora', 'Extiende tu reserva o libera el cajón.');
    n := n + 1;
  end loop;
  -- Fuera de horario se cierra todo lo que siga abierto
  update reservations r set estado = 'finalizada', salida_en = coalesce(r.salida_en, v_now)
    from slots s join sections se on se.id = s.section_id
   where r.slot_id = s.id and r.estado in ('activa','excedida') and not lot_is_open(se.lot_id, v_now);
  update reservations r set estado = 'cancelada'
    from slots s join sections se on se.id = s.section_id
   where r.slot_id = s.id and r.estado = 'pendiente' and r.inicio < v_now and not lot_is_open(se.lot_id, v_now)
     and r.tolerancia_hasta < v_now;
  return n;
end $$;

-- Aviso 15 min antes de que venza la tolerancia (una sola vez por reserva)
create or replace function job_notify_upcoming() returns int
language plpgsql security definer set search_path = public as $$
declare n int := 0; v_now timestamptz := app_now(); r record;
begin
  for r in
    select rs.id, rs.user_id, s.codigo, rs.tolerancia_hasta from reservations rs join slots s on s.id = rs.slot_id
     where rs.estado = 'pendiente' and rs.user_id is not null
       and v_now >= rs.tolerancia_hasta - interval '15 minutes' and v_now < rs.tolerancia_hasta
       and rs.inicio > rs.created_at + interval '5 minutes' -- las reservas «ahora» ya tienen su aviso de confirmación
       and not exists (select 1 from reservation_events e where e.reservation_id = rs.id and e.evento = 'aviso_por_vencer')
  loop
    insert into reservation_events (reservation_id, actor, evento) values (r.id, null, 'aviso_por_vencer');
    perform push_notification(r.user_id, 'por_vencer', 'Tu llegada está por vencer',
      'Tu reserva ' || r.codigo || ' vence a las ' || to_char(r.tolerancia_hasta at time zone 'America/Mexico_City', 'HH24:MI') ||
      '. Escanea el QR del cajón al llegar.');
    n := n + 1;
  end loop;
  return n;
end $$;

create or replace function job_anonymize_old() returns void
language plpgsql security definer set search_path = public as $$
begin
  update reservations set user_id = null, vehicle_id = null
   where created_at < now() - make_interval(months => setting_num('retencion_meses', 12)::int)
     and (user_id is not null or vehicle_id is not null);
  delete from rate_events where created_at < now() - interval '1 day';
  delete from auth_attempts where coalesce(bloqueado_hasta, ventana_desde) < now() - interval '1 day';
  delete from notifications where created_at < now() - interval '90 days';
end $$;

-- Un solo punto de entrada por minuto (pg_cron o Edge Function `tick`)
create or replace function job_tick() returns void
language plpgsql security definer set search_path = public as $$
begin
  perform job_notify_upcoming();
  perform job_expire_reservations();
  perform job_close_reservations();
  perform refresh_slot_live();
end $$;

-- ============ Bloqueo de inicio de sesión (lo usa la Edge Function `auth-login`, rol service_role) ============
create or replace function auth_attempt_check(p_hash text) returns timestamptz
language sql security definer set search_path = public as $$
  select bloqueado_hasta from auth_attempts where email_hash = p_hash and bloqueado_hasta > now()
$$;

create or replace function auth_attempt_fail(p_hash text) returns timestamptz
language plpgsql security definer set search_path = public as $$
declare v auth_attempts;
begin
  insert into auth_attempts (email_hash, fallos, ventana_desde) values (p_hash, 1, now())
  on conflict (email_hash) do update set
    fallos = case when auth_attempts.ventana_desde < now() - interval '15 minutes' then 1 else auth_attempts.fallos + 1 end,
    ventana_desde = case when auth_attempts.ventana_desde < now() - interval '15 minutes' then now() else auth_attempts.ventana_desde end
  returning * into v;
  if v.fallos >= 5 then
    update auth_attempts set bloqueado_hasta = now() + interval '15 minutes', fallos = 0 where email_hash = p_hash returning bloqueado_hasta into v.bloqueado_hasta;
    return v.bloqueado_hasta;
  end if;
  return null;
end $$;

create or replace function auth_attempt_ok(p_hash text) returns void
language sql security definer set search_path = public as $$
  delete from auth_attempts where email_hash = p_hash
$$;

-- ============ Permisos (principio de mínimo privilegio) ============
-- 1) Nada es ejecutable por defecto; 2) se concede solo lo que la app necesita.
alter default privileges in schema public revoke execute on functions from public, anon, authenticated;
alter default privileges in schema public revoke all on tables from anon;
revoke execute on all functions in schema public from public, anon, authenticated;
revoke all on all tables in schema public from anon;

-- Funciones que usan las políticas RLS y la propia app
grant execute on function is_staff(), is_admin(), setting_num(text, numeric), setting_bool(text, boolean), setting_text(text, text),
  lot_is_open(uuid, timestamptz), haversine_m(float8, float8, float8, float8), app_now() to authenticated;
-- RPC de usuario
grant execute on function create_reservation(uuid, uuid, timestamptz, int), assign_slot(uuid, uuid, timestamptz, int),
  suggest_slots(uuid, timestamptz, int), confirm_arrival(uuid, text, float8, float8),
  confirm_arrival_manual(uuid, text, float8, float8), cancel_reservation(uuid), checkout_reservation(uuid),
  extend_reservation(uuid, int), report_slot_issue(uuid, report_type, float8, float8),
  report_and_reassign(uuid, report_type, float8, float8), delete_my_account() to authenticated;
-- RPC de personal / admin (cada una valida el rol dentro)
grant execute on function staff_confirm_arrival(uuid, text), admin_set_slot_estado(uuid, text), admin_resolve_report(uuid, text, text),
  admin_block_user(uuid, int, text), admin_unblock_user(uuid), admin_set_role(uuid, text), admin_update_setting(text, jsonb),
  admin_update_section(uuid, text, int), admin_update_lot_geo(uuid, float8, float8, int), admin_set_reservable_pct(uuid, int),
  admin_summary(), admin_rotate_qr(uuid), admin_qr_sheet(uuid), admin_slot_qr_token(uuid) to authenticated;
-- Sin sesión: solo el estado de la plataforma
grant execute on function get_app_status() to anon, authenticated;
-- Edge Functions / cron (service_role)
grant execute on all functions in schema public to service_role;

-- Tablas: escritura solo a través de funciones; el cliente solo lee o actualiza columnas concretas
revoke insert, update, delete on reservations, reservation_events, strikes, slot_live, audit_log, reports, notifications from authenticated;
grant update (leida_en) on notifications to authenticated;
revoke update on profiles from authenticated;
grant update (nombre, tipo_acceso, notif_prefs, acepto_terminos_en) on profiles to authenticated;
revoke insert, delete on profiles from authenticated;
revoke all on settings from authenticated;
grant select on settings to authenticated; -- RLS: solo admin lee la tabla completa
revoke all on rate_events, auth_attempts from authenticated;
grant select on reservations_detail, reports_detail, users_admin, slot_events, public_settings, slot_map, slots_public, section_counts to authenticated;

-- Las escrituras de catálogo y configuración solo por funciones admin (las políticas *_admin permiten leer a admin)
drop policy profiles_update_admin on profiles;
drop policy settings_admin on settings;
create policy settings_admin_read on settings for select to authenticated using (is_admin());
-- Catálogo: admin puede insertar/editar cajones desde SQL/futuro editor; por ahora solo lectura vía vistas
revoke insert, update, delete on lots, sections, schedules, closed_dates, announcements from authenticated;
grant insert, update, delete on announcements, closed_dates, schedules to authenticated; -- RLS: solo admin

-- ============ Realtime ============
alter table slot_live replica identity full;
alter table announcements alter column creado_por set default auth.uid();

-- ============ Valores por defecto adicionales ============
insert into settings (clave, valor) values
  ('llegada_anticipada_min', '15'),
  ('telefono_seguridad', '""'),
  ('texto_privacidad', '""'),
  ('texto_terminos', '""'),
  ('modo_mantenimiento', 'false'),
  ('app_version_minima', '"0.0.0"')
on conflict do nothing;
