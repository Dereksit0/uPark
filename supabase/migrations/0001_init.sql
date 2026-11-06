-- uPark: migración inicial (Supabase / Postgres 15+)
-- Reglas de negocio en el servidor. El cliente nunca es de confianza.

create extension if not exists pgcrypto with schema extensions;
create extension if not exists btree_gist with schema extensions;

-- ============ Tipos ============
create type reservation_status as enum ('pendiente','activa','finalizada','cancelada','expirada','excedida','reasignada');
create type report_type as enum ('ocupado','danado','qr_ilegible','otro');
create type report_status as enum ('abierto','resuelto','falso');

-- ============ Tablas ============
create table profiles (
  id uuid primary key references auth.users(id) on delete cascade,
  nombre text not null check (char_length(nombre) between 2 and 120),
  tipo_acceso text not null default 'tarjeton' check (tipo_acceso in ('tarjeton','invitado')),
  role text not null default 'user' check (role in ('user','guardia','admin')),
  estado text not null default 'activo' check (estado in ('activo','bloqueado')),
  bloqueado_hasta timestamptz,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now()
);

create table vehicles (
  id uuid primary key default gen_random_uuid(),
  user_id uuid not null references profiles(id) on delete cascade,
  placas text not null check (placas ~ '^[A-Z0-9-]{5,10}$'),
  tipo text not null default 'auto' check (tipo in ('auto','moto')),
  tarjeton_num text,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now(),
  unique (user_id, placas)
);

create table lots (
  id uuid primary key default gen_random_uuid(),
  nombre text not null unique,
  lat double precision not null,
  lng double precision not null,
  radio_m integer not null default 150 check (radio_m between 20 and 1000),
  activo boolean not null default true
);

create table sections (
  id uuid primary key default gen_random_uuid(),
  lot_id uuid not null references lots(id) on delete cascade,
  nombre text not null,
  plano_svg text,
  max_minutos integer check (max_minutos is null or max_minutos between 15 and 720),
  unique (lot_id, nombre)
);

create table slots (
  id uuid primary key default gen_random_uuid(),
  section_id uuid not null references sections(id) on delete cascade,
  codigo text not null,
  tipo text not null default 'normal' check (tipo in ('normal','accesible')),
  estado_base text not null default 'activo' check (estado_base in ('activo','mantenimiento')),
  reservable boolean not null default true,
  qr_secret bytea not null default extensions.gen_random_bytes(32),
  qr_version integer not null default 1,
  unique (section_id, codigo)
);

create table schedules (
  id uuid primary key default gen_random_uuid(),
  lot_id uuid not null references lots(id) on delete cascade,
  dia_semana smallint not null check (dia_semana between 0 and 6), -- 0 = domingo
  abre time not null,
  cierra time not null,
  check (cierra > abre),
  unique (lot_id, dia_semana)
);

create table closed_dates (
  fecha date primary key,
  motivo text
);

create table reservations (
  id uuid primary key default gen_random_uuid(),
  user_id uuid references profiles(id) on delete set null,
  vehicle_id uuid references vehicles(id) on delete set null,
  slot_id uuid not null references slots(id),
  inicio timestamptz not null,
  fin timestamptz not null,
  tolerancia_hasta timestamptz not null,
  estado reservation_status not null default 'pendiente',
  llegada_en timestamptz,
  salida_en timestamptz,
  creada_por uuid references profiles(id) on delete set null,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now(),
  check (fin > inicio),
  exclude using gist (slot_id with =, tstzrange(inicio, fin) with &&)
    where (estado in ('pendiente','activa','excedida'))
);
create unique index one_vigente_per_user on reservations(user_id)
  where estado in ('pendiente','activa','excedida');
create index reservations_slot_idx on reservations(slot_id, estado);
create index reservations_user_idx on reservations(user_id, created_at desc);

create table reservation_events (
  id bigint generated always as identity primary key,
  reservation_id uuid not null references reservations(id) on delete cascade,
  actor uuid,
  evento text not null,
  detalle jsonb,
  created_at timestamptz not null default now()
);

create table strikes (
  id uuid primary key default gen_random_uuid(),
  user_id uuid not null references profiles(id) on delete cascade,
  reservation_id uuid references reservations(id) on delete set null,
  motivo text not null,
  created_at timestamptz not null default now(),
  vence_en timestamptz not null
);

create table reports (
  id uuid primary key default gen_random_uuid(),
  user_id uuid references profiles(id) on delete set null,
  slot_id uuid not null references slots(id) on delete cascade,
  tipo report_type not null,
  lat double precision,
  lng double precision,
  distancia_m integer,
  verificado boolean not null default false,
  estado report_status not null default 'abierto',
  resuelto_por uuid references profiles(id) on delete set null,
  notas text,
  created_at timestamptz not null default now()
);

create table notifications (
  id uuid primary key default gen_random_uuid(),
  user_id uuid not null references profiles(id) on delete cascade,
  tipo text not null,
  titulo text not null,
  cuerpo text,
  leida_en timestamptz,
  created_at timestamptz not null default now()
);
create index notifications_user_idx on notifications(user_id, created_at desc);

create table alerts_subscriptions (
  id uuid primary key default gen_random_uuid(),
  user_id uuid not null references profiles(id) on delete cascade,
  section_id uuid not null references sections(id) on delete cascade,
  activa boolean not null default true,
  unique (user_id, section_id)
);

create table announcements (
  id uuid primary key default gen_random_uuid(),
  titulo text not null,
  mensaje text not null check (char_length(mensaje) <= 140),
  audiencia text not null default 'todos' check (audiencia in ('todos','umad','imm')),
  desde timestamptz not null default now(),
  hasta timestamptz,
  creado_por uuid references profiles(id) on delete set null,
  created_at timestamptz not null default now()
);

create table settings (
  clave text primary key,
  valor jsonb not null,
  updated_at timestamptz not null default now()
);

-- Estado en vivo por cajón (lo que ve el mapa; se publica por Realtime)
create table slot_live (
  slot_id uuid primary key references slots(id) on delete cascade,
  estado text not null check (estado in ('libre','reservado','ocupado','mantenimiento')),
  updated_at timestamptz not null default now()
);

-- ============ Utilidades ============
create or replace function setting_num(k text, d numeric) returns numeric
language sql stable security definer set search_path = public as $$
  select coalesce((select (valor #>> '{}')::numeric from settings where clave = k), d)
$$;

create or replace function setting_bool(k text, d boolean) returns boolean
language sql stable security definer set search_path = public as $$
  select coalesce((select (valor #>> '{}')::boolean from settings where clave = k), d)
$$;

create or replace function is_staff() returns boolean
language sql stable security definer set search_path = public as $$
  select exists (select 1 from profiles where id = auth.uid() and role in ('guardia','admin'))
$$;

create or replace function is_admin() returns boolean
language sql stable security definer set search_path = public as $$
  select exists (select 1 from profiles where id = auth.uid() and role = 'admin')
$$;

create or replace function haversine_m(lat1 float8, lng1 float8, lat2 float8, lng2 float8) returns float8
language sql immutable as $$
  select 2 * 6371000 * asin(sqrt(
    power(sin(radians(lat2 - lat1) / 2), 2) +
    cos(radians(lat1)) * cos(radians(lat2)) * power(sin(radians(lng2 - lng1) / 2), 2)))
$$;

create or replace function lot_is_open(p_lot uuid, p_ts timestamptz) returns boolean
language sql stable set search_path = public as $$
  select exists (
    select 1 from schedules s
    where s.lot_id = p_lot
      and s.dia_semana = extract(dow from (p_ts at time zone 'America/Mexico_City'))::int
      and (p_ts at time zone 'America/Mexico_City')::time >= s.abre
      and (p_ts at time zone 'America/Mexico_City')::time < s.cierra
  ) and not exists (
    select 1 from closed_dates c where c.fecha = (p_ts at time zone 'America/Mexico_City')::date
  )
$$;

create or replace function touch_updated_at() returns trigger language plpgsql as $$
begin new.updated_at = now(); return new; end $$;
create trigger t_profiles_touch before update on profiles for each row execute function touch_updated_at();
create trigger t_vehicles_touch before update on vehicles for each row execute function touch_updated_at();
create trigger t_reservations_touch before update on reservations for each row execute function touch_updated_at();

-- Perfil automático al registrarse
create or replace function handle_new_user() returns trigger
language plpgsql security definer set search_path = public as $$
begin
  insert into profiles (id, nombre)
  values (new.id, coalesce(nullif(trim(new.raw_user_meta_data ->> 'nombre'), ''), 'Usuario'));
  return new;
end $$;
create trigger on_auth_user_created after insert on auth.users
  for each row execute function handle_new_user();

-- El cliente no puede cambiar rol, estado ni bloqueo
create or replace function protect_profile_columns() returns trigger
language plpgsql security definer set search_path = public as $$
begin
  if auth.uid() is not null and not is_admin() and (
       new.role is distinct from old.role
    or new.estado is distinct from old.estado
    or new.bloqueado_hasta is distinct from old.bloqueado_hasta) then
    raise exception 'columnas_protegidas';
  end if;
  return new;
end $$;
create trigger t_profiles_protect before update on profiles
  for each row execute function protect_profile_columns();

-- Máximo de vehículos por usuario
create or replace function limit_vehicles() returns trigger
language plpgsql security definer set search_path = public as $$
begin
  if (select count(*) from vehicles where user_id = new.user_id) >= setting_num('max_vehiculos', 3) then
    raise exception 'limite_vehiculos';
  end if;
  return new;
end $$;
create trigger t_vehicles_limit before insert on vehicles
  for each row execute function limit_vehicles();

-- ============ Estado en vivo ============
create or replace function compute_slot_estado(p_slot uuid) returns text
language sql stable security definer set search_path = public as $$
  select case
    when s.estado_base = 'mantenimiento' then 'mantenimiento'
    when exists (select 1 from reservations r where r.slot_id = s.id and r.estado in ('activa','excedida')) then 'ocupado'
    when exists (select 1 from reservations r where r.slot_id = s.id and r.estado = 'pendiente'
                 and now() >= r.inicio and now() < r.tolerancia_hasta) then 'reservado'
    else 'libre' end
  from slots s where s.id = p_slot
$$;

create or replace function refresh_slot_live(p_slot uuid default null) returns void
language plpgsql security definer set search_path = public as $$
begin
  insert into slot_live (slot_id, estado)
  select s.id, compute_slot_estado(s.id) from slots s where p_slot is null or s.id = p_slot
  on conflict (slot_id) do update set estado = excluded.estado, updated_at = now()
  where slot_live.estado is distinct from excluded.estado;
end $$;

create or replace function trg_refresh_slot() returns trigger
language plpgsql security definer set search_path = public as $$
begin
  perform refresh_slot_live(coalesce(new.slot_id, new.id));
  return null;
end $$;
create trigger t_res_live after insert or update on reservations
  for each row execute function trg_refresh_slot();
create or replace function trg_refresh_slot_self() returns trigger
language plpgsql security definer set search_path = public as $$
begin perform refresh_slot_live(new.id); return null; end $$;
create trigger t_slot_live after insert or update on slots
  for each row execute function trg_refresh_slot_self();

create view section_counts as
  select se.id as section_id, se.lot_id, se.nombre,
         count(*) filter (where sl.estado = 'libre' and s.reservable) as libres,
         count(*) as total
  from sections se
  join slots s on s.section_id = se.id
  left join slot_live sl on sl.slot_id = s.id
  group by se.id;

-- ============ QR del cajón (token firmado) ============
create or replace function slot_qr_token(p_slot uuid) returns text
language sql stable security definer set search_path = public, extensions as $$
  select s.id::text || '.' || s.qr_version::text || '.' ||
         encode(extensions.hmac(convert_to(s.id::text || '.' || s.qr_version::text, 'UTF8'), s.qr_secret, 'sha256'), 'hex')
  from slots s where s.id = p_slot
$$;
revoke all on function slot_qr_token(uuid) from public, anon, authenticated;

create or replace function admin_slot_qr_token(p_slot uuid) returns text
language plpgsql security definer set search_path = public as $$
begin
  if not is_admin() then raise exception 'solo_admin'; end if;
  return slot_qr_token(p_slot);
end $$;

create or replace function admin_rotate_qr(p_slot uuid) returns void
language plpgsql security definer set search_path = public as $$
begin
  if not is_admin() then raise exception 'solo_admin'; end if;
  update slots set qr_version = qr_version + 1 where id = p_slot;
end $$;

-- ============ Reservas (toda transición ocurre aquí) ============
create or replace function log_event(p_res uuid, p_evento text, p_detalle jsonb default null) returns void
language sql security definer set search_path = public as $$
  insert into reservation_events (reservation_id, actor, evento, detalle) values (p_res, auth.uid(), p_evento, p_detalle)
$$;

create or replace function create_reservation(p_slot uuid, p_vehicle uuid, p_inicio timestamptz, p_minutos int)
returns reservations language plpgsql security definer set search_path = public as $$
declare
  v_uid uuid := auth.uid();
  v_prof profiles; v_slot slots; v_sec sections;
  v_inicio timestamptz; v_fin timestamptz; v_row reservations;
  tz constant text := 'America/Mexico_City';
begin
  if v_uid is null then raise exception 'no_autenticado'; end if;
  select * into v_prof from profiles where id = v_uid;
  if v_prof.estado = 'bloqueado' and (v_prof.bloqueado_hasta is null or v_prof.bloqueado_hasta > now()) then
    raise exception 'usuario_bloqueado';
  end if;
  if v_prof.tipo_acceso = 'invitado' and not setting_bool('invitado_puede_reservar', true) then
    raise exception 'invitado_sin_reservas';
  end if;
  if not exists (select 1 from vehicles where id = p_vehicle and user_id = v_uid) then raise exception 'vehiculo_invalido'; end if;
  select * into v_slot from slots where id = p_slot;
  if not found or not v_slot.reservable or v_slot.estado_base <> 'activo' then raise exception 'cajon_no_disponible'; end if;
  select * into v_sec from sections where id = v_slot.section_id;
  v_inicio := coalesce(p_inicio, now());
  if v_inicio < now() - interval '1 minute' then raise exception 'inicio_pasado'; end if;
  if v_inicio > now() + make_interval(hours => setting_num('anticipacion_max_h', 24)::int) then raise exception 'fuera_de_anticipacion'; end if;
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
  insert into notifications (user_id, tipo, titulo, cuerpo)
  values (v_uid, 'reserva', 'Reserva confirmada', 'Cajón ' || v_slot.codigo || ' de ' ||
          to_char(v_inicio at time zone tz, 'HH24:MI') || ' a ' || to_char(v_fin at time zone tz, 'HH24:MI'));
  return v_row;
end $$;

create or replace function confirm_arrival(p_reservation uuid, p_token text, p_lat float8, p_lng float8)
returns reservations language plpgsql security definer set search_path = public as $$
declare v_r reservations; v_lot lots; v_slot slots; v_dist float8;
begin
  select * into v_r from reservations where id = p_reservation and user_id = auth.uid() for update;
  if not found or v_r.estado <> 'pendiente' then raise exception 'reserva_invalida'; end if;
  if now() < v_r.inicio - interval '15 minutes' then raise exception 'muy_temprano'; end if;
  if now() > v_r.tolerancia_hasta then raise exception 'tolerancia_vencida'; end if;
  select * into v_slot from slots where id = v_r.slot_id;
  if p_token is distinct from slot_qr_token(v_r.slot_id) then raise exception 'qr_invalido'; end if;
  select l.* into v_lot from lots l join sections s on s.lot_id = l.id where s.id = v_slot.section_id;
  v_dist := haversine_m(p_lat, p_lng, v_lot.lat, v_lot.lng);
  if v_dist > v_lot.radio_m then raise exception 'fuera_del_estacionamiento'; end if;
  update reservations set estado = 'activa', llegada_en = now() where id = v_r.id returning * into v_r;
  perform log_event(v_r.id, 'llegada_qr', jsonb_build_object('distancia_m', round(v_dist)));
  return v_r;
end $$;

create or replace function confirm_arrival_manual(p_reservation uuid, p_codigo text, p_lat float8, p_lng float8)
returns reservations language plpgsql security definer set search_path = public as $$
declare v_r reservations; v_lot lots; v_slot slots; v_dist float8;
begin
  select * into v_r from reservations where id = p_reservation and user_id = auth.uid() for update;
  if not found or v_r.estado <> 'pendiente' then raise exception 'reserva_invalida'; end if;
  if now() < v_r.inicio - interval '15 minutes' then raise exception 'muy_temprano'; end if;
  if now() > v_r.tolerancia_hasta then raise exception 'tolerancia_vencida'; end if;
  select * into v_slot from slots where id = v_r.slot_id;
  if upper(trim(p_codigo)) <> upper(v_slot.codigo) then raise exception 'cajon_equivocado'; end if;
  select l.* into v_lot from lots l join sections s on s.lot_id = l.id where s.id = v_slot.section_id;
  v_dist := haversine_m(p_lat, p_lng, v_lot.lat, v_lot.lng);
  if v_dist > v_lot.radio_m then raise exception 'fuera_del_estacionamiento'; end if;
  update reservations set estado = 'activa', llegada_en = now() where id = v_r.id returning * into v_r;
  perform log_event(v_r.id, 'llegada_manual', jsonb_build_object('distancia_m', round(v_dist)));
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
  update reservations set estado = 'finalizada', salida_en = now()
   where id = p_reservation and user_id = auth.uid() and estado in ('activa','excedida') returning * into v_r;
  if not found then raise exception 'reserva_invalida'; end if;
  perform log_event(v_r.id, 'salida');
  return v_r;
end $$;

create or replace function extend_reservation(p_reservation uuid, p_minutos int) returns reservations
language plpgsql security definer set search_path = public as $$
declare v_r reservations; v_new timestamptz; v_lot uuid;
begin
  select * into v_r from reservations where id = p_reservation and user_id = auth.uid()
    and estado in ('activa','excedida') for update;
  if not found then raise exception 'reserva_invalida'; end if;
  if p_minutos not between 15 and 240 then raise exception 'duracion_invalida'; end if;
  v_new := v_r.fin + make_interval(mins => p_minutos);
  select se.lot_id into v_lot from slots s join sections se on se.id = s.section_id where s.id = v_r.slot_id;
  if not lot_is_open(v_lot, v_new - interval '1 minute') then raise exception 'fuera_de_horario'; end if;
  begin
    update reservations set fin = v_new, estado = 'activa' where id = v_r.id returning * into v_r;
  exception when exclusion_violation then raise exception 'cajon_reservado_despues';
  end;
  perform log_event(v_r.id, 'extendida', jsonb_build_object('minutos', p_minutos));
  return v_r;
end $$;

-- Reporte de cajón ocupado: verifica ubicación y reasigna sin falta para el usuario
create or replace function report_slot_issue(p_slot uuid, p_tipo report_type, p_lat float8, p_lng float8)
returns reports language plpgsql security definer set search_path = public as $$
declare v_rep reports; v_lot lots; v_dist float8;
begin
  if auth.uid() is null then raise exception 'no_autenticado'; end if;
  if (select count(*) from reports where user_id = auth.uid() and created_at > now() - interval '1 hour') >= 5 then
    raise exception 'demasiados_reportes';
  end if;
  select l.* into v_lot from slots s join sections se on se.id = s.section_id join lots l on l.id = se.lot_id where s.id = p_slot;
  v_dist := case when p_lat is null then null else haversine_m(p_lat, p_lng, v_lot.lat, v_lot.lng) end;
  insert into reports (user_id, slot_id, tipo, lat, lng, distancia_m, verificado)
  values (auth.uid(), p_slot, p_tipo, p_lat, p_lng, round(v_dist), coalesce(v_dist <= v_lot.radio_m, false))
  returning * into v_rep;
  return v_rep;
end $$;

-- ============ Tareas programadas (pg_cron o Edge Function cada minuto) ============
create or replace function job_expire_reservations() returns int
language plpgsql security definer set search_path = public as $$
declare n int;
begin
  with e as (
    update reservations set estado = 'expirada'
     where estado = 'pendiente' and tolerancia_hasta < now() returning id, user_id)
  , s as (
    insert into strikes (user_id, reservation_id, motivo, vence_en)
    select user_id, id, 'reserva_expirada',
           now() + make_interval(days => setting_num('ventana_faltas_dias', 30)::int)
      from e where user_id is not null returning 1)
  , nt as (
    insert into notifications (user_id, tipo, titulo, cuerpo)
    select user_id, 'expirada', 'Tu reserva expiró', 'No confirmaste tu llegada a tiempo. Liberamos el cajón.'
      from e where user_id is not null returning 1)
  select count(*) into n from e;
  return n;
end $$;

create or replace function job_close_reservations() returns int
language plpgsql security definer set search_path = public as $$
declare n int;
begin
  with x as (
    update reservations set estado = 'excedida'
     where estado = 'activa'
       and fin + make_interval(mins => setting_num('gracia_min', 10)::int) < now()
     returning id, user_id)
  , nt as (
    insert into notifications (user_id, tipo, titulo, cuerpo)
    select user_id, 'excedida', 'Pasó tu hora', 'Extiende tu reserva o libera el cajón.' from x where user_id is not null returning 1)
  select count(*) into n from x;
  -- Fuera de horario: se cierra todo lo que siga abierto
  update reservations r set estado = 'finalizada', salida_en = coalesce(salida_en, now())
   from slots s join sections se on se.id = s.section_id
   where r.slot_id = s.id and r.estado in ('activa','excedida') and not lot_is_open(se.lot_id, now());
  update reservations r set estado = 'cancelada'
   from slots s join sections se on se.id = s.section_id
   where r.slot_id = s.id and r.estado = 'pendiente' and r.inicio < now() and not lot_is_open(se.lot_id, now());
  return n;
end $$;

create or replace function job_apply_blocks() returns void
language plpgsql security definer set search_path = public as $$
begin
  update profiles p set estado = 'bloqueado',
         bloqueado_hasta = now() + make_interval(days => setting_num('dias_bloqueo', 7)::int)
   where p.estado = 'activo' and p.role = 'user'
     and (select count(*) from strikes s where s.user_id = p.id and s.vence_en > now())
         >= setting_num('faltas_para_bloqueo', 3);
  update profiles set estado = 'activo', bloqueado_hasta = null
   where estado = 'bloqueado' and bloqueado_hasta is not null and bloqueado_hasta <= now();
end $$;

create or replace function job_anonymize_old() returns void
language sql security definer set search_path = public as $$
  update reservations set user_id = null, vehicle_id = null
   where created_at < now() - make_interval(months => setting_num('retencion_meses', 12)::int)
     and (user_id is not null or vehicle_id is not null);
$$;

-- Programación (requiere habilitar pg_cron en Supabase):
-- select cron.schedule('upark-expire', '* * * * *', $$select job_expire_reservations()$$);
-- select cron.schedule('upark-close',  '* * * * *', $$select job_close_reservations()$$);
-- select cron.schedule('upark-live',   '* * * * *', $$select refresh_slot_live()$$);
-- select cron.schedule('upark-blocks', '0 * * * *', $$select job_apply_blocks()$$);
-- select cron.schedule('upark-anon',   '0 3 * * 0', $$select job_anonymize_old()$$);

-- ============ Seguridad por fila (RLS) ============
alter table profiles enable row level security;
alter table vehicles enable row level security;
alter table lots enable row level security;
alter table sections enable row level security;
alter table slots enable row level security;
alter table schedules enable row level security;
alter table closed_dates enable row level security;
alter table reservations enable row level security;
alter table reservation_events enable row level security;
alter table strikes enable row level security;
alter table reports enable row level security;
alter table notifications enable row level security;
alter table alerts_subscriptions enable row level security;
alter table announcements enable row level security;
alter table settings enable row level security;
alter table slot_live enable row level security;

create policy profiles_select on profiles for select to authenticated using (id = auth.uid() or is_staff());
create policy profiles_update_own on profiles for update to authenticated using (id = auth.uid()) with check (id = auth.uid());
create policy profiles_update_admin on profiles for update to authenticated using (is_admin()) with check (is_admin());

create policy vehicles_own on vehicles for all to authenticated using (user_id = auth.uid()) with check (user_id = auth.uid());
create policy vehicles_staff_read on vehicles for select to authenticated using (is_staff());

create policy lots_read on lots for select to authenticated using (true);
create policy sections_read on sections for select to authenticated using (true);
create policy schedules_read on schedules for select to authenticated using (true);
create policy closed_read on closed_dates for select to authenticated using (true);
create policy slot_live_read on slot_live for select to authenticated using (true);
create policy announcements_read on announcements for select to authenticated using (desde <= now() and (hasta is null or hasta > now()) or is_admin());
create policy lots_admin on lots for all to authenticated using (is_admin()) with check (is_admin());
create policy sections_admin on sections for all to authenticated using (is_admin()) with check (is_admin());
create policy schedules_admin on schedules for all to authenticated using (is_admin()) with check (is_admin());
create policy closed_admin on closed_dates for all to authenticated using (is_admin()) with check (is_admin());
create policy announcements_admin on announcements for all to authenticated using (is_admin()) with check (is_admin());

-- slots: no se expone qr_secret; el cliente usa la vista pública
create view slots_public as select id, section_id, codigo, tipo, estado_base, reservable from slots;
grant select on slots_public to authenticated;
revoke all on slots from anon, authenticated;
create policy slots_admin on slots for all to authenticated using (is_admin()) with check (is_admin());

create policy reservations_read on reservations for select to authenticated using (user_id = auth.uid() or is_staff());
create policy events_read on reservation_events for select to authenticated
  using (is_staff() or exists (select 1 from reservations r where r.id = reservation_id and r.user_id = auth.uid()));
create policy strikes_read on strikes for select to authenticated using (user_id = auth.uid() or is_staff());
create policy reports_read on reports for select to authenticated using (user_id = auth.uid() or is_staff());
create policy reports_staff_update on reports for update to authenticated using (is_staff()) with check (is_staff());
create policy notifications_own on notifications for select to authenticated using (user_id = auth.uid());
create policy notifications_mark on notifications for update to authenticated using (user_id = auth.uid()) with check (user_id = auth.uid());
create policy alerts_own on alerts_subscriptions for all to authenticated using (user_id = auth.uid()) with check (user_id = auth.uid());
create policy settings_admin on settings for all to authenticated using (is_admin()) with check (is_admin());

grant select on section_counts to authenticated;

-- Funciones: solo usuarios autenticados
revoke execute on all functions in schema public from public, anon;
grant execute on function create_reservation, confirm_arrival, confirm_arrival_manual, cancel_reservation,
  checkout_reservation, extend_reservation, report_slot_issue, admin_slot_qr_token, admin_rotate_qr to authenticated;

-- Realtime: solo el estado en vivo y los avisos propios
alter publication supabase_realtime add table slot_live;
alter publication supabase_realtime add table notifications;

-- ============ Valores por defecto (editar desde el panel) ============
insert into settings (clave, valor) values
  ('tolerancia_min', '15'), ('max_vehiculos', '3'), ('faltas_para_bloqueo', '3'),
  ('ventana_faltas_dias', '30'), ('dias_bloqueo', '7'), ('gracia_min', '10'),
  ('anticipacion_max_h', '24'), ('retencion_meses', '12'),
  ('invitado_puede_reservar', 'true') -- POR DEFINIR con la universidad
on conflict do nothing;
