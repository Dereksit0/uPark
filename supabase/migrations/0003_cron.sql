-- uPark: programación de trabajos con pg_cron (si la extensión está disponible).
-- En Supabase hosted: Database > Extensions > pg_cron (activar) y volver a aplicar esta migración.
-- Si pg_cron no existe (p. ej. PostgreSQL de pruebas), no hace nada: usa la Edge Function `tick`
-- (supabase/functions/tick) llamada cada minuto por un planificador externo.
do $$
begin
  if exists (select 1 from pg_available_extensions where name = 'pg_cron') then
    begin
      create extension if not exists pg_cron;
    exception when others then
      raise notice 'pg_cron no se pudo activar: %', sqlerrm;
      return;
    end;
    if exists (select 1 from pg_extension where extname = 'pg_cron') then
      perform cron.unschedule(jobid) from cron.job where jobname like 'upark-%';
      perform cron.schedule('upark-tick',   '* * * * *', $job$select job_tick()$job$);
      perform cron.schedule('upark-blocks', '*/10 * * * *', $job$select job_apply_blocks()$job$);
      perform cron.schedule('upark-anon',   '0 3 * * 0', $job$select job_anonymize_old()$job$);
    end if;
  else
    raise notice 'pg_cron no disponible: programa job_tick() cada minuto con la Edge Function tick.';
  end if;
end $$;
