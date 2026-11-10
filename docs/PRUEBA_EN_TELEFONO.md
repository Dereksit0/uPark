# Probar uPark y el escáner de QR en un teléfono (local)

La cámara y el GPS del navegador **solo funcionan en un origen seguro**: `https://` o `http://localhost`.
Por eso no sirve abrir `http://192.168.x.x:5000` desde el teléfono. Dos formas de probar:

## Opción A: Android con USB (la más simple)
1. En el teléfono: activa Opciones de desarrollador > Depuración USB y conéctalo a la PC.
2. En Chrome de la PC abre `chrome://inspect/#devices`, pulsa **Port forwarding** y agrega `5000` -> `localhost:5000`
   y `54321` -> `localhost:54321` (Supabase local).
3. En el teléfono abre `http://localhost:5000`. Como es `localhost`, la cámara y el GPS funcionan.

## Opción B: HTTPS en la red local
1. Instala `mkcert`, genera un certificado para la IP de tu PC y sirve la web con él
   (`scripts/serve-spa.py` acepta cualquier servidor estático; usa uno con TLS, p. ej. `caddy`).
2. Instala la CA de mkcert en el teléfono y abre `https://<ip-de-tu-pc>:5000`.

## Qué probar con el QR
1. Inicia Supabase (`supabase start`), `./scripts/dev-config.sh`, publica la web y sirve `publish/web/wwwroot`.
2. Entra como administrador > **Hoja de QR**, imprime o muestra un QR en otra pantalla.
3. En el teléfono, con un usuario con reserva: pestaña **Escanear** > apunta al QR del cajón reservado > **Confirmar llegada**.
   Con poca luz usa el botón de la linterna (si el teléfono la expone al navegador).
4. Para que el GPS valide, captura en Administración > Configuración las coordenadas del lugar donde estás probando
   (o usa el radio máximo, 1000 m).
5. Instala la app: menú de Chrome > «Instalar app» (o el botón en Perfil). En iPhone: Compartir > Agregar a inicio.

## Avisos del sistema
En Perfil > Preferencias de avisos > «Activar avisos». Con la app en segundo plano, un aviso nuevo en vivo se muestra como
notificación del teléfono. (Con la app cerrada del todo hace falta push con servidor; ver PENDIENTES.)
