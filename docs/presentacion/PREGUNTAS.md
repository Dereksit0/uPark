# Preguntas probables del profesor y respuestas cortas

Cada respuesta se basa en el código del repositorio. Las limitaciones se dicen tal cual.

**1. ¿Cómo garantizan que la disponibilidad es real si no hay sensores?**
No lo garantizamos al 100 %: por eso la interfaz dice **«según la app»**. La mantenemos veraz con cinco mecanismos: *check-in* (QR del cajón + GPS), *check-out* («Ya me fui»), liberación automática (tolerancia vencida → expira; fin + gracia → «excedida» y aviso), confirmación manual de guardia/admin y reportes de usuarios (solo cuentan con GPS dentro del estacionamiento, máx. 5 por hora). La tabla `slot_live` se recalcula por triggers y cada minuto (`refresh_slot_live`). Lo que no vemos es un auto sin reserva: se descubre por reporte o por la caseta.

**2. ¿Qué pasa si dos personas reservan el mismo cajón al mismo tiempo?**
Lo decide la base de datos, no la interfaz: una restricción de exclusión GiST (`EXCLUDE USING gist (slot_id WITH =, tstzrange(inicio, fin) WITH &&)` para estados que bloquean) rechaza la segunda reserva. El usuario ve la hoja «Alguien reservó este cajón» con cajones parecidos (`suggest_slots`). Las pruebas SQL verifican el traslape; **no hicimos una prueba con dos clientes en paralelo real**, aunque la restricción es atómica.

**3. ¿Cómo evitan que alguien falsifique el QR o el GPS?**
**QR:** el token es `idCajón.versión.HMAC-SHA256` con un secreto por cajón que nunca sale del servidor (la app lee la vista `slots_public`); se genera y verifica solo en Postgres y la administración puede rotar la versión. **GPS:** el servidor calcula la distancia haversine contra el radio configurado del estacionamiento. Pero el GPS lo informa el dispositivo y **puede simularse**: lo mitigamos con el QR físico, la bitácora de cada llegada, los límites por usuario y la confirmación de guardia. No es infalible y lo decimos.

**4. ¿Por qué MAUI Blazor Hybrid y no Build Apps?**
Con Blazor escribimos la interfaz **una vez** (RCL) y sale en PWA (cualquier dispositivo, incluido iPhone) y en MAUI (Android/Windows). Además es código normal: pruebas unitarias, de componentes (bUnit) y E2E con Playwright, control de versiones y reglas en SQL propio. **[NO VERIFICADO]** No hay en el repo un análisis comparativo con Build Apps; esta respuesta expone nuestras razones técnicas, no una evaluación de esa herramienta.

**5. ¿Qué datos guardan y cómo protegen la privacidad?**
Perfil (correo, nombre, rol), vehículos (placas) y reservas. La ubicación se usa **solo al confirmar llegada o reportar**: en la llegada solo se guarda la **distancia**, no las coordenadas; en un reporte sí se guardan lat/lng del reporte. No se guarda recorrido. RLS en todas las tablas (cada quien ve lo suyo), retención de 12 meses y luego se anonimiza (`upark-anon`), y «Eliminar cuenta» borra datos personales (exige contraseña reciente) y deja las reservas anónimas. El texto legal del aviso de privacidad está **por definir** (placeholder editable).

**6. ¿Cómo escala?**
Postgres con índices y una tabla pequeña `slot_live` (una fila por cajón) que se publica por Realtime en lugar de recalcular joins en cada cliente. Para el tamaño de un estacionamiento universitario (162 cajones de demostración) alcanza; **no hicimos prueba de carga [NO VERIFICADO]**. Los límites de Supabase (conexiones de Realtime, plan) serían el primer punto a revisar.

**7. ¿Cómo se probó?**
Hoy: **115** pruebas de reglas puras, **138** de componentes y pantallas (bUnit), **215** verificaciones SQL (traslape, una reserva vigente, bloqueo por faltas, horarios, QR, GPS, RLS) con un reloj controlable (`app_now()`), y **13** E2E con Playwright contra Supabase real (incluye cámara falsa con el QR firmado y accesibilidad con axe-core). **No** probamos con cámara/GPS físicos ni la app MAUI en un dispositivo.

**8. ¿Qué pasa si llego tarde o no llego?**
Hay 15 min de tolerancia; vencidos, la reserva pasa a `expirada`, se libera el cajón y se registra una **falta**. Con 3 faltas en 30 días se bloquea reservar por 7 días (valores configurables en `settings`). Hay una prueba E2E de «reserva que expira y genera falta».

**9. ¿Y si me quedo más tiempo del reservado?**
Al pasar el fin + 10 min de gracia la reserva queda `excedida` y se avisa; se puede extender si nadie reservó después (`extend_reservation` lo rechaza con `cajon_reservado_despues`). Al cierre del estacionamiento se finalizan las reservas.

**10. ¿Qué tan segura es la autenticación?**
Auth de Supabase (GoTrue): código de 6 dígitos por correo, mensajes genéricos (no se revela si un correo existe), una Edge Function que **bloquea 15 min tras 5 fallos** (también con la contraseña correcta), contraseña ≥ 8 con mayúscula, minúscula y número. La clave `service_role` y los secretos del QR nunca van al cliente; la web usa una CSP estricta.

**11. El enunciado dice «confirmación con QR», pero el pase no trae QR. ¿Por qué?**
Es una decisión de diseño que debemos reconocer: el QR vive **en el cajón** y la persona lo escanea al llegar. Así el QR prueba **presencia física**; un QR mostrado en el teléfono podría compartirse o capturarse. El pase es la confirmación de la reserva (cajón, horario y cuenta regresiva). Si se prefiere la lectura literal, el pase puede mostrar un QR como identificador para la caseta sin cambiar las reglas del servidor.

**12. ¿Qué falta para producción?**
Datos oficiales (cajones, planos, coordenadas, nombres de sección, teléfono, textos legales), SMTP propio, un proyecto Supabase real (y confirmar allí un fallo de la imagen local de Postgres al llamar funciones sin permiso), despliegue en Vercel con CI, pruebas en dispositivos reales, notificaciones push, y la autorización de la universidad para nombre, logo y QR. Todo está listado en `docs/PENDIENTES.md`.
