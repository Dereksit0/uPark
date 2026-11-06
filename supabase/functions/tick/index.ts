// Planificador de respaldo: ejecuta job_tick() (expirar, excedidas, cierres, avisos, estado en vivo).
// Úsalo SOLO si no puedes activar pg_cron. Llámalo cada minuto con:
//   curl -X POST https://<proyecto>.supabase.co/functions/v1/tick -H "x-tick-secret: $TICK_SECRET"
// TICK_SECRET se define con `supabase secrets set TICK_SECRET=...` (nunca en el repositorio).
const URL_BASE = Deno.env.get("SUPABASE_URL")!;
const SERVICE = Deno.env.get("SUPABASE_SERVICE_ROLE_KEY")!;
const SECRET = Deno.env.get("TICK_SECRET");

function constantTimeEqual(a: string, b: string): boolean {
  if (a.length !== b.length) return false;
  let diff = 0;
  for (let i = 0; i < a.length; i++) diff |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return diff === 0;
}

Deno.serve(async (req: Request) => {
  if (req.method !== "POST") return new Response("metodo", { status: 405 });
  const given = req.headers.get("x-tick-secret") ?? "";
  if (!SECRET || !constantTimeEqual(given, SECRET)) return new Response("no autorizado", { status: 401 });
  const res = await fetch(`${URL_BASE}/rest/v1/rpc/job_tick`, {
    method: "POST",
    headers: { apikey: SERVICE, authorization: `Bearer ${SERVICE}`, "content-type": "application/json" },
    body: "{}",
  });
  return new Response(res.ok ? "ok" : "error", { status: res.ok ? 200 : 502 });
});
