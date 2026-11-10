# Probar uPark en un iPhone (local)

Safari solo da **cámara y GPS en HTTPS con certificado de confianza**, y el iPhone no puede reenviar puertos por USB
como Android. Por eso el repo trae `tools/Upark.DevHost`: un servidor de **desarrollo** que sirve la web por HTTPS en tu red
y le pasa `/auth`, `/rest`, `/realtime` y `/functions` a Supabase local por el **mismo origen** (sin contenido mixto).

## Pasos
1. PC e iPhone en la **misma red Wi-Fi**. Supabase local arriba (`supabase start`; Docker Desktop abierto).
2. En la PC: `powershell -ExecutionPolicy Bypass -File scripts/dev-iphone.ps1`
   (publica la web, calcula tu IP local y arranca el servidor en `https://<tu-ip>:5443`).
   Si Windows pregunta por el firewall, permite **redes privadas**.
3. En el iPhone, en Safari abre `https://<tu-ip>:5443/dev-ca.crt` y toca **Permitir**.
4. Ajustes > **Perfil descargado** > Instalar. Luego Ajustes > General > Información >
   **Ajustes de confianza de certificados** > activa «uPark Dev CA».
5. En Safari abre `https://<tu-ip>:5443`. Crea una cuenta (el código llega a Mailpit: `http://127.0.0.1:54324` en la PC).
6. Instálala: Compartir > **Agregar a pantalla de inicio**. Ábrela desde el ícono (así funcionan los avisos del sistema, iOS 16.4+).

El certificado es solo para desarrollo: quítalo al terminar (Ajustes > General > VPN y administración de dispositivos).

## Qué esperar en iPhone
- **Escáner:** Safari no tiene `BarcodeDetector`; se usa `jsQR` (más lento que en Android, pero funciona). Linterna y
  vibración **no existen** en Safari: el botón de linterna no aparece y no vibra.
- **Pantalla encendida** mientras escaneas: iOS 16.4 o superior.
- **GPS:** la primera vez Safari pregunta; elige «Permitir» y deja activa la ubicación precisa.
- **Avisos del sistema:** solo con la app instalada (paso 6).
- Para probar «llegada» necesitas coordenadas del estacionamiento cerca de ti: en Administración > Configuración captura tu
  ubicación actual y un radio de hasta 1000 m.

---

# Probar con Android (local)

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
