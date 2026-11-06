// Inicio de sesión con bloqueo de 15 minutos tras 5 fallos (regla de servidor).
// El cliente llama a esta función en lugar de /auth/v1/token. Usa service_role solo aquí (nunca en el cliente).
// Respuestas: 200 sesión de GoTrue | 400 credenciales incorrectas (mensaje genérico) | 429 bloqueado temporalmente.
const URL_BASE = Deno.env.get("SUPABASE_URL")!;
const ANON = Deno.env.get("SUPABASE_ANON_KEY")!;
const SERVICE = Deno.env.get("SUPABASE_SERVICE_ROLE_KEY")!;
const ORIGINS = (Deno.env.get("ALLOWED_ORIGINS") ?? "").split(",").map((s) => s.trim()).filter(Boolean);

function cors(req: Request): Record<string, string> {
  const origin = req.headers.get("origin") ?? "";
  const allow = ORIGINS.length === 0 || ORIGINS.includes(origin) ? origin || "*" : ORIGINS[0];
  return {
    "access-control-allow-origin": allow,
    "access-control-allow-headers": "authorization, apikey, content-type, x-client-info",
    "access-control-allow-methods": "POST, OPTIONS",
    "vary": "origin",
  };
}

function json(req: Request, status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), { status, headers: { ...cors(req), "content-type": "application/json" } });
}

async function sha256Hex(text: string): Promise<string> {
  const buf = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(text));
  return Array.from(new Uint8Array(buf)).map((b) => b.toString(16).padStart(2, "0")).join("");
}

async function rpc(name: string, args: Record<string, unknown>): Promise<unknown> {
  const res = await fetch(`${URL_BASE}/rest/v1/rpc/${name}`, {
    method: "POST",
    headers: { apikey: SERVICE, authorization: `Bearer ${SERVICE}`, "content-type": "application/json" },
    body: JSON.stringify(args),
  });
  if (!res.ok) throw new Error(`rpc ${name}: ${res.status}`);
  const text = await res.text();
  return text ? JSON.parse(text) : null;
}

Deno.serve(async (req: Request) => {
  if (req.method === "OPTIONS") return new Response(null, { status: 204, headers: cors(req) });
  if (req.method !== "POST") return json(req, 405, { error: "metodo" });

  let email = "", password = "";
  try {
    const b = await req.json();
    email = String(b.email ?? "").trim().toLowerCase();
    password = String(b.password ?? "");
  } catch {
    return json(req, 400, { error: "credenciales" });
  }
  if (!email || !password || email.length > 254 || password.length > 200) return json(req, 400, { error: "credenciales" });

  const hash = await sha256Hex(email);
  const locked = (await rpc("auth_attempt_check", { p_hash: hash })) as string | null;
  if (locked) return json(req, 429, { error: "bloqueado", hasta: locked });

  const res = await fetch(`${URL_BASE}/auth/v1/token?grant_type=password`, {
    method: "POST",
    headers: { apikey: ANON, "content-type": "application/json" },
    body: JSON.stringify({ email, password }),
  });

  if (res.ok) {
    await rpc("auth_attempt_ok", { p_hash: hash });
    return new Response(await res.text(), { status: 200, headers: { ...cors(req), "content-type": "application/json" } });
  }
  if (res.status >= 500 || res.status === 429) return json(req, 503, { error: "servicio" });

  // Mensaje genérico: no revela si el correo existe.
  const until = (await rpc("auth_attempt_fail", { p_hash: hash })) as string | null;
  if (until) return json(req, 429, { error: "bloqueado", hasta: until });
  return json(req, 400, { error: "credenciales" });
});
