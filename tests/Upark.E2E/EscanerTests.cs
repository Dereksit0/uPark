using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Upark.E2E;

// Módulo «Escanear QR» con cámara falsa que reproduce el QR firmado por el servidor.
public class EscanerTests : E2EBase
{
    [Fact]
    public async Task Escanear_el_qr_del_cajon_reservado_confirma_la_llegada()
    {
        var email = Backend.NuevoCorreo("scan");
        await Backend.CreateUserAsync(email, "Escaner E2E");

        // 1) Reservar A-06 desde la interfaz
        var ctx0 = await NuevoContextoAsync();
        var page0 = await ctx0.NewPageAsync();
        await LoginAsync(page0, email);
        await page0.GetByTestId("seccion-UMAD-Sección 1").ClickAsync();
        await page0.Locator("g[data-slot='A-06'][data-estado='libre']").ClickAsync();
        await page0.GetByTestId("reservar-cajon").ClickAsync();
        await page0.GetByTestId("confirmar-reserva").ClickAsync();
        await Expect(page0.GetByTestId("pase")).ToBeVisibleAsync();

        // 2) El token firmado lo genera solo el servidor; se "pega" en el video de la cámara falsa
        var slot = await Backend.SlotIdAsync("UMAD", "Sección 1", "A-06");
        var token = (await Backend.RpcAsync("slot_qr_token", new { p_slot = slot })).GetString()!;
        var navegador = await LanzarConCamaraAsync(token);
        var ctx = await navegador.NewContextAsync(new()
        {
            ViewportSize = new() { Width = 390, Height = 844 },
            Locale = "es-MX",
            Geolocation = new() { Latitude = 0, Longitude = 0, Accuracy = 5 },
            Permissions = new[] { "geolocation", "camera" },
        });
        var page = await ctx.NewPageAsync();
        await LoginAsync(page, email);
        await page.GetByRole(AriaRole.Link, new() { Name = "Escanear" }).First.ClickAsync();
        await page.GetByTestId("escanear-iniciar").ClickAsync();
        await Expect(page.GetByTestId("escanear-resultado")).ToBeVisibleAsync(new() { Timeout = 20000 });
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Es tu cajón" })).ToBeVisibleAsync();
        await page.GetByTestId("confirmar-llegada-qr").ClickAsync();
        await Expect(page.GetByTestId("escanear-listo")).ToBeVisibleAsync();
        await navegador.CloseAsync();
    }

    [Fact]
    public async Task Escanear_un_cajon_libre_sin_reserva_ofrece_reservarlo()
    {
        var email = Backend.NuevoCorreo("scan2");
        await Backend.CreateUserAsync(email, "Escaner Libre E2E");
        var slot = await Backend.SlotIdAsync("UMAD", "Sección 1", "A-07");
        var token = (await Backend.RpcAsync("slot_qr_token", new { p_slot = slot })).GetString()!;
        var navegador = await LanzarConCamaraAsync(token);
        var ctx = await navegador.NewContextAsync(new() { ViewportSize = new() { Width = 390, Height = 844 }, Locale = "es-MX", Permissions = new[] { "camera" } });
        var page = await ctx.NewPageAsync();
        await LoginAsync(page, email);
        await page.GotoAsync(Env.App + "/escanear");
        await page.GetByTestId("escanear-iniciar").ClickAsync();
        await Expect(page.GetByTestId("reservar-desde-qr")).ToBeVisibleAsync(new() { Timeout = 20000 });
        await navegador.CloseAsync();
    }
}
