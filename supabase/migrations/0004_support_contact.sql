-- uPark 0004: correo de soporte configurable (pantalla Ayuda) y su exposición pública.
insert into settings (clave, valor) values ('correo_soporte', '""') on conflict do nothing;

create or replace view public_settings as
  select clave, valor from settings where clave in (
    'tolerancia_min','gracia_min','anticipacion_max_h','max_vehiculos','faltas_para_bloqueo','ventana_faltas_dias',
    'dias_bloqueo','llegada_anticipada_min','invitado_puede_reservar','telefono_seguridad','texto_privacidad','texto_terminos',
    'correo_soporte');
grant select on public_settings to authenticated;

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
  elsif p_clave in ('telefono_seguridad','texto_privacidad','texto_terminos','app_version_minima','correo_soporte') then
    if jsonb_typeof(p_valor) <> 'string' then raise exception 'valor_invalido'; end if;
    if length(p_valor #>> '{}') > 20000 then raise exception 'valor_invalido'; end if;
  else raise exception 'clave_invalida'; end if;
  insert into settings (clave, valor, updated_at) values (p_clave, p_valor, now())
  on conflict (clave) do update set valor = excluded.valor, updated_at = now();
  perform audit('configuracion', 'setting', p_clave, null, jsonb_build_object('valor', p_valor));
end $$;
revoke execute on function admin_update_setting(text, jsonb) from public, anon;
grant execute on function admin_update_setting(text, jsonb) to authenticated;
