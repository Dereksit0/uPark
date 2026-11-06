-- Pruebas de reglas de reserva: traslape, una reserva vigente, horarios, QR, GPS, faltas, bloqueos.
-- Cada archivo corre en una transacción que se revierte al final.
\set ON_ERROR_STOP on
begin;

select t.mkuser('11111111-1111-1111-1111-111111111111', 'u1@test.mx', 'Usuaria Uno');
select t.mkuser('22222222-2222-2222-2222-222222222222', 'u2@test.mx', 'Usuario Dos');
select t.mkuser('33333333-3333-3333-3333-333333333333', 'u3@test.mx', 'Usuaria Tres');
select t.mkuser('44444444-4444-4444-4444-444444444444', 'guardia@test.mx', 'Guardia', 'guardia');
select t.mkuser('55555555-5555-5555-5555-555555555555', 'admin@test.mx', 'Admin', 'admin');
select t.mkuser('66666666-6666-6666-6666-666666666666', 'u4@test.mx', 'Usuario Cuatro');
select t.mkuser('77777777-7777-7777-7777-777777777777', 'u5@test.mx', 'Usuaria Cinco');
select t.mkuser('88888888-8888-8888-8888-888888888888', 'u6@test.mx', 'Usuario Seis');
-- Geocerca de prueba (el seed deja 0,0 como marcador)
update lots set lat = 19.0000, lng = -98.2000, radio_m = 150;
-- Lunes 9 nov 2026, 10:00 hora de CDMX
select t.now_at('2026-11-09 10:00:00-06');
select set_config('t.s1', t.slot('UMAD', 'Sección 1', 'A-01')::text, true);
select set_config('t.s2', t.slot('UMAD', 'Sección 1', 'A-02')::text, true);
select set_config('t.s3', t.slot('UMAD', 'Sección 1', 'A-03')::text, true);

-- ============ Validaciones de horario, anticipación y duración ============
do $$
declare u1 uuid := '11111111-1111-1111-1111-111111111111'; s1 uuid := current_setting('t.s1')::uuid; v uuid := t.veh(u1);
        u2 uuid := '22222222-2222-2222-2222-222222222222'; v2 uuid := t.veh(u2); vm uuid;
begin
  perform t.as_user(u1);
  perform t.expect_dry('duración mínima', format('select create_reservation(%L,%L,null,10)', s1, v), 'duracion_invalida');
  perform t.expect_dry('anticipación máxima 24 h', format('select create_reservation(%L,%L,%L,60)', s1, v, '2026-11-10 11:00:00-06'::timestamptz), 'fuera_de_anticipacion');
  perform t.expect_dry('inicio en el pasado', format('select create_reservation(%L,%L,%L,60)', s1, v, '2026-11-09 08:00:00-06'::timestamptz), 'inicio_pasado');
  perform t.expect_dry('vehículo de otra persona', format('select create_reservation(%L,%L,null,60)', s1, v2), 'vehiculo_invalido');
  perform t.expect_dry('lunes 10:00 por 60 min es válido', format('select create_reservation(%L,%L,null,60)', s1, v), 'OK');
  perform t.back();

  -- moto no se reserva
  insert into vehicles (user_id, placas, tipo) values (u1, 'moto-12', 'moto');
  select id into vm from vehicles where user_id = u1 and placas = 'MOTO-12';
  perform t.check('placas se normalizan a mayúsculas sin espacios', vm is not null);
  perform t.as_user(u1);
  perform t.expect_dry('las motos no se reservan', format('select create_reservation(%L,%L,null,60)', s1, vm), 'vehiculo_invalido');
  perform t.back();
  delete from vehicles where id = vm;

  -- Fuera de horario
  perform t.now_at('2026-11-09 21:30:00-06');
  perform t.as_user(u1);
  perform t.expect_dry('lunes 21:30 por 60 min cruza el cierre (22:00)', format('select create_reservation(%L,%L,null,60)', s1, v), 'fuera_de_horario');
  perform t.expect_dry('lunes 21:30 por 30 min cabe', format('select create_reservation(%L,%L,null,30)', s1, v), 'OK');
  perform t.back();
  perform t.now_at('2026-11-09 04:30:00-06');
  perform t.as_user(u1);
  perform t.expect_dry('lunes 04:30 aún cerrado', format('select create_reservation(%L,%L,null,30)', s1, v), 'fuera_de_horario');
  perform t.back();
  perform t.now_at('2026-11-08 12:00:00-06');
  perform t.as_user(u1);
  perform t.expect_dry('domingo cerrado', format('select create_reservation(%L,%L,null,30)', s1, v), 'fuera_de_horario');
  perform t.back();
  perform t.now_at('2026-11-07 15:30:00-06');
  perform t.as_user(u1);
  perform t.expect_dry('sábado cierra 16:00 (15:30 por 60 min)', format('select create_reservation(%L,%L,null,60)', s1, v), 'fuera_de_horario');
  perform t.expect_dry('sábado 15:30 por 30 min cabe', format('select create_reservation(%L,%L,null,30)', s1, v), 'OK');
  perform t.back();
  perform t.now_at('2026-11-09 10:00:00-06');
  insert into closed_dates (fecha, motivo) values ('2026-11-09', 'prueba festivo');
  perform t.as_user(u1);
  perform t.expect_dry('día festivo cerrado', format('select create_reservation(%L,%L,null,30)', s1, v), 'fuera_de_horario');
  perform t.back();
  delete from closed_dates where fecha = '2026-11-09';

  -- Máximo por visita configurable por sección
  update sections set max_minutos = 120 where id = (select section_id from slots where id = s1);
  perform t.as_user(u1);
  perform t.expect_dry('excede el máximo por sección', format('select create_reservation(%L,%L,null,180)', s1, v), 'excede_maximo');
  perform t.expect_dry('dentro del máximo por sección', format('select create_reservation(%L,%L,null,120)', s1, v), 'OK');
  perform t.back();
  update sections set max_minutos = null;

  -- Cajón no reservable / invitado sin permiso
  update slots set reservable = false where id = s1;
  perform t.as_user(u1);
  perform t.expect_dry('cajón no reservable', format('select create_reservation(%L,%L,null,60)', s1, v), 'cajon_no_disponible');
  perform t.back();
  update slots set reservable = true where id = s1;
  update profiles set tipo_acceso = 'invitado' where id = u1;
  update settings set valor = 'false' where clave = 'invitado_puede_reservar';
  perform t.as_user(u1);
  perform t.expect_dry('invitado sin permiso de reservar', format('select create_reservation(%L,%L,null,60)', s1, v), 'invitado_sin_reservas');
  perform t.back();
  update settings set valor = 'true' where clave = 'invitado_puede_reservar';
  perform t.as_user(u1);
  perform t.expect_dry('invitado con permiso puede reservar', format('select create_reservation(%L,%L,null,60)', s1, v), 'OK');
  perform t.back();
  update profiles set tipo_acceso = 'tarjeton' where id = u1;
end $$;

-- ============ Reserva, traslape y una reserva vigente ============
do $$
declare u1 uuid := '11111111-1111-1111-1111-111111111111'; u2 uuid := '22222222-2222-2222-2222-222222222222';
        s1 uuid := current_setting('t.s1')::uuid; s2 uuid := current_setting('t.s2')::uuid; r reservations;
begin
  perform t.as_user(u1);
  select * into r from create_reservation(s1, t.veh(u1), null, 60);
  perform t.back();
  perform set_config('t.r1', r.id::text, true);
  perform t.eq('estado inicial pendiente', r.estado::text, 'pendiente');
  perform t.eq('tolerancia = inicio + 15 min', r.tolerancia_hasta, r.inicio + interval '15 minutes');
  perform t.eq('fin = inicio + 60 min', r.fin, r.inicio + interval '60 minutes');
  perform t.eq('aviso de reserva confirmada', (select count(*) from notifications where user_id = u1 and tipo = 'reserva')::int, 1);
  perform t.eq('evento «creada» en bitácora', (select count(*) from reservation_events where reservation_id = r.id and evento = 'creada')::int, 1);
  perform t.eq('el mapa marca el cajón como reservado', (select estado from slot_live where slot_id = s1), 'reservado');

  perform t.as_user(u2);
  perform t.expect('traslape en el mismo cajón', format('select create_reservation(%L,%L,%L,60)', s1, t.veh(u2), '2026-11-09 10:30:00-06'::timestamptz), 'cajon_ocupado');
  perform t.expect_dry('mismo cajón justo después (11:00) sí se puede', format('select create_reservation(%L,%L,%L,60)', s1, t.veh(u2), '2026-11-09 11:00:00-06'::timestamptz), 'OK');
  perform t.back();
  perform t.as_user(u1);
  perform t.expect('una sola reserva vigente por usuario', format('select create_reservation(%L,%L,null,60)', s2, t.veh(u1)), 'ya_tienes_reserva');
  perform t.back();
end $$;

-- ============ Llegada: QR, GPS, manual ============
do $$
declare u1 uuid := '11111111-1111-1111-1111-111111111111'; u2 uuid := '22222222-2222-2222-2222-222222222222';
        u3 uuid := '33333333-3333-3333-3333-333333333333';
        s1 uuid := current_setting('t.s1')::uuid; s2 uuid := current_setting('t.s2')::uuid; r1 uuid := current_setting('t.r1')::uuid;
        tok1 text := slot_qr_token(current_setting('t.s1')::uuid); tok2 text := slot_qr_token(current_setting('t.s2')::uuid);
        r reservations; r3 reservations; tokbad text;
begin
  -- u3 programa a las 11:00 (muy temprano a las 10:00)
  perform t.as_user(u3);
  select * into r3 from create_reservation(s2, t.veh(u3), '2026-11-09 11:00:00-06'::timestamptz, 60);
  perform t.expect('muy temprano para confirmar llegada', format('select confirm_arrival(%L,%L,19.0,-98.2)', r3.id, tok2), 'muy_temprano');
  perform t.back();

  perform t.as_user(u1);
  perform t.expect('QR falso', format('select confirm_arrival(%L,%L,19.0,-98.2)', r1, 'basura'), 'qr_invalido');
  perform t.expect('QR con firma alterada', format('select confirm_arrival(%L,%L,19.0,-98.2)', r1, split_part(tok1, '.', 1) || '.1.' || repeat('0', 64)), 'qr_invalido');
  perform t.expect('QR de otro cajón', format('select confirm_arrival(%L,%L,19.0,-98.2)', r1, tok2), 'cajon_equivocado');
  perform t.expect('GPS lejos del estacionamiento', format('select confirm_arrival(%L,%L,19.5,-98.2)', r1, tok1), 'fuera_del_estacionamiento');
  perform t.expect('sin GPS no se confirma', format('select confirm_arrival(%L,%L,null,null)', r1, tok1), 'fuera_del_estacionamiento');
  perform t.expect('entrada manual con código equivocado', format('select confirm_arrival_manual(%L,%L,19.0,-98.2)', r1, 'B-99'), 'cajon_equivocado');
  perform t.expect('entrada manual también exige GPS', format('select confirm_arrival_manual(%L,%L,19.5,-98.2)', r1, 'A-01'), 'fuera_del_estacionamiento');
  perform t.back();

  perform t.as_user(u2);
  perform t.expect('otra persona no puede confirmar mi llegada', format('select confirm_arrival(%L,%L,19.0,-98.2)', r1, tok1), 'reserva_invalida');
  perform t.back();

  perform t.as_user(u1);
  select * into r from confirm_arrival(r1, tok1, 19.0001, -98.2001);
  perform t.back();
  perform t.eq('llegada con QR y GPS -> activa', r.estado::text, 'activa');
  perform t.check('llegada registrada', r.llegada_en is not null);
  perform t.eq('bitácora llegada_qr', (select count(*) from reservation_events where reservation_id = r1 and evento = 'llegada_qr')::int, 1);
  perform t.eq('el mapa marca ocupado', (select estado from slot_live where slot_id = s1), 'ocupado');
  perform t.as_user(u1);
  perform t.expect('no se confirma dos veces', format('select confirm_arrival(%L,%L,19.0,-98.2)', r1, tok1), 'reserva_invalida');
  perform t.back();

  -- tolerancia vencida (u3: inicio 11:00, tolerancia 11:15)
  perform t.now_at('2026-11-09 11:20:00-06');
  perform t.as_user(u3);
  perform t.expect('tolerancia vencida', format('select confirm_arrival(%L,%L,19.0,-98.2)', r3.id, tok2), 'tolerancia_vencida');
  perform t.back();
  perform t.now_at('2026-11-09 10:00:00-06');
end $$;

-- ============ Extender, excedida, salida ============
do $$
declare u1 uuid := '11111111-1111-1111-1111-111111111111'; u2 uuid := '22222222-2222-2222-2222-222222222222';
        s1 uuid := current_setting('t.s1')::uuid; r1 uuid := current_setting('t.r1')::uuid; r reservations; n int;
begin
  perform t.as_user(u1);
  select * into r from extend_reservation(r1, 30);
  perform t.back();
  perform t.eq('extender 30 min mueve el fin a 11:30', r.fin, '2026-11-09 11:30:00-06'::timestamptz);
  perform t.as_user(u1);
  perform t.expect('duración de extensión inválida', format('select extend_reservation(%L, 5)', r1), 'duracion_invalida');
  perform t.back();

  -- u2 reserva el mismo cajón a las 11:45; u1 ya no puede extender más
  perform t.as_user(u2);
  perform t.check('u2 reserva el cajón después', (select id from create_reservation(s1, t.veh(u2), '2026-11-09 11:45:00-06'::timestamptz, 60)) is not null);
  perform t.back();
  perform t.as_user(u1);
  perform t.expect('no se puede extender si alguien reservó después', format('select extend_reservation(%L, 30)', r1), 'cajon_reservado_despues');
  perform t.back();

  -- Pasó la hora + gracia -> excedida y aviso
  perform t.now_at('2026-11-09 11:41:00-06');
  select job_close_reservations() into n;
  perform t.eq('un trabajo marca excedida', n, 1);
  perform t.eq('estado excedida', (select estado::text from reservations where id = r1), 'excedida');
  perform t.eq('aviso de excedida', (select count(*) from notifications where user_id = u1 and tipo = 'excedida')::int, 1);
  perform t.eq('el cajón sigue ocupado', (select estado from slot_live where slot_id = s1), 'ocupado');
  perform t.as_user(u1);
  perform t.expect('excedida no puede extender con reserva posterior', format('select extend_reservation(%L, 15)', r1), 'cajon_reservado_despues');
  select * into r from checkout_reservation(r1);
  perform t.back();
  perform t.eq('salida desde excedida -> finalizada', r.estado::text, 'finalizada');
  perform t.check('salida registrada', r.salida_en is not null);
  perform t.eq('tras la salida el cajón pasa a la siguiente reserva (11:45, dentro de la ventana de 15 min)', (select estado from slot_live where slot_id = s1), 'reservado');
  perform t.as_user(u1);
  perform t.expect('no se puede salir dos veces', format('select checkout_reservation(%L)', r1), 'reserva_invalida');
  perform t.back();
  perform t.now_at('2026-11-09 10:00:00-06');
end $$;

-- ============ Llegada manual y cancelar ============
do $$
declare u1 uuid := '11111111-1111-1111-1111-111111111111'; s1 uuid := current_setting('t.s1')::uuid; r reservations; r2 reservations;
begin
  perform t.now_at('2026-11-09 12:30:00-06');
  perform t.as_user(u1);
  select * into r from create_reservation(t.slot('UMAD','Sección 1','A-05'), t.veh(u1), null, 60);
  select * into r2 from confirm_arrival_manual(r.id, ' a-05 ', 19.0, -98.2);
  perform t.back();
  perform t.eq('llegada manual (código en minúsculas y con espacios)', r2.estado::text, 'activa');
  perform t.eq('bitácora llegada_manual', (select count(*) from reservation_events where reservation_id = r.id and evento = 'llegada_manual')::int, 1);
  perform t.as_user(u1);
  perform t.expect('una reserva activa no se cancela', format('select cancel_reservation(%L)', r.id), 'reserva_invalida');
  perform t.check('salida', (select checkout_reservation(r.id)) is not null);
  select * into r from create_reservation(t.slot('UMAD','Sección 1','A-06'), t.veh(u1), null, 30);
  select * into r2 from cancel_reservation(r.id);
  perform t.back();
  perform t.eq('cancelar una pendiente', r2.estado::text, 'cancelada');
  perform t.eq('cajón liberado al cancelar', (select estado from slot_live where slot_id = t.slot('UMAD','Sección 1','A-06')), 'libre');
end $$;

-- ============ Expiración, faltas y bloqueo ============
do $$
declare u4 uuid := '66666666-6666-6666-6666-666666666666'; v4 uuid := t.veh('66666666-6666-6666-6666-666666666666');
        r reservations; n int; cods text[] := array['B-01','B-02','B-03'];
        starts text[] := array['2026-11-09 13:00:00-06','2026-11-09 13:40:00-06','2026-11-09 14:20:00-06'];
        i int;
begin
  for i in 1..3 loop
    perform t.now_at(starts[i]);
    perform t.as_user(u4);
    select * into r from create_reservation(t.slot('UMAD','Sección 1',cods[i]), v4, null, 30);
    perform t.back();
    perform t.now_at((starts[i]::timestamptz + interval '16 minutes')::text);
    select job_expire_reservations() into n;
    perform t.check('el trabajo expira reservas vencidas (' || n || ')', n >= 1);
    perform t.eq('estado expirada ' || i, (select estado::text from reservations where id = r.id), 'expirada');
    perform t.eq('cajón libre tras expirar ' || i, (select estado from slot_live where slot_id = r.slot_id), 'libre');
  end loop;
  perform t.eq('tres faltas registradas', (select count(*) from strikes where user_id = u4)::int, 3);
  perform t.eq('aviso de reserva expirada', (select count(*) from notifications where user_id = u4 and tipo = 'expirada')::int, 3);
  perform t.eq('3 faltas -> bloqueado', (select estado from profiles where id = u4), 'bloqueado');
  perform t.check('bloqueo por 7 días', (select bloqueado_hasta from profiles where id = u4) > '2026-11-16 14:00:00-06'::timestamptz);
  perform t.now_at('2026-11-09 14:40:00-06');
  perform t.as_user(u4);
  perform t.expect('usuario bloqueado no reserva', format('select create_reservation(%L,%L,null,30)', t.slot('UMAD','Sección 1','B-04'), v4), 'usuario_bloqueado');
  perform t.back();
  -- Idempotencia: el trabajo no vuelve a crear faltas ni bloqueos
  perform t.eq('expirar de nuevo no duplica', job_expire_reservations(), 0);
  -- Pasa el bloqueo: se libera y NO se vuelve a bloquear con las mismas faltas
  perform t.now_at('2026-11-17 09:00:00-06');
  perform job_apply_blocks();
  perform t.eq('bloqueo terminado -> activo', (select estado from profiles where id = u4), 'activo');
  perform job_apply_blocks();
  perform t.eq('no se re-bloquea con las mismas faltas', (select estado from profiles where id = u4), 'activo');
  perform t.as_user(u4);
  perform t.check('puede reservar de nuevo', (select id from create_reservation(t.slot('UMAD','Sección 1','B-04'), v4, null, 30)) is not null);
  perform t.back();
  perform t.now_at('2026-11-09 10:00:00-06');
end $$;

-- ============ Bloqueo y desbloqueo manual por admin ============
do $$
declare u5 uuid := '77777777-7777-7777-7777-777777777777'; adm uuid := '55555555-5555-5555-5555-555555555555';
begin
  perform t.as_user(u5);
  perform t.expect('un usuario no puede bloquear', format('select admin_block_user(%L, 7)', u5), 'solo_admin');
  perform t.back();
  perform t.as_user(adm);
  perform admin_block_user(u5, 3, 'prueba');
  perform t.back();
  perform t.eq('admin bloquea', (select estado from profiles where id = u5), 'bloqueado');
  perform t.as_user(adm);
  perform admin_unblock_user(u5);
  perform t.back();
  perform job_apply_blocks();
  perform t.eq('admin desbloquea y el trabajo no revierte', (select estado from profiles where id = u5), 'activo');
  perform t.eq('cambios manuales en bitácora', (select count(*) from audit_log where entidad = 'usuario' and entidad_id = u5::text)::int, 2);
end $$;

-- ============ Asignación automática y sugerencias ============
do $$
declare u5 uuid := '77777777-7777-7777-7777-777777777777'; u6 uuid := '88888888-8888-8888-8888-888888888888';
        sec uuid; a reservations; b reservations; n int; vacia uuid; lotid uuid;
begin
  select section_id into sec from slots where id = t.slot('UMAD','Sección 1','A-01');
  perform t.as_user(u5);
  select * into a from assign_slot(sec, t.veh(u5), null, 60);
  perform t.back();
  perform t.eq('«Asígname uno» elige el primer cajón libre por código', (select codigo from slots where id = a.slot_id), 'A-01');
  perform set_config('t.a_res', a.id::text, true);
  perform t.as_user(u6);
  select * into b from assign_slot(sec, t.veh(u6), null, 60);
  perform t.back();
  perform t.check('la siguiente persona recibe otro cajón', b.slot_id <> a.slot_id);
  perform set_config('t.b_res', b.id::text, true);

  perform t.as_user(u6);
  select count(*) into n from suggest_slots(a.slot_id, null, 60);
  perform t.eq('sugiere 3 cajones parecidos', n, 3);
  perform t.check('no sugiere el cajón ocupado ni el ya reservado',
    not exists (select 1 from suggest_slots(a.slot_id, null, 60) where slot_id in (a.slot_id, b.slot_id)));
  perform t.eq('la primera sugerencia es de la misma fila', (select codigo from suggest_slots(a.slot_id, null, 60) limit 1) ~ '^A-', true);
  perform t.back();

  -- Sección sin cajones reservables
  insert into lots (nombre, lat, lng) values ('LOTE-T', 19.0, -98.2) returning id into lotid;
  insert into sections (lot_id, nombre) values (lotid, 'Vacía') returning id into vacia;
  insert into slots (section_id, codigo, reservable) values (vacia, 'Z-01', false);
  insert into schedules (lot_id, dia_semana, abre, cierra) select lotid, d, '05:00', '22:00' from generate_series(0, 6) d;
  update profiles set tipo_acceso = 'tarjeton' where id = u5;
  update reservations set estado = 'cancelada' where id = a.id;
  perform t.as_user(u5);
  perform t.expect('sin cajones reservables', format('select assign_slot(%L,%L,null,60)', vacia, t.veh(u5)), 'sin_cajones');
  perform t.back();
end $$;

-- ============ Reporte «mi cajón está ocupado» y reasignación ============
do $$
declare u6 uuid := '88888888-8888-8888-8888-888888888888'; b uuid := current_setting('t.b_res')::uuid; res jsonb; old_slot uuid;
        new_res uuid; i int; msg text;
begin
  select slot_id into old_slot from reservations where id = b;
  perform t.as_user(u6);
  res := report_and_reassign(b, 'ocupado', 20.0, -98.2);
  perform t.back();
  perform t.eq('reporte fuera del estacionamiento no se verifica', (res ->> 'verificado')::boolean, false);
  perform t.eq('sin GPS válido no se reasigna', (res ->> 'reasignada')::boolean, false);
  perform t.eq('la reserva sigue pendiente', (select estado::text from reservations where id = b), 'pendiente');

  perform t.as_user(u6);
  res := report_and_reassign(b, 'ocupado', 19.0001, -98.2001);
  perform t.back();
  perform t.eq('reporte verificado', (res ->> 'verificado')::boolean, true);
  perform t.eq('reasignada', (res ->> 'reasignada')::boolean, true);
  new_res := (res ->> 'reserva_id')::uuid;
  perform t.eq('la original queda reasignada', (select estado::text from reservations where id = b), 'reasignada');
  perform t.check('la nueva es otra reserva pendiente en otro cajón',
    (select estado::text = 'pendiente' and slot_id <> old_slot from reservations where id = new_res));
  perform t.eq('reasignar no genera falta', (select count(*) from strikes where user_id = u6)::int, 0);
  perform t.eq('el cajón reportado queda marcado ocupado', (select estado from slot_live where slot_id = old_slot), 'ocupado');
  perform t.eq('reporte con detalle de reasignación', (select (detalle ->> 'reasignado')::boolean from reports where id = (res ->> 'reporte_id')::uuid), true);
  perform t.eq('reporte visible como abierto', (select estado::text from reports where id = (res ->> 'reporte_id')::uuid), 'abierto');

  -- límite de 5 reportes por hora
  for i in 1..3 loop
    perform t.as_user(u6);
    res := report_and_reassign(new_res, 'ocupado', 19.0001, -98.2001);
    perform t.back();
    new_res := coalesce((res ->> 'reserva_id')::uuid, new_res);
  end loop;
  perform t.as_user(u6);
  msg := t.err(format('select report_and_reassign(%L, ''ocupado'', 19.0001, -98.2001)', new_res));
  perform t.back();
  perform t.check('máximo 5 reportes por hora (resultado: ' || msg || ')', msg in ('demasiados_reportes'));
end $$;

-- ============ Personal: caseta y cambios manuales ============
do $$
declare g uuid := '44444444-4444-4444-4444-444444444444'; adm uuid := '55555555-5555-5555-5555-555555555555';
        u2 uuid := '22222222-2222-2222-2222-222222222222'; u3 uuid := '33333333-3333-3333-3333-333333333333';
        pend uuid; sl uuid; n int;
begin
  perform t.now_at('2026-11-09 15:00:00-06');
  perform t.as_user(u2);
  perform create_reservation(t.slot('UMAD','Sección 1','D-02'), t.veh(u2), '2026-11-09 15:20:00-06'::timestamptz, 30);
  perform t.back();
  select id, slot_id into pend, sl from reservations where estado = 'pendiente' and user_id = u2 limit 1;
  perform t.check('hay una reserva pendiente de u2 para la caseta', pend is not null);
  perform t.as_user(u3);
  perform t.expect('un usuario no confirma en caseta', format('select staff_confirm_arrival(%L)', pend), 'solo_personal');
  perform t.back();
  perform t.as_user(g);
  perform t.check('guardia confirma llegada en caseta', (select estado::text = 'activa' from staff_confirm_arrival(pend, 'visto en caseta')));
  perform t.expect('guardia no puede poner mantenimiento', format('select admin_set_slot_estado(%L, ''mantenimiento'')', sl), 'solo_admin');
  perform admin_set_slot_estado(t.slot('UMAD','Sección 1','C-01'), 'ocupado');
  perform t.back();
  perform t.eq('guardia marca ocupado', (select estado from slot_live where slot_id = t.slot('UMAD','Sección 1','C-01')), 'ocupado');
  perform t.as_user(g);
  perform admin_set_slot_estado(t.slot('UMAD','Sección 1','C-01'), 'liberar');
  perform t.back();
  perform t.eq('guardia libera', (select estado from slot_live where slot_id = t.slot('UMAD','Sección 1','C-01')), 'libre');
  perform t.check('cambios manuales en bitácora', (select count(*) from audit_log where actor = g) >= 3);

  -- mantenimiento cancela reservas pendientes y avisa
  perform t.now_at('2026-11-09 15:00:00-06');
  perform t.as_user(u3);
  perform create_reservation(t.slot('UMAD','Sección 1','C-02'), t.veh(u3), '2026-11-09 16:00:00-06'::timestamptz, 30);
  perform t.back();
  perform t.as_user(adm);
  perform admin_set_slot_estado(t.slot('UMAD','Sección 1','C-02'), 'mantenimiento');
  perform t.back();
  perform t.eq('mantenimiento cancela reservas pendientes', (select count(*) from reservations where slot_id = t.slot('UMAD','Sección 1','C-02') and estado = 'pendiente')::int, 0);
  perform t.eq('el mapa marca mantenimiento', (select estado from slot_live where slot_id = t.slot('UMAD','Sección 1','C-02')), 'mantenimiento');
  perform t.check('aviso de reserva cancelada', exists (select 1 from notifications where user_id = u3 and tipo = 'cancelada'));
  perform t.as_user(u3);
  perform t.expect('no se reserva un cajón en mantenimiento', format('select create_reservation(%L,%L,null,30)', t.slot('UMAD','Sección 1','C-02'), t.veh(u3)), 'cajon_no_disponible');
  perform t.back();
end $$;

-- ============ «Avísame» cuando se libere un lugar ============
do $$
declare u2 uuid := '22222222-2222-2222-2222-222222222222'; u3 uuid := '33333333-3333-3333-3333-333333333333'; adm uuid := '55555555-5555-5555-5555-555555555555';
        lotid uuid; sec uuid; sl uuid;
begin
  select id into lotid from lots where nombre = 'LOTE-T';
  insert into sections (lot_id, nombre) values (lotid, 'Una') returning id into sec;
  insert into slots (section_id, codigo) values (sec, 'Y-01') returning id into sl;
  update profiles set notif_prefs = jsonb_set(notif_prefs, '{lugar}', 'false') where id = u3;
  insert into alerts_subscriptions (user_id, section_id) values (u2, sec), (u3, sec);
  perform t.as_user(adm);
  perform admin_set_slot_estado(sl, 'ocupado');
  perform t.back();
  perform t.eq('cajón ocupado', (select estado from slot_live where slot_id = sl), 'ocupado');
  perform t.as_user(adm);
  perform admin_set_slot_estado(sl, 'liberar');
  perform t.back();
  perform t.eq('quien pidió «avísame» recibe el aviso', (select count(*) from notifications where user_id = u2 and tipo = 'lugar')::int, 1);
  perform t.eq('quien apagó ese aviso no lo recibe', (select count(*) from notifications where user_id = u3 and tipo = 'lugar')::int, 0);
  perform t.eq('la suscripción es de una sola vez', (select activa from alerts_subscriptions where user_id = u2 and section_id = sec), false);
end $$;

-- ============ Aviso previo, configuración y estado de la plataforma ============
do $$
declare u2 uuid := '22222222-2222-2222-2222-222222222222'; adm uuid := '55555555-5555-5555-5555-555555555555'; g uuid := '44444444-4444-4444-4444-444444444444';
        u5 uuid := '77777777-7777-7777-7777-777777777777'; n int; r reservations; s jsonb;
begin
  perform t.now_at('2026-11-09 16:00:00-06');
  perform t.as_user(u5);
  select * into r from create_reservation(t.slot('UMAD','Sección 1','D-01'), t.veh(u5), '2026-11-09 16:30:00-06'::timestamptz, 30);
  perform t.back();
  perform t.eq('aún no es momento del aviso', job_notify_upcoming(), 0);
  perform t.now_at('2026-11-09 16:35:00-06');
  perform t.eq('15 min antes de que venza la tolerancia se avisa', job_notify_upcoming(), 1);
  perform t.eq('solo se avisa una vez', job_notify_upcoming(), 0);
  perform t.check('aviso «por vencer» entregado', exists (select 1 from notifications where user_id = u5 and tipo = 'por_vencer'));

  perform t.as_user(adm);
  perform admin_update_setting('tolerancia_min', '20');
  perform t.expect('valor fuera de rango', format('select admin_update_setting(%L, %L)', 'tolerancia_min', '5000'), 'valor_invalido');
  perform t.expect('clave desconocida', format('select admin_update_setting(%L, %L)', 'qr_secret', '"x"'), 'clave_invalida');
  perform t.back();
  perform t.eq('configuración aplicada', setting_num('tolerancia_min', 15), 20::numeric);
  perform t.as_user(g);
  perform t.expect('guardia no cambia configuración', format('select admin_update_setting(%L, %L)', 'tolerancia_min', '10'), 'solo_admin');
  s := admin_summary();
  perform t.back();
  perform t.check('resumen para el personal', s ? 'lots' and s ? 'ocupacion_hora' and jsonb_array_length(s -> 'lots') >= 2);
  perform t.as_user(u2);
  perform t.expect('resumen no disponible para usuarios', 'select admin_summary()', 'solo_personal');
  perform t.back();
  update settings set valor = '20' where clave = 'tolerancia_min';
  update settings set valor = '15' where clave = 'tolerancia_min';
  perform t.as_anon();
  perform t.check('estado de la plataforma sin sesión', (get_app_status() ->> 'mantenimiento')::boolean = false);
  perform t.back();
end $$;

rollback;
