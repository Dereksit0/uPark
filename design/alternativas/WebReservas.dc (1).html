-- SOLO DESARROLLO / DEMO. Reemplazar por los datos y planos reales de IMM y UMAD.
-- Coordenadas 0,0 = PLACEHOLDER: poner las reales antes de probar el GPS.
insert into lots (nombre, lat, lng) values ('UMAD', 0, 0), ('IMM', 0, 0) on conflict do nothing;

insert into sections (lot_id, nombre)
select l.id, s.n from lots l, (values ('Sección 1'), ('Sección 2')) as s(n) on conflict do nothing;

-- Horarios del reglamento: lun-vie 05:00-22:00, sáb 06:00-16:00, domingo cerrado
insert into schedules (lot_id, dia_semana, abre, cierra)
select l.id, d, '05:00', '22:00' from lots l, generate_series(1,5) d on conflict do nothing;
insert into schedules (lot_id, dia_semana, abre, cierra)
select l.id, 6, '06:00', '16:00' from lots l on conflict do nothing;

-- Cajones de demo: UMAD 40+32, IMM 50+40 (códigos A-01, A-02, ... filas de 10)
insert into slots (section_id, codigo)
select se.id, chr(65 + ((g - 1) / 10)) || '-' || lpad((((g - 1) % 10) + 1)::text, 2, '0')
from sections se
join lots l on l.id = se.lot_id
join lateral generate_series(1,
  case when l.nombre = 'UMAD' and se.nombre = 'Sección 1' then 40
       when l.nombre = 'UMAD' then 32
       when se.nombre = 'Sección 1' then 50 else 40 end) g on true
on conflict do nothing;

select refresh_slot_live();
