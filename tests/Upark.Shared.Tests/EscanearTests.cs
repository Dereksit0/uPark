using Bunit;
using Upark.Core.Abstractions;
using Upark.Core.Models;
using Upark.Core.Rules;

namespace Upark.Shared.Tests;

public class EscanearTests : UparkTestBase
{
    private static string Token(Guid slot) => $"{slot}.1.{new string('a', 64)}";

    private async Task<IRenderedComponent<Upark.Shared.Pages.App.Escanear>> AbrirAsync()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Escanear>();
        c.Find("[data-testid=escanear-iniciar]").Click();
        c.WaitForAssertion(() => Assert.NotNull(Scanner.OnCode));
        return c;
    }

    [Fact]
    public async Task Al_abrir_no_enciende_la_camara_hasta_pulsar_el_boton()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Escanear>();
        Assert.Single(c.FindAll("h1"));
        Assert.NotEmpty(c.FindAll("[data-testid=escanear-iniciar]"));
        Assert.Empty(c.FindAll("[data-testid=visor-qr]"));
        Assert.Null(Scanner.OnCode);
        c.Find("[data-testid=escanear-iniciar]").Click();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=visor-qr]")));
    }

    [Fact]
    public async Task Detener_apaga_el_visor_y_vuelve_al_inicio()
    {
        var c = await AbrirAsync();
        c.Find("[data-testid=escanear-detener]").Click();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=escanear-iniciar]")));
        Assert.Empty(c.FindAll("[data-testid=visor-qr]"));
    }

    [Fact]
    public async Task Muestra_visor_con_h1_unico_y_linterna()
    {
        var c = await AbrirAsync();
        Assert.Single(c.FindAll("h1"));
        Assert.Contains("Escanear QR", c.Find("h1").TextContent);
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=linterna]")));
        c.Find("[data-testid=linterna]").Click();
        Assert.True(Scanner.TorchOn);
        Assert.Equal("true", c.Find("[data-testid=linterna]").GetAttribute("aria-pressed"));
    }

    [Fact]
    public async Task Sin_linterna_no_muestra_el_boton()
    {
        Scanner.Torch = false;
        var c = await AbrirAsync();
        await Task.Delay(100);
        Assert.Empty(c.FindAll("[data-testid=linterna]"));
    }

    [Fact]
    public async Task Vibra_al_leer_un_codigo()
    {
        var c = await AbrirAsync();
        await Scanner.OnCode!("https://otra-cosa.com");
        Assert.Equal(1, Scanner.Vibrations);
    }

    [Fact]
    public async Task Qr_que_no_es_de_upark_avisa_y_sigue_escaneando()
    {
        var c = await AbrirAsync();
        await Scanner.OnCode!("https://otra-cosa.com");
        c.WaitForAssertion(() => Assert.Contains("Ese QR no es de uPark", c.Markup));
        Assert.NotEmpty(c.FindAll("[data-testid=visor-qr]"));
    }

    [Fact]
    public async Task Cajon_libre_sin_reserva_ofrece_reservar()
    {
        var c = await AbrirAsync();
        await Scanner.OnCode!(Token(FakeApi.SlotA1));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=escanear-resultado]")));
        Assert.Equal("LibreParaReservar", c.Find("[data-testid=escanear-resultado]").GetAttribute("data-caso"));
        Assert.Contains("A-01", c.Markup);
        Assert.Contains("Libre", c.Markup);
        Assert.Contains("Disponibilidad según la app", c.Markup);
        Assert.Equal($"/reservar/{FakeApi.SlotA1}", c.Find("[data-testid=reservar-desde-qr]").GetAttribute("href"));
    }

    [Fact]
    public async Task Cajon_ocupado_sin_reserva_solo_informa()
    {
        var c = await AbrirAsync();
        await Scanner.OnCode!(Token(FakeApi.SlotA2));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=escanear-resultado]")));
        Assert.Equal("Info", c.Find("[data-testid=escanear-resultado]").GetAttribute("data-caso"));
        Assert.Contains("Ocupado hasta las 12:30 según la app", c.Markup);
        Assert.Empty(c.FindAll("[data-testid=reservar-desde-qr]"));
    }

    [Fact]
    public async Task Mi_cajon_reservado_confirma_llegada_con_gps_y_token()
    {
        var r = FakeApi.Res(Guid.NewGuid(), "pendiente", ClockSvc.Now.AddMinutes(-2)) with { SlotId = FakeApi.SlotA1, SlotCodigo = "A-01" };
        Api.Reservations.Add(r);
        var c = await AbrirAsync();
        var token = Token(FakeApi.SlotA1);
        await Scanner.OnCode!(token);
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=confirmar-llegada-qr]")));
        Assert.Equal("MiCajon", c.Find("[data-testid=escanear-resultado]").GetAttribute("data-caso"));
        Assert.Contains("Es tu cajón", c.Find("h1").TextContent);
        c.Find("[data-testid=confirmar-llegada-qr]").Click();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=escanear-listo]")));
        Assert.Contains($"llegada-qr:{token}", Api.Calls);
        Assert.Contains("Llegada confirmada", c.Find("h1").TextContent);
    }

    [Fact]
    public async Task Cajon_de_otra_reserva_dice_que_no_es_el_tuyo_y_no_llama_al_servidor()
    {
        var r = FakeApi.Res(Guid.NewGuid(), "pendiente", ClockSvc.Now.AddMinutes(-2));   // reserva en SlotA1 (B-14)
        Api.Reservations.Add(r);
        var c = await AbrirAsync();
        await Scanner.OnCode!(Token(FakeApi.SlotA2));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=escanear-resultado]")));
        Assert.Equal("CajonEquivocado", c.Find("[data-testid=escanear-resultado]").GetAttribute("data-caso"));
        Assert.Contains("Ese no es tu cajón", c.Find("h1").TextContent);
        Assert.Contains("tu reserva vigente es para el B-14", c.Markup);
        Assert.DoesNotContain(Api.Calls, x => x.StartsWith("llegada-qr"));
    }

    [Fact]
    public async Task Reserva_activa_en_este_cajon_ofrece_ya_me_fui()
    {
        var r = FakeApi.Res(Guid.NewGuid(), "activa", ClockSvc.Now.AddMinutes(-30)) with { SlotId = FakeApi.SlotA1 };
        Api.Reservations.Add(r);
        var c = await AbrirAsync();
        await Scanner.OnCode!(Token(FakeApi.SlotA1));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=escanear-resultado]")));
        Assert.Contains("Ya estás en este cajón", c.Find("h1").TextContent);
        Assert.Contains("Ya me fui", c.Markup);
    }

    [Fact]
    public async Task Error_de_ubicacion_del_servidor_se_explica()
    {
        var r = FakeApi.Res(Guid.NewGuid(), "pendiente", ClockSvc.Now.AddMinutes(-2)) with { SlotId = FakeApi.SlotA1, SlotCodigo = "A-01" };
        Api.Reservations.Add(r);
        Api.ArrivalThrows = new UparkException("fuera_del_estacionamiento");
        var c = await AbrirAsync();
        await Scanner.OnCode!(Token(FakeApi.SlotA1));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=confirmar-llegada-qr]")));
        c.Find("[data-testid=confirmar-llegada-qr]").Click();
        c.WaitForAssertion(() => Assert.Contains("No pudimos confirmar que estás en el estacionamiento", c.Markup));
    }

    [Fact]
    public async Task Sin_gps_pide_permiso_y_no_llama_al_servidor()
    {
        var r = FakeApi.Res(Guid.NewGuid(), "pendiente", ClockSvc.Now.AddMinutes(-2)) with { SlotId = FakeApi.SlotA1, SlotCodigo = "A-01" };
        Api.Reservations.Add(r);
        Location.Result = LocationResult.Fallo(LocationError.Denegada);
        var c = await AbrirAsync();
        await Scanner.OnCode!(Token(FakeApi.SlotA1));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=confirmar-llegada-qr]")));
        c.Find("[data-testid=confirmar-llegada-qr]").Click();
        c.WaitForAssertion(() => Assert.Contains("Necesitamos tu ubicación", c.Markup));
        Assert.DoesNotContain(Api.Calls, x => x.StartsWith("llegada-qr"));
    }

    [Fact]
    public async Task Camara_denegada_muestra_pantalla_de_permiso()
    {
        await SesionAsync();
        Scanner.Status = CameraStatus.Denegada;
        var c = RenderComponent<Upark.Shared.Pages.App.Escanear>();
        c.Find("[data-testid=escanear-iniciar]").Click();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=escanear-sin-camara]")));
        Assert.Contains("Necesitamos tu cámara", c.Find("h1").TextContent);
        Assert.Contains("No tomamos ni guardamos fotos", c.Markup);
    }

    [Fact]
    public async Task Camara_no_disponible_ofrece_escritura_manual_si_hay_reserva_pendiente()
    {
        Api.Reservations.Add(FakeApi.Res(Guid.NewGuid(), "pendiente", ClockSvc.Now.AddMinutes(-2)));
        await SesionAsync();
        Scanner.Status = CameraStatus.NoDisponible;
        var c = RenderComponent<Upark.Shared.Pages.App.Escanear>();
        c.Find("[data-testid=escanear-iniciar]").Click();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=escanear-sin-camara]")));
        Assert.Contains("No pudimos abrir la cámara", c.Find("h1").TextContent);
        Assert.Contains("Escribir el número del cajón", c.Markup);
    }

    [Fact]
    public async Task Escanear_otro_vuelve_al_visor()
    {
        var c = await AbrirAsync();
        await Scanner.OnCode!(Token(FakeApi.SlotA1));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=escanear-otro]")));
        c.Find("[data-testid=escanear-otro]").Click();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=visor-qr]")));
    }
}
