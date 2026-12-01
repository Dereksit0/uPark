using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Upark.E2E;

/// <summary>
/// Genera las capturas de la presentación contra la app real y Supabase local (no es una prueba de regresión).
/// Solo corre si existe UPARK_CAPTURAS_DIR; en la suite normal termina de inmediato.
/// Uso: UPARK_CAPTURAS_DIR=docs/presentacion/capturas dotnet test tests/Upark.E2E --filter Capturas
/// </summary>
public class CapturasTests : E2EBase
{
    private static string? Dir => Environment.GetEnvironmentVariable("UPARK_CAPTURAS_DIR");

    private async Task<IBrowserContext> CtxAsync(IBrowser nav, bool movil, bool camara = false)
    {
        var ctx = await nav.NewContextAsync(new()
        {
            ViewportSize = movil ? new() { Width = 390, Height = 844 } : new() { Width = 1280, Height = 800 },
            DeviceScaleFactor = movil ? 2 : 1,
            Locale = "es-MX",
            TimezoneId = "America/Mexico_City",
            ReducedMotion = ReducedMotion.Reduce,
            Geolocation = new() { Latitude = 0, Longitude = 0, Accuracy = 5 },
            Permissions = camara ? new[] { "geolocation", "camera" } : new[] { "geolocation" },
        });
        ctx.SetDefaultTimeout(30000);
        return ctx;
    }

    private static async Task ShotAsync(IPage page, string nombre)
    {
        await page.WaitForTimeoutAsync(500);   // deja terminar fuentes y transiciones
        await page.ScreenshotAsync(new() { Path = Path.Combine(Dir!, nombre), FullPage = false });
    }

    [Fact]
    public async Task Genera_capturas_de_la_presentacion()
    {
        if (string.IsNullOrWhiteSpace(Dir)) return;
        Directory.CreateDirectory(Dir);

        var sufijo = Guid.NewGuid().ToString("N")[..5];   // correos cortos y únicos por corrida (el bloqueo por intentos fallidos es real)
        var usuario = $"ana.{sufijo}@correo.test";
        var bloqueado = $"beto.{sufijo}@correo.test";
        var admin = $"admin.{sufijo}@correo.test";
        await Backend.CreateUserAsync(usuario, "Ana Demo");
        var bid = await Backend.CreateUserAsync(bloqueado, "Beto Demo");
        await Backend.CreateUserAsync(admin, "Admin Demo", role: "admin", conVehiculo: false);

        var slotA09 = await Backend.SlotIdAsync("UMAD", "Sección 1", "A-09");
        var token = (await Backend.RpcAsync("slot_qr_token", new { p_slot = slotA09 })).GetString()!;

        // ---------- Móvil 390x844 (con cámara falsa que muestra el QR del cajón A-09) ----------
        var ctx = await CtxAsync(Browser, movil: true);

        var page = await ctx.NewPageAsync();
        var logPath = Path.Combine(Path.GetTempPath(), "upark-capturas-consola.txt");
        File.WriteAllText(logPath, "");
        page.Console += (_, m) => { if (m.Type is "error" or "warning") File.AppendAllText(logPath, m.Text + Environment.NewLine); };
        page.PageError += (_, e) => File.AppendAllText(logPath, "PAGEERROR " + e + Environment.NewLine);

        await page.GotoAsync(Env.App + "/login");
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Iniciar sesión" })).ToBeVisibleAsync();
        await ShotAsync(page, "01-login-movil.png");
        await page.GetByLabel("Correo electrónico").FillAsync($"nadie.{sufijo}@correo.test");
        await page.GetByLabel("Contraseña").First.FillAsync("contraseña-equivocada");
        await page.GetByRole(AriaRole.Button, new() { Name = "Iniciar sesión" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Alert).First).ToBeVisibleAsync();
        await ShotAsync(page, "02-login-error-generico-movil.png");
        await page.GotoAsync(Env.App + "/registro");
        await Expect(page.GetByRole(AriaRole.Heading).First).ToBeVisibleAsync();
        await ShotAsync(page, "03-registro-movil.png");
        await page.GotoAsync(Env.App + "/recuperar");
        await Expect(page.GetByRole(AriaRole.Heading).First).ToBeVisibleAsync();
        await ShotAsync(page, "04-recuperar-movil.png");

        await LoginAsync(page, usuario);
        await Expect(page.GetByTestId("seccion-UMAD-Sección 1")).ToBeVisibleAsync();
        await ShotAsync(page, "05-seleccion-estacionamiento-movil.png");

        await page.GetByTestId("seccion-UMAD-Sección 1").ClickAsync();
        await Expect(page.Locator("g[data-slot='A-09'][data-estado='libre']")).ToBeVisibleAsync();
        await Expect(page.GetByTestId("en-vivo")).ToBeVisibleAsync();
        await ShotAsync(page, "06-mapa-cajones-movil.png");
        await page.Locator("g[data-slot='A-09']").ClickAsync();
        await Expect(page.GetByTestId("reservar-cajon")).ToBeVisibleAsync();
        await ShotAsync(page, "07-mapa-hoja-del-cajon-movil.png");
        await page.GetByTestId("reservar-cajon").ClickAsync();
        await Expect(page.GetByTestId("confirmar-reserva")).ToBeVisibleAsync();
        await ShotAsync(page, "08-reservar-movil.png");
        await page.GetByTestId("confirmar-reserva").ClickAsync();
        await Expect(page.GetByTestId("pase")).ToBeVisibleAsync();
        var reservaId = page.Url.Split('/').Last().Split('?')[0];
        await ShotAsync(page, "09-pase-reserva-movil.png");
        // Cancelar solo existe mientras la reserva está pendiente: se captura aquí, antes de la llegada (no se confirma)
        await page.GotoAsync(Env.App + $"/reserva/{reservaId}/cancelar");
        await Expect(page.GetByRole(AriaRole.Heading).First).ToBeVisibleAsync();
        await ShotAsync(page, "14-cancelar-movil.png");
        await page.GotoAsync(Env.App + $"/reserva/{reservaId}");
        await Expect(page.GetByTestId("pase")).ToBeVisibleAsync();

        // Llegada: la cámara falsa muestra el QR del cajón; la app lo lee y verifica en el servidor (GPS en el radio)
        // Llegada por QR: otro navegador con cámara falsa que muestra el QR firmado del cajón A-09 (misma sesión de usuario)
        var navCam = await LanzarConCamaraAsync(token);
        var ctxQ = await CtxAsync(navCam, movil: true, camara: true);
        var pq = await ctxQ.NewPageAsync();
        await LoginAsync(pq, usuario);
        await pq.GotoAsync(Env.App + "/escanear");
        await pq.GetByTestId("escanear-iniciar").ClickAsync();
        await Expect(pq.GetByTestId("escanear-resultado")).ToBeVisibleAsync(new() { Timeout = 25000 });
        await ShotAsync(pq, "10-escaner-lee-qr-es-tu-cajon-movil.png");
        await pq.GetByTestId("confirmar-llegada-qr").ClickAsync();
        await Expect(pq.GetByTestId("escanear-listo")).ToBeVisibleAsync(new() { Timeout = 25000 });
        await ShotAsync(pq, "11-llegada-confirmada-movil.png");
        await navCam.CloseAsync();

        await page.GotoAsync(Env.App + $"/reserva/{reservaId}");
        await Expect(page.GetByTestId("ya-me-fui")).ToBeVisibleAsync();
        await ShotAsync(page, "12-pase-reserva-activa-movil.png");
        await page.GotoAsync(Env.App + $"/reserva/{reservaId}/extender");
        await Expect(page.GetByRole(AriaRole.Heading).First).ToBeVisibleAsync();
        await ShotAsync(page, "13-extender-movil.png");
        await page.GotoAsync(Env.App + $"/reserva/{reservaId}/salida");
        await Expect(page.GetByRole(AriaRole.Heading).First).ToBeVisibleAsync();
        await ShotAsync(page, "15-salida-ya-me-fui-movil.png");
        await page.GotoAsync(Env.App + "/reservas");
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Mis reservas" })).ToBeVisibleAsync();
        await ShotAsync(page, "16-mis-reservas-movil.png");
        await page.GotoAsync(Env.App + "/avisos");
        await Expect(page.GetByRole(AriaRole.Heading).First).ToBeVisibleAsync();
        await ShotAsync(page, "17-avisos-movil.png");
        await page.GotoAsync(Env.App + "/escanear");
        await Expect(page.GetByTestId("escanear-iniciar")).ToBeVisibleAsync();
        await ShotAsync(page, "18-modulo-escanear-qr-movil.png");

        // Visor de cámara: la cámara falsa muestra un QR ajeno a uPark, así que la app se queda escaneando y avisa
        var navVisor = await LanzarConCamaraAsync("https://ejemplo.com/no-es-upark");
        var ctxV = await CtxAsync(navVisor, movil: true, camara: true);
        var pv = await ctxV.NewPageAsync();
        await LoginAsync(pv, usuario);
        await pv.GotoAsync(Env.App + "/escanear");
        await pv.GetByTestId("escanear-iniciar").ClickAsync();
        await Expect(pv.GetByTestId("visor-qr")).ToBeVisibleAsync();
        await Expect(pv.GetByText("Ese QR no es de uPark")).ToBeVisibleAsync(new() { Timeout = 15000 });
        await ShotAsync(pv, "18b-escaner-camara-visor-movil.png");
        await navVisor.CloseAsync();

        // Estados: sin conexión (últimos datos con hora, acciones deshabilitadas)
        await page.GetByRole(AriaRole.Link, new() { Name = "Disponibilidad" }).First.ClickAsync();
        await Expect(page.GetByTestId("seccion-UMAD-Sección 1")).ToBeVisibleAsync();
        await page.GetByTestId("seccion-UMAD-Sección 1").ClickAsync();
        await Expect(page.Locator("g.u-slot").First).ToBeVisibleAsync();
        await ctx.SetOfflineAsync(true);
        await Expect(page.GetByText("Sin conexión").First).ToBeVisibleAsync();
        await ShotAsync(page, "19-estado-sin-conexion-movil.png");
        await ctx.SetOfflineAsync(false);

        // Estado: cerrado (día marcado como cerrado en closed_dates; se retira al terminar)
        var hoy = DateTime.UtcNow.AddHours(-6).ToString("yyyy-MM-dd");
        await Backend.PostAsync("closed_dates", new { fecha = hoy, motivo = "Captura de presentación" });
        try
        {
            await page.GotoAsync(Env.App + "/estacionamientos");
            await page.GetByTestId("seccion-UMAD-Sección 1").ClickAsync();
            await Expect(page.GetByTestId("cerrado")).ToBeVisibleAsync();
            await ShotAsync(page, "20-estado-cerrado-movil.png");
        }
        finally { await Backend.DeleteAsync($"closed_dates?fecha=eq.{hoy}"); }

        // Estado: bloqueado por faltas (el servidor responde usuario_bloqueado)
        var ctxB = await CtxAsync(Browser, movil: true);
        var pageB = await ctxB.NewPageAsync();
        await Backend.PatchAsync($"profiles?id=eq.{bid}", new { estado = "bloqueado", bloqueado_hasta = DateTime.UtcNow.AddDays(5).ToString("o") });
        await LoginAsync(pageB, bloqueado);
        await pageB.GotoAsync(Env.App + $"/reservar/{await Backend.SlotIdAsync("UMAD", "Sección 1", "A-10")}");
        await Expect(pageB.GetByTestId("bloqueado")).ToBeVisibleAsync();
        await ShotAsync(pageB, "21-estado-bloqueado-movil.png");
        await ctxB.CloseAsync();

        // ---------- Web 1280x800 ----------
        var ctxW = await CtxAsync(Browser, movil: false);
        var web = await ctxW.NewPageAsync();
        await LoginAsync(web, usuario);
        await Expect(web.GetByTestId("seccion-UMAD-Sección 1")).ToBeVisibleAsync();
        await ShotAsync(web, "22-seleccion-web.png");
        await web.GetByTestId("seccion-UMAD-Sección 1").ClickAsync();
        await Expect(web.Locator("g[data-slot='A-08'][data-estado='libre']")).ToBeVisibleAsync();
        await web.Locator("g[data-slot='A-08']").ClickAsync();
        await Expect(web.GetByTestId("reservar-cajon")).ToBeVisibleAsync();
        await ShotAsync(web, "23-mapa-panel-lateral-web.png");
        await web.GotoAsync(Env.App + "/reservas");
        await Expect(web.GetByRole(AriaRole.Heading, new() { Name = "Mis reservas" })).ToBeVisibleAsync();
        await ShotAsync(web, "24-reservas-web.png");
        await ctxW.CloseAsync();

        // ---------- Administración 1280x800 ----------
        var ctxA = await CtxAsync(Browser, movil: false);
        var adm = await ctxA.NewPageAsync();
        await LoginAsync(adm, admin);
        await adm.GotoAsync(Env.App + "/admin");
        await Expect(adm.GetByRole(AriaRole.Heading).First).ToBeVisibleAsync();
        await adm.WaitForTimeoutAsync(1500);
        await ShotAsync(adm, "25-admin-resumen.png");
        await adm.GotoAsync(Env.App + "/admin/mapa");
        await adm.GetByRole(AriaRole.Button, new() { Name = "UMAD · Sección 1" }).ClickAsync();
        await Expect(adm.Locator("g[data-slot='A-09']")).ToBeVisibleAsync();
        await ShotAsync(adm, "26-admin-mapa-en-vivo.png");
        await adm.GotoAsync(Env.App + "/admin/caseta");
        await Expect(adm.GetByRole(AriaRole.Heading).First).ToBeVisibleAsync();
        await ShotAsync(adm, "27-admin-caseta.png");
        await adm.GotoAsync(Env.App + "/admin/reportes");
        await Expect(adm.GetByRole(AriaRole.Heading).First).ToBeVisibleAsync();
        await ShotAsync(adm, "28-admin-reportes.png");
        await adm.GotoAsync(Env.App + "/admin/reservas");
        await Expect(adm.GetByRole(AriaRole.Heading).First).ToBeVisibleAsync();
        await ShotAsync(adm, "29-admin-reservas.png");
        await adm.GotoAsync(Env.App + "/admin/usuarios");
        await Expect(adm.GetByRole(AriaRole.Heading).First).ToBeVisibleAsync();
        await ShotAsync(adm, "30-admin-usuarios.png");

        // ---------- Secuencia de tiempo real: el admin marca un cajón y el mapa del usuario cambia sin recargar ----------
        var ctxU2 = await CtxAsync(Browser, movil: true);
        var u2 = await ctxU2.NewPageAsync();
        await LoginAsync(u2, bloqueado);   // solo mira el mapa; no reserva
        await u2.GetByTestId("seccion-UMAD-Sección 1").ClickAsync();
        await Expect(u2.Locator("g[data-slot='A-06'][data-estado='libre']")).ToBeVisibleAsync();
        await ShotAsync(u2, "31-tiempo-real-1-usuario-antes-movil.png");
        await adm.GotoAsync(Env.App + "/admin/mapa");
        await adm.GetByRole(AriaRole.Button, new() { Name = "UMAD · Sección 1" }).ClickAsync();
        await adm.Locator("g[data-slot='A-06']").ClickAsync();
        await ShotAsync(adm, "32-tiempo-real-2-admin-marca-ocupado.png");
        await adm.GetByTestId("marcar-ocupado").ClickAsync();
        await Expect(u2.Locator("g[data-slot='A-06'][data-estado='ocupado']")).ToBeVisibleAsync(new() { Timeout = 20000 });
        await ShotAsync(u2, "33-tiempo-real-3-usuario-despues-movil.png");
        await ShotAsync(adm, "34-tiempo-real-4-admin-despues.png");

        // Limpieza: se libera lo que dejó la captura
        await Backend.PatchAsync("reservations?estado=in.(pendiente,activa,excedida)", new { estado = "cancelada" });
        await Backend.PatchAsync("slots?estado_manual=not.is.null", new { estado_manual = (string?)null });
        await ctxU2.CloseAsync();
        await ctxA.CloseAsync();
        await ctx.CloseAsync();

    }
}
