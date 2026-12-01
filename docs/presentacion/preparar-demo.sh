#!/usr/bin/env bash
# Prepara la demo en Supabase LOCAL: crea (o actualiza) las cuentas demo.usuario@ y demo.admin@, registra un vehículo
# de demostración y deja la base limpia (sin reservas vigentes ni cajones marcados a mano).
# NO sirve para producción: aborta si la URL de Supabase no es la local.
#
# Uso (desde la raíz del repo, con `supabase start` ya corriendo):
#   DEMO_PASS='ElijeTuClave1' bash docs/presentacion/preparar-demo.sh
# La contraseña la eliges tú (mín. 8, con mayúscula, minúscula y número); no se guarda en el repositorio.
set -euo pipefail

: "${DEMO_PASS:?Define DEMO_PASS con la contraseña que usarás en la demo (mín. 8, mayúscula, minúscula y número)}"
eval "$(supabase status -o env 2>/dev/null | grep -E '^[A-Z_]+=' | sed 's/^/export /')"
[ "${API_URL:-}" = "http://127.0.0.1:54321" ] || { echo "Solo para Supabase local (API_URL=${API_URL:-vacío})."; exit 1; }
KEY="$SERVICE_ROLE_KEY"
H=(-H "apikey: $KEY" -H "Authorization: Bearer $KEY" -H "Content-Type: application/json")

crear() { # correo nombre rol
  local email="$1" nombre="$2" rol="$3" id
  id=$(curl -s -X POST "$API_URL/auth/v1/admin/users" "${H[@]}" \
        -d "{\"email\":\"$email\",\"password\":\"$DEMO_PASS\",\"email_confirm\":true,\"user_metadata\":{\"nombre\":\"$nombre\"}}" \
        | python -c "import sys,json; d=json.load(sys.stdin); print(d.get('id',''))")
  if [ -z "$id" ]; then   # ya existía: se busca su id y se actualiza la contraseña
    id=$(curl -s "$API_URL/auth/v1/admin/users?per_page=1000" "${H[@]}" \
          | python -c "import sys,json; print(next((u['id'] for u in json.load(sys.stdin)['users'] if u['email']=='$email'),''))")
    [ -n "$id" ] || { echo "No pude crear ni encontrar $email"; exit 1; }
    curl -s -X PUT "$API_URL/auth/v1/admin/users/$id" "${H[@]}" -d "{\"password\":\"$DEMO_PASS\"}" >/dev/null
  fi
  curl -s -X PATCH "$API_URL/rest/v1/profiles?id=eq.$id" "${H[@]}" -d "{\"role\":\"$rol\"}" >/dev/null
  echo "$id"
}

UID_USUARIO=$(crear "demo.usuario@upark.local" "Ana Demo" "user")
crear "demo.admin@upark.local" "Admin Demo" "admin" >/dev/null

# Vehículo de demostración (una sola vez)
curl -s -X POST "$API_URL/rest/v1/vehicles" "${H[@]}" -H "Prefer: resolution=ignore-duplicates" \
  -d "{\"user_id\":\"$UID_USUARIO\",\"placas\":\"DEM-123-A\",\"tipo\":\"auto\"}" >/dev/null || true

# Base limpia para la demo
curl -s -X PATCH "$API_URL/rest/v1/reservations?estado=in.(pendiente,activa,excedida)" "${H[@]}" -d '{"estado":"cancelada"}' >/dev/null
curl -s -X PATCH "$API_URL/rest/v1/slots?estado_manual=not.is.null" "${H[@]}" -d '{"estado_manual":null}' >/dev/null

echo "Listo. Cuentas: demo.usuario@upark.local (usuario con tarjetón) y demo.admin@upark.local (administrador)."
echo "Contraseña: la que definiste en DEMO_PASS."
