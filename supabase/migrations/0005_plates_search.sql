-- uPark 0005: búsqueda de placas en caseta sin depender de guiones ni espacios.
drop view if exists reservations_detail;
create view reservations_detail as
  select r.id, r.user_id, r.vehicle_id, r.slot_id, r.inicio, r.fin, r.tolerancia_hasta, r.estado, r.llegada_en, r.salida_en, r.created_at,
         s.codigo as slot_codigo, s.tipo as slot_tipo, se.id as section_id, se.nombre as section_nombre,
         l.id as lot_id, l.nombre as lot_nombre,
         v.placas, v.tipo as vehiculo_tipo, v.tarjeton_num,
         p.nombre as usuario_nombre, p.tipo_acceso, p.email as usuario_email,
         upper(regexp_replace(coalesce(v.placas, ''), '[^A-Za-z0-9]', '', 'g')) as placas_norm
    from reservations r
    join slots s on s.id = r.slot_id
    join sections se on se.id = s.section_id
    join lots l on l.id = se.lot_id
    left join vehicles v on v.id = r.vehicle_id
    left join profiles p on p.id = r.user_id
   where r.user_id = auth.uid() or is_staff();
revoke all on reservations_detail from anon;
grant select on reservations_detail to authenticated;
