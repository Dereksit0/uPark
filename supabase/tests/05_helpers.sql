-- Ayudantes de prueba (no forman parte de las migraciones).
create schema if not exists t;
grant usage on schema t to public;

create or replace function t.as_user(u uuid) returns void language plpgsql as $$
begin
  perform set_config('request.jwt.claim.sub', u::text, true);
  perform set_config('request.jwt.claims', json_build_object('sub', u, 'role', 'authenticated')::text, true);
  execute 'set local role authenticated';
end $$;

create or replace function t.as_user_amr(u uuid, p_ts bigint) returns void language plpgsql as $$
begin
  perform set_config('request.jwt.claim.sub', u::text, true);
  perform set_config('request.jwt.claims', json_build_object('sub', u, 'role', 'authenticated',
         'amr', json_build_array(json_build_object('method', 'password', 'timestamp', p_ts)))::text, true);
  execute 'set local role authenticated';
end $$;

create or replace function t.as_anon() returns void language plpgsql as $$
begin
  perform set_config('request.jwt.claim.sub', '', true);
  perform set_config('request.jwt.claims', '', true);
  execute 'set local role anon';
end $$;

create or replace function t.as_service() returns void language plpgsql as $$
begin
  perform set_config('request.jwt.claim.sub', '', true);
  execute 'set local role service_role';
end $$;

create or replace function t.back() returns void language plpgsql as $$
begin
  execute 'reset role';
  perform set_config('request.jwt.claim.sub', '', true);
  perform set_config('request.jwt.claims', '', true);
end $$;

create or replace function t.now_at(p text) returns void language plpgsql as $$
begin perform set_config('upark.now', p, true); end $$;

create or replace function t.err(p_sql text) returns text language plpgsql as $$
begin
  execute p_sql;
  return 'OK';
exception when others then
  return sqlerrm;
end $$;

create or replace function t.expect(p_label text, p_sql text, p_msg text) returns void language plpgsql as $$
declare r text;
begin
  r := t.err(p_sql);
  if r is distinct from p_msg then
    raise exception 'FALLO % : se esperaba [%] y se obtuvo [%]  (sql: %)', p_label, p_msg, r, p_sql;
  end if;
  raise notice 'ok - %', p_label;
end $$;

create or replace function t.check(p_label text, p_cond boolean) returns void language plpgsql as $$
begin
  if p_cond is not true then raise exception 'FALLO %', p_label; end if;
  raise notice 'ok - %', p_label;
end $$;

create or replace function t.eq(p_label text, p_got anyelement, p_want anyelement) returns void language plpgsql as $$
begin
  if p_got is distinct from p_want then
    raise exception 'FALLO % : se esperaba [%] y se obtuvo [%]', p_label, p_want, p_got;
  end if;
  raise notice 'ok - %', p_label;
end $$;

create or replace function t.slot(p_lot text, p_sec text, p_cod text) returns uuid language sql stable security definer as $$
  select s.id from slots s join sections se on se.id = s.section_id join lots l on l.id = se.lot_id
   where l.nombre = p_lot and se.nombre = p_sec and s.codigo = p_cod
$$;

create or replace function t.mkuser(p_id uuid, p_email text, p_nombre text, p_role text default 'user') returns void language plpgsql as $$
begin
  insert into auth.users (id, email, raw_user_meta_data) values (p_id, p_email, jsonb_build_object('nombre', p_nombre));
  update profiles set role = p_role where id = p_id;
  if p_role = 'user' then
    insert into vehicles (user_id, placas, tipo) values (p_id, 'abc-' || substr(p_id::text, 1, 3), 'auto');
  end if;
end $$;

create or replace function t.veh(p_user uuid) returns uuid language sql stable security definer as $$
  select id from vehicles where user_id = p_user order by created_at limit 1
$$;

-- Ejecuta una sentencia dentro de una subtransacción que siempre se revierte; devuelve 'OK' o el mensaje de error.
create or replace function t.dry(p_sql text) returns text language plpgsql as $$
begin
  execute p_sql;
  raise exception 'T_DRY_OK';
exception when others then
  if sqlerrm = 'T_DRY_OK' then return 'OK'; end if;
  return sqlerrm;
end $$;

create or replace function t.expect_dry(p_label text, p_sql text, p_msg text) returns void language plpgsql as $$
declare r text;
begin
  r := t.dry(p_sql);
  if r is distinct from p_msg then
    raise exception 'FALLO % : se esperaba [%] y se obtuvo [%]', p_label, p_msg, r;
  end if;
  raise notice 'ok - %', p_label;
end $$;
