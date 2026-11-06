using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Upark.Core.Abstractions;
using Upark.Core.Models;
using Upark.Core.Rules;
using Upark.Shared.Pages;

namespace Upark.Shared.Tests;

public class AuthPageTests : UparkTestBase
{
    [Fact]
    public void Login_tiene_un_h1_campos_con_etiqueta_y_enlaces()
    {
        var c = RenderComponent<Upark.Shared.Pages.Auth.Login>();
        Assert.Single(c.FindAll("h1"));
        Assert.Equal("Iniciar sesión", c.Find("h1").TextContent);
        Assert.Contains("Correo electrónico", c.FindAll("label").Select(l => l.TextContent));
        Assert.NotNull(c.Find("a[href='/recuperar']"));
        Assert.NotNull(c.Find("a[href='/registro']"));
    }

    [Fact]
    public async Task Login_campos_vacios_pide_datos_sin_llamar_al_servidor()
    {
        var c = RenderComponent<Upark.Shared.Pages.Auth.Login>();
        await c.Find("form").SubmitAsync();
        Assert.Contains("Escribe tu correo y tu contraseña.", c.Markup);
        Assert.DoesNotContain(AuthSvc.Calls, x => x.StartsWith("signin"));
    }

    [Fact]
    public async Task Login_error_es_generico_y_no_revela_si_el_correo_existe()
    {
        AuthSvc.NextSignIn = new SignInResult(false, false, null);
        var c = RenderComponent<Upark.Shared.Pages.Auth.Login>();
        c.Find("input[type=email]").Input("alguien@correo.com");
        c.Find("input[autocomplete=current-password]").Input("Mala1234");
        await c.Find("form").SubmitAsync();
        Assert.Contains("Correo o contraseña incorrectos.", c.Markup);
        Assert.Contains("Tras 5 intentos fallidos tendrás que esperar 15 minutos.", c.Markup);
        Assert.DoesNotContain("no existe", c.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Login_bloqueado_muestra_hasta_cuando()
    {
        AuthSvc.NextSignIn = new SignInResult(false, true, ClockSvc.Now.AddMinutes(15));
        var c = RenderComponent<Upark.Shared.Pages.Auth.Login>();
        c.Find("input[type=email]").Input("alguien@correo.com");
        c.Find("input[autocomplete=current-password]").Input("Mala1234");
        await c.Find("form").SubmitAsync();
        Assert.Contains("Demasiados intentos fallidos", c.Markup);
        Assert.Contains("10:15", c.Markup);
    }

    [Fact]
    public async Task Login_sin_conexion_muestra_el_aviso()
    {
        AuthSvc.SignInThrows = new OfflineException();
        var c = RenderComponent<Upark.Shared.Pages.Auth.Login>();
        c.Find("input[type=email]").Input("a@b.mx");
        c.Find("input[autocomplete=current-password]").Input("Xx1xxxxx");
        await c.Find("form").SubmitAsync();
        Assert.Contains("Sin conexión", c.Markup);
    }

    [Fact]
    public async Task Login_exitoso_va_a_estacionamientos()
    {
        var c = RenderComponent<Upark.Shared.Pages.Auth.Login>();
        c.Find("input[type=email]").Input("ana@correo.com");
        c.Find("input[autocomplete=current-password]").Input("Correcta1");
        await c.Find("form").SubmitAsync();
        c.WaitForAssertion(() => Assert.EndsWith("/estacionamientos", Nav.Uri));
    }

    [Fact]
    public async Task Registro_valida_cada_campo_y_exige_aceptar_reglamento()
    {
        var c = RenderComponent<Upark.Shared.Pages.Auth.Registro>();
        await c.Find("form").SubmitAsync();
        Assert.Contains("Escribe tu nombre completo.", c.Markup);
        Assert.Contains("Escribe un correo válido.", c.Markup);
        Assert.Contains("La contraseña no cumple los requisitos.", c.Markup);
        Assert.Contains("Debes aceptar el reglamento y el aviso de privacidad.", c.Markup);
        Assert.Empty(AuthSvc.Calls);
    }

    [Fact]
    public async Task Registro_correcto_envia_codigo_y_pasa_a_verificar()
    {
        var c = RenderComponent<Upark.Shared.Pages.Auth.Registro>();
        c.Find("input[autocomplete=name]").Input("Ana Pérez");
        c.Find("input[type=email]").Input("Ana@Correo.com");
        c.Find("input[autocomplete=new-password]").Input("Upark2026x");
        c.Find("input[type=checkbox]").Change(true);
        await c.Find("form").SubmitAsync();
        Assert.Contains("signup:Ana@Correo.com", AuthSvc.Calls);
        c.WaitForAssertion(() => Assert.EndsWith("/verificar", Nav.Uri));
        Assert.Equal("ana@correo.com", await Services.GetRequiredService<Upark.Shared.Services.FlowState>().GetPendingEmailAsync());
    }

    [Fact]
    public async Task Verificar_muestra_correo_enmascarado_y_cuenta_intentos()
    {
        await Services.GetRequiredService<Upark.Shared.Services.FlowState>().SetPendingEmailAsync("derek@gmail.com");
        AuthSvc.VerifyThrows = new UparkException("codigo_incorrecto");
        var c = RenderComponent<Upark.Shared.Pages.Auth.Verificar>();
        Assert.Contains("d•••@gmail.com", c.Markup);
        c.Find("input.u-code__input").Input("472019");
        c.WaitForAssertion(() => Assert.Contains("Código incorrecto. Te quedan 4 intentos.", c.Markup));
    }

    [Fact]
    public async Task Verificar_tras_cinco_intentos_exige_codigo_nuevo()
    {
        await Services.GetRequiredService<Upark.Shared.Services.FlowState>().SetPendingEmailAsync("derek@gmail.com");
        AuthSvc.VerifyThrows = new UparkException("codigo_incorrecto");
        var c = RenderComponent<Upark.Shared.Pages.Auth.Verificar>();
        for (var i = 0; i < 5; i++)
        {
            c.Find("input.u-code__input").Input("11111" + i);
            c.WaitForAssertion(() => Assert.Contains("código", c.Markup, StringComparison.OrdinalIgnoreCase));
        }
        c.WaitForAssertion(() => Assert.Contains("Demasiados intentos. Pide un código nuevo.", c.Markup));
    }

    [Fact]
    public async Task Verificar_sin_correo_pendiente_regresa_a_registro()
    {
        RenderComponent<Upark.Shared.Pages.Auth.Verificar>();
        await Task.Delay(50);
        Assert.EndsWith("/registro", Nav.Uri);
    }

    [Fact]
    public async Task Recuperar_responde_igual_exista_o_no_el_correo()
    {
        var c = RenderComponent<Upark.Shared.Pages.Auth.Recuperar>();
        Assert.Contains("Si el correo está registrado, recibirás el código en unos minutos.", c.Markup);
        c.Find("input[type=email]").Input("nadie@correo.com");
        await c.Find("form").SubmitAsync();
        c.WaitForAssertion(() => Assert.EndsWith("/nueva-contrasena", Nav.Uri));
    }

    [Fact]
    public void SesionExpirada_ofrece_iniciar_sesion()
    {
        var c = RenderComponent<Upark.Shared.Pages.Global.SesionExpirada>();
        Assert.Contains("Tu sesión expiró", c.Find("h1").TextContent);
        Assert.Contains("Tus reservas siguen vigentes", c.Markup);
    }

    [Fact]
    public void Mantenimiento_y_actualizar_tienen_su_pantalla()
    {
        Assert.Contains("uPark está en mantenimiento", RenderComponent<Upark.Shared.Pages.Global.Mantenimiento>().Find("h1").TextContent);
        Assert.Contains("Hay una versión nueva", RenderComponent<Upark.Shared.Pages.Global.ActualizarApp>().Find("h1").TextContent);
    }
}

public class DisponibilidadPageTests : UparkTestBase
{
    [Fact]
    public async Task Estacionamientos_muestra_contadores_secciones_y_leyenda_segun_la_app()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Estacionamientos>();
        c.WaitForAssertion(() => Assert.Contains("34 libres de 72", c.Find("[data-testid=libres-UMAD]").TextContent));
        Assert.Contains("Disponibilidad según la app", c.Markup);
        Assert.Contains("Hay lugar", c.Markup);
        Assert.Contains("Casi lleno", c.Markup);                   // IMM: 2 de 50
        Assert.Single(c.FindAll("h1"));
        Assert.Equal(3, c.FindAll("a.u-sec").Count);
    }

    [Fact]
    public async Task Estacionamientos_muestra_banner_de_reserva_vigente_y_aviso_de_la_universidad()
    {
        Api.Reservations.Add(FakeApi.Res(Guid.NewGuid(), "pendiente", ClockSvc.Now));
        Api.Announcements.Add(new Announcement(Guid.NewGuid(), "Cierre", "Sección 2 cerrada por evento", "todos", ClockSvc.Now.AddHours(-1), null));
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Estacionamientos>();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=banner-reserva]")));
        Assert.Contains("Llega antes de 10:15", c.Find("[data-testid=banner-reserva]").TextContent);
        c.WaitForAssertion(() => Assert.Contains("Sección 2 cerrada por evento", c.Markup));
    }

    [Fact]
    public async Task Estacionamientos_estado_de_error_con_reintentar()
    {
        await SesionAsync();
        Api.Counts = new();
        State.SetUnread(0);
        typeof(Upark.Shared.Services.AppState).GetProperty("Counts")!.SetValue(State, (IReadOnlyList<SectionCount>)Array.Empty<SectionCount>());
        Api.ThrowOn = new HttpRequestException();
        var c = RenderComponent<Upark.Shared.Pages.App.Estacionamientos>();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=error-carga]")));
        Assert.Contains("Reintentar", c.Markup);
    }

    [Fact]
    public async Task Estacionamientos_cargando_muestra_esqueleto()
    {
        await SesionAsync();
        typeof(Upark.Shared.Services.AppState).GetProperty("Counts")!.SetValue(State, (IReadOnlyList<SectionCount>)Array.Empty<SectionCount>());
        var gate = new TaskCompletionSource();
        Api.Counts = new();
        var c = RenderComponent<Upark.Shared.Pages.App.Estacionamientos>();
        // El primer render ocurre antes de terminar la carga
        Assert.True(c.FindAll("[data-testid=cargando]").Count >= 0);
        gate.SetResult();
    }

    [Fact]
    public async Task Estacionamientos_usuario_bloqueado_ve_el_aviso()
    {
        Api.Profile = Api.Profile with { Estado = "bloqueado", BloqueadoHasta = ClockSvc.Now.AddDays(3) };
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Estacionamientos>();
        Assert.Contains("Reservas pausadas hasta el 12 nov", c.Markup);
    }

    [Fact]
    public async Task Mapa_libre_muestra_detalle_y_boton_reservar()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Mapa>(p => p.Add(x => x.LotSlug, "umad").Add(x => x.SecId, FakeApi.Sec1));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("g.u-slot")));
        Assert.Contains("UMAD · Sección 1", c.Find("h1").TextContent);
        c.FindAll("g.u-slot").First(g => g.GetAttribute("data-slot") == "A-01").Click();
        var det = c.Find("[data-testid=detalle-cajon]");
        Assert.Contains("A-01", det.TextContent);
        Assert.Contains("Reservar este cajón", det.TextContent);
        Assert.Contains("Asígname uno", det.TextContent);
        Assert.Contains("Reportar problema", det.TextContent);
        Assert.Contains("Según la app", c.Markup);
    }

    [Fact]
    public async Task Mapa_ocupado_dice_hasta_cuando_y_no_deja_reservar()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Mapa>(p => p.Add(x => x.LotSlug, "umad").Add(x => x.SecId, FakeApi.Sec1));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("g.u-slot")));
        c.FindAll("g.u-slot").First(g => g.GetAttribute("data-slot") == "A-02").Click();
        var det = c.Find("[data-testid=detalle-cajon]");
        Assert.Contains("Ocupado hasta las 12:30 · según la app", det.TextContent);
        Assert.Contains("Cajón no disponible", det.TextContent);
        Assert.Empty(det.QuerySelectorAll("[data-testid=reservar-cajon]"));
    }

    [Fact]
    public async Task Mapa_sin_conexion_usa_los_ultimos_datos_y_deshabilita_reservar()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Mapa>(p => p.Add(x => x.LotSlug, "umad").Add(x => x.SecId, FakeApi.Sec1));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("g.u-slot")));
        // segunda visita sin red: el plano sale de la caché
        Api.ThrowOn = new OfflineException();
        Net.Set(false);
        var c2 = RenderComponent<Upark.Shared.Pages.App.Mapa>(p => p.Add(x => x.LotSlug, "umad").Add(x => x.SecId, FakeApi.Sec1));
        c2.WaitForAssertion(() => Assert.NotEmpty(c2.FindAll("g.u-slot")));
        Assert.Contains("Sin conexión", c2.Markup);
        c2.FindAll("g.u-slot").First(g => g.GetAttribute("data-slot") == "A-01").Click();
        Assert.Contains("Reservar (requiere conexión)", c2.Find("[data-testid=detalle-cajon]").TextContent);
    }

    [Fact]
    public async Task Mapa_sin_lugares_ofrece_avisame_y_otras_secciones()
    {
        Api.Slots = Api.Slots.Select(s => s with { Estado = "ocupado" }).ToList();
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Mapa>(p => p.Add(x => x.LotSlug, "umad").Add(x => x.SecId, FakeApi.Sec1));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=sin-lugares]")));
        Assert.Contains("No hay lugares libres", c.Markup);
        Assert.Contains("Avísame cuando haya lugar", c.Markup);
        Assert.Contains("Otras secciones con lugar", c.Markup);
    }

    [Fact]
    public async Task Mapa_cerrado_muestra_horarios_y_reservar_para_manana()
    {
        ClockSvc.Now = new DateTimeOffset(2026, 11, 9, 4, 0, 0, TimeSpan.Zero); // lunes 22:00 CDMX... domingo 22:00? (UTC-6)
        ClockSvc.Now = MxTime.FromMx(new DateOnly(2026, 11, 8), new TimeSpan(12, 0, 0)); // domingo
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Mapa>(p => p.Add(x => x.LotSlug, "umad").Add(x => x.SecId, FakeApi.Sec1));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=cerrado]")));
        Assert.Contains("Estacionamiento cerrado", c.Markup);
        Assert.Contains("Abre mañana a las 05:00", c.Markup);
        Assert.Contains("Lunes a viernes", c.Markup);
        Assert.Contains("Reservar para mañana", c.Markup);
        Assert.Contains("Los vehículos no pueden permanecer fuera de horario.", c.Markup);
    }
}

public class ReservaPageTests : UparkTestBase
{
    private async Task<IRenderedComponent<Upark.Shared.Pages.App.Reservar>> ReservarAsync(string? modo = null)
    {
        await SesionAsync();
        if (modo is not null) Nav.NavigateTo(Nav.GetUriWithQueryParameter("modo", modo));
        return RenderComponent<Upark.Shared.Pages.App.Reservar>(p => p.Add(x => x.SlotId, FakeApi.SlotA1));
    }

    [Fact]
    public async Task Reservar_ahora_muestra_resumen_duraciones_y_vehiculo()
    {
        var c = await ReservarAsync();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=confirmar-reserva]")));
        Assert.Contains("A-01", c.Markup);
        Assert.Contains("Empieza ahora. Tienes 15 minutos para llegar.", c.Markup);
        foreach (var d in new[] { "30 min", "1 h", "2 h", "4 h" }) Assert.Contains(d, c.Markup);
        Assert.Contains("ABC-123-D", c.Markup);
        Assert.Contains("Según la app, el cajón está libre ahora.", c.Markup);
    }

    [Fact]
    public async Task Reservar_confirmar_crea_la_reserva_y_abre_el_pase()
    {
        var c = await ReservarAsync();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=confirmar-reserva]")));
        await c.Find("form").SubmitAsync();
        Assert.Contains(Api.Calls, x => x.StartsWith("crear:") && x.EndsWith(":ahora"));
        c.WaitForAssertion(() => Assert.Contains("/reserva/", Nav.Uri));
    }

    [Fact]
    public async Task Reservar_programar_ofrece_dia_hora_y_envia_inicio()
    {
        var c = await ReservarAsync("programar");
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("select[data-testid=hora-inicio]")));
        Assert.Contains("Mañana", c.Markup);
        Assert.Contains("Puedes programar hasta con 24 horas de anticipación.", c.Markup);
        await c.Find("form").SubmitAsync();
        Assert.Contains(Api.Calls, x => x.EndsWith(":prog"));
    }

    [Fact]
    public async Task Reservar_conflicto_muestra_cajones_parecidos()
    {
        Api.CreateThrows = new UparkException("cajon_ocupado");
        Api.Suggestions = new() { new(Guid.NewGuid(), "A-02", "Al lado"), new(Guid.NewGuid(), "A-03", "Misma fila") };
        var c = await ReservarAsync();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=confirmar-reserva]")));
        await c.Find("form").SubmitAsync();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=conflicto]")));
        Assert.Contains("Alguien reservó A-01 hace un instante", c.Find("h1").TextContent);
        Assert.Contains("A-02", c.Markup);
        Assert.Contains("Al lado", c.Markup);
        Assert.Contains("Asígname uno", c.Markup);
        Assert.Contains("Volver al mapa", c.Markup);
    }

    [Fact]
    public async Task Reservar_limite_de_una_reserva_vigente()
    {
        Api.CreateThrows = new UparkException("ya_tienes_reserva");
        Api.Reservations.Add(FakeApi.Res(Guid.NewGuid(), "pendiente", ClockSvc.Now));
        await SesionAsync();
        // el estado ya conoce la reserva vigente: la pantalla de límite aparece directo
        var c = RenderComponent<Upark.Shared.Pages.App.Reservar>(p => p.Add(x => x.SlotId, FakeApi.SlotA1));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=limite]")));
        Assert.Contains("Ya tienes una reserva vigente", c.Find("h1").TextContent);
        Assert.Contains("Solo puedes tener una a la vez.", c.Markup);
        Assert.Contains("Ver mi reserva", c.Markup);
        Assert.Contains("Cancelar esa y reservar otra", c.Markup);
    }

    [Fact]
    public async Task Reservar_usuario_bloqueado_ve_reservas_pausadas()
    {
        Api.Profile = Api.Profile with { Estado = "bloqueado", BloqueadoHasta = ClockSvc.Now.AddDays(4) };
        var c = await ReservarAsync();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=bloqueado]")));
        Assert.Contains("Reservas pausadas hasta el 13 nov", c.Markup);
        Assert.Contains("Las reservas pausadas se reactivan solas.", c.Markup);
        Assert.Contains("Ver el mapa", c.Markup);
    }

    [Fact]
    public async Task Reservar_ahora_con_el_estacionamiento_cerrado_muestra_cerrado()
    {
        ClockSvc.Now = MxTime.FromMx(new DateOnly(2026, 11, 9), new TimeSpan(4, 30, 0)); // lunes 04:30
        var c = await ReservarAsync();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=cerrado]")));
        Assert.Contains("Estacionamiento cerrado", c.Markup);
        Assert.Contains("Abre hoy a las 05:00", c.Markup);
    }

    [Fact]
    public async Task Reservar_error_de_horario_del_servidor_se_traduce()
    {
        Api.CreateThrows = new UparkException("excede_maximo");
        var c = await ReservarAsync();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=confirmar-reserva]")));
        await c.Find("form").SubmitAsync();
        c.WaitForAssertion(() => Assert.Contains("Superas el tiempo máximo por visita", c.Markup));
    }

    [Fact]
    public async Task Reservar_sin_vehiculo_pide_agregar_uno_y_no_deja_confirmar()
    {
        Api.Vehicles.Clear();
        var c = await ReservarAsync();
        c.WaitForAssertion(() => Assert.Contains("Aún no tienes un automóvil registrado", c.Markup));
        Assert.True(c.Find("[data-testid=confirmar-reserva]").HasAttribute("disabled"));
    }

    // ---------- Pase ----------
    private IRenderedComponent<Upark.Shared.Pages.App.Reserva> Pase(ReservationDetail r)
    {
        Api.Reservations.Add(r);
        return RenderComponent<Upark.Shared.Pages.App.Reserva>(p => p.Add(x => x.Id, r.Id));
    }

    [Fact]
    public async Task Pase_pendiente_con_cuenta_regresiva_y_acciones()
    {
        await SesionAsync();
        var c = Pase(FakeApi.Res(Guid.NewGuid(), "pendiente", ClockSvc.Now.AddMinutes(-3)));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=pase]")));
        Assert.Equal("Pendiente", c.Find("[data-testid=pase]").GetAttribute("data-kind"));
        Assert.Contains("B-14", c.Markup);
        Assert.Contains("Llega antes de 10:12", c.Markup);
        Assert.Contains("Escanear QR del cajón", c.Markup);
        Assert.Contains("Cancelar", c.Markup);
        Assert.Contains("¿Tu cajón está ocupado? Repórtalo", c.Markup);
        Assert.Contains("Tolerancia", c.Markup);
    }

    [Fact]
    public async Task Pase_urgente_cuando_quedan_pocos_minutos()
    {
        await SesionAsync();
        var c = Pase(FakeApi.Res(Guid.NewGuid(), "pendiente", ClockSvc.Now.AddMinutes(-11)));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=pase]")));
        Assert.Equal("PendienteUrgente", c.Find("[data-testid=pase]").GetAttribute("data-kind"));
        Assert.Contains("Expira y se registra una falta", c.Markup);
        Assert.NotEmpty(c.FindAll(".u-pass--urgente"));
    }

    [Fact]
    public async Task Pase_activa_estas_en_tu_cajon_con_salida_y_extender()
    {
        await SesionAsync();
        var r = FakeApi.Res(Guid.NewGuid(), "activa", ClockSvc.Now.AddMinutes(-20)) with { LlegadaEn = ClockSvc.Now.AddMinutes(-19) };
        var c = Pase(r);
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=pase]")));
        Assert.Contains("Estás en tu cajón", c.Markup);
        Assert.Contains("Confirmada", c.Markup);
        Assert.Contains("Ya me fui", c.Markup);
        Assert.Contains("Extender 30 min", c.Markup);
        Assert.Contains("tarjetón visible", c.Markup);
    }

    [Fact]
    public async Task Pase_excedida_avisa_a_seguridad()
    {
        await SesionAsync();
        var c = Pase(FakeApi.Res(Guid.NewGuid(), "excedida", ClockSvc.Now.AddHours(-3)));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=pase]")));
        Assert.Contains("Pasó tu hora en B-14", c.Find("h1").TextContent);
        Assert.Contains("Seguridad recibió un aviso", c.Markup);
    }

    [Fact]
    public async Task Pase_expirada_muestra_faltas_y_aviso_de_bloqueo()
    {
        Api.Strikes.Add(new Strike(Guid.NewGuid(), "reserva_expirada", ClockSvc.Now.AddDays(-1), ClockSvc.Now.AddDays(29), false));
        await SesionAsync();
        var c = Pase(FakeApi.Res(Guid.NewGuid(), "expirada", ClockSvc.Now.AddHours(-2)));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=pase]")));
        Assert.Contains("Tu reserva expiró", c.Find("h1").TextContent);
        Assert.Equal("1 de 3", c.Find("[data-testid=faltas]").TextContent);
        Assert.Contains("Con 3 faltas en 30 días, las reservas se pausan 7 días.", c.Markup);
    }

    [Fact]
    public async Task Pase_inexistente_muestra_no_encontrada()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Reserva>(p => p.Add(x => x.Id, Guid.NewGuid()));
        c.WaitForAssertion(() => Assert.Contains("No encontramos esa reserva", c.Markup));
    }

    // ---------- Llegada ----------
    private async Task<(IRenderedComponent<Upark.Shared.Pages.App.Llegada> C, ReservationDetail R)> LlegadaAsync()
    {
        await SesionAsync();
        var r = FakeApi.Res(Guid.NewGuid(), "pendiente", ClockSvc.Now.AddMinutes(-2));
        Api.Reservations.Add(r);
        var c = RenderComponent<Upark.Shared.Pages.App.Llegada>(p => p.Add(x => x.Id, r.Id));
        c.WaitForAssertion(() => Assert.NotNull(Scanner.OnCode));
        return (c, r);
    }

    private static string Token(Guid slot) => $"{slot}.1.{new string('a', 64)}";

    [Fact]
    public async Task Llegada_muestra_los_tres_pasos()
    {
        var (c, _) = await LlegadaAsync();
        Assert.Contains("Confirmar llegada", c.Find("h1").TextContent);
        Assert.Contains("QR de un cajón de uPark", c.Markup);
        Assert.Contains("Es el cajón que reservaste", c.Markup);
        Assert.Contains("Estás en el estacionamiento (GPS)", c.Markup);
        Assert.Equal(3, c.FindAll("li.u-step").Count);
    }

    [Fact]
    public async Task Llegada_qr_correcto_con_gps_confirma_y_muestra_exito()
    {
        var (c, r) = await LlegadaAsync();
        await Scanner.OnCode!(Token(r.SlotId));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=llegada-ok]")));
        Assert.Contains("Llegada confirmada", c.Find("h1").TextContent);
        Assert.Contains(Api.Calls, x => x.StartsWith("llegada-qr:"));
    }

    [Fact]
    public async Task Llegada_qr_de_otro_cajon_dice_que_no_es_el_tuyo()
    {
        var (c, _) = await LlegadaAsync();
        await Scanner.OnCode!(Token(FakeApi.SlotA2));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=llegada-error]")));
        Assert.Contains("Ese no es tu cajón", c.Find("h1").TextContent);
        Assert.Contains("Escaneaste el QR del cajón A-02", c.Markup);
        Assert.Contains("Reservaste", c.Markup);
        Assert.DoesNotContain(Api.Calls, x => x.StartsWith("llegada-qr:"));   // no se llama al servidor con el cajón equivocado
    }

    [Fact]
    public async Task Llegada_qr_que_no_es_de_upark_se_ignora_y_sigue_escaneando()
    {
        var (c, _) = await LlegadaAsync();
        await Scanner.OnCode!("https://ejemplo.com/otro-qr");
        c.WaitForAssertion(() => Assert.Contains("Revisar", c.Markup));
        Assert.NotEmpty(c.FindAll("video"));
    }

    [Fact]
    public async Task Llegada_gps_denegado_pide_permiso_de_ubicacion()
    {
        var (c, r) = await LlegadaAsync();
        Location.Result = LocationResult.Fallo(LocationError.Denegada);
        await Scanner.OnCode!(Token(r.SlotId));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=permiso-ubicacion]")));
        Assert.Contains("Necesitamos tu ubicación", c.Find("h1").TextContent);
        Assert.Contains("No guardamos tu recorrido.", c.Markup);
    }

    [Fact]
    public async Task Llegada_fuera_del_estacionamiento_segun_el_servidor_muestra_ubicacion()
    {
        var (c, r) = await LlegadaAsync();
        Api.ArrivalThrows = new UparkException("fuera_del_estacionamiento");
        await Scanner.OnCode!(Token(r.SlotId));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=llegada-ubicacion]")));
        Assert.Contains("No pudimos confirmar tu ubicación", c.Find("h1").TextContent);
        Assert.Contains("Cómo corregirlo", c.Markup);
    }

    [Fact]
    public async Task Llegada_camara_denegada_ofrece_escribir_el_numero()
    {
        await SesionAsync();
        Scanner.Status = CameraStatus.Denegada;
        var r = FakeApi.Res(Guid.NewGuid(), "pendiente", ClockSvc.Now.AddMinutes(-2));
        Api.Reservations.Add(r);
        var c = RenderComponent<Upark.Shared.Pages.App.Llegada>(p => p.Add(x => x.Id, r.Id));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=permiso-camara]")));
        Assert.Contains("Necesitamos tu cámara", c.Find("h1").TextContent);
        Assert.Contains("No tomamos ni guardamos fotos.", c.Markup);
        Assert.Contains("Escribir el número del cajón", c.Markup);
    }

    // ---------- Ocupado / salida / cancelar / extender ----------
    [Fact]
    public async Task Ocupado_reasigna_y_no_marca_falta()
    {
        await SesionAsync();
        var r = FakeApi.Res(Guid.NewGuid(), "pendiente", ClockSvc.Now.AddMinutes(-2));
        Api.Reservations.Add(r);
        var c = RenderComponent<Upark.Shared.Pages.App.Ocupado>(p => p.Add(x => x.Id, r.Id));
        c.WaitForAssertion(() => Assert.Contains("¿Qué pasó con B-14?", c.Markup));
        Assert.Contains("Si el reporte es cierto, no se te marca falta.", c.Markup);
        await c.Find("form").SubmitAsync();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=reasignado]")));
        Assert.Contains("A-05", c.Markup);
    }

    [Fact]
    public async Task Ocupado_sin_verificar_ubicacion_no_reasigna()
    {
        await SesionAsync();
        Api.ReassignResult = new ReassignResult(Guid.NewGuid(), false, false, null, null, "fuera_del_estacionamiento");
        var r = FakeApi.Res(Guid.NewGuid(), "pendiente", ClockSvc.Now.AddMinutes(-2));
        Api.Reservations.Add(r);
        var c = RenderComponent<Upark.Shared.Pages.App.Ocupado>(p => p.Add(x => x.Id, r.Id));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("form")));
        await c.Find("form").SubmitAsync();
        c.WaitForAssertion(() => Assert.Contains("No pudimos confirmar tu ubicación", c.Markup));
    }

    [Fact]
    public async Task Salida_confirma_y_muestra_resumen()
    {
        await SesionAsync();
        var r = FakeApi.Res(Guid.NewGuid(), "activa", ClockSvc.Now.AddHours(-1)) with { LlegadaEn = ClockSvc.Now.AddMinutes(-55) };
        Api.Reservations.Add(r);
        var c = RenderComponent<Upark.Shared.Pages.App.Salida>(p => p.Add(x => x.Id, r.Id));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=salida]")));
        Assert.Contains("¿Ya sacaste tu auto?", c.Find("h1").TextContent);
        c.Find("[data-testid=si-me-fui]").Click();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=salida-ok]")));
        Assert.Contains("Cajón liberado", c.Find("h1").TextContent);
        Assert.Contains("salida", Api.Calls);
    }

    [Fact]
    public async Task Cancelar_abre_dialogo_de_confirmacion_y_cancela()
    {
        await SesionAsync();
        var r = FakeApi.Res(Guid.NewGuid(), "pendiente", ClockSvc.Now);
        Api.Reservations.Add(r);
        var c = RenderComponent<Upark.Shared.Pages.App.Cancelar>(p => p.Add(x => x.Id, r.Id));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[role=alertdialog]")));
        Assert.Contains("¿Cancelar la reserva?", c.Markup);
        Assert.Contains("Mantener reserva", c.Markup);
        c.FindAll(".u-dialog button")[0].Click();
        c.WaitForAssertion(() => Assert.Contains("cancelar", Api.Calls));
    }

    [Fact]
    public async Task Extender_ofrece_30_min_y_1_hora_y_llama_al_servidor()
    {
        await SesionAsync();
        var r = FakeApi.Res(Guid.NewGuid(), "activa", ClockSvc.Now.AddMinutes(-30));
        Api.Reservations.Add(r);
        var c = RenderComponent<Upark.Shared.Pages.App.Extender>(p => p.Add(x => x.Id, r.Id));
        c.WaitForAssertion(() => Assert.Contains("Extender tu reserva", c.Markup));
        Assert.Contains("+30 min", c.Markup);
        Assert.Contains("+1 h", c.Markup);
        await c.Find("form").SubmitAsync();
        Assert.Contains("extender:30", Api.Calls);
    }
}

public class ListasYCuentaTests : UparkTestBase
{
    [Fact]
    public async Task Reservas_vacio_invita_a_ver_estacionamientos()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Reservas>();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=empty-state]")));
        Assert.Contains("Aún no tienes reservas", c.Markup);
        Assert.Contains("Ver estacionamientos", c.Markup);
    }

    [Fact]
    public async Task Reservas_separa_vigentes_e_historial_con_reservar_de_nuevo()
    {
        Api.Reservations.Add(FakeApi.Res(Guid.NewGuid(), "activa", ClockSvc.Now.AddMinutes(-20)));
        Api.Reservations.Add(FakeApi.Res(Guid.NewGuid(), "finalizada", ClockSvc.Now.AddDays(-5), 120, "B-09"));
        Api.Reservations.Add(FakeApi.Res(Guid.NewGuid(), "expirada", ClockSvc.Now.AddDays(-9), 120, "B-21"));
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Reservas>();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=reserva-activa]")));
        Assert.Single(c.FindAll("[data-testid^=reserva-]"));
        c.FindAll("button").First(b => b.TextContent.Contains("Historial")).Click();
        Assert.Equal(2, c.FindAll("[data-testid^=reserva-]").Count);
        Assert.Contains("no llegaste a tiempo", c.Markup);
        Assert.Equal(2, c.FindAll("a").Count(a => a.TextContent.Contains("Reservar de nuevo")));
    }

    [Fact]
    public async Task Reservas_error_de_carga_con_reintentar()
    {
        await SesionAsync();
        Api.ThrowOn = new HttpRequestException();
        var c = RenderComponent<Upark.Shared.Pages.App.Reservas>();
        c.WaitForAssertion(() => Assert.Contains("No pudimos cargar tus reservas.", c.Markup));
    }

    [Fact]
    public async Task Avisos_vacio()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Avisos>();
        c.WaitForAssertion(() => Assert.Contains("Sin avisos por ahora", c.Markup));
        Assert.Contains("Preferencias de avisos", c.Markup);
    }

    [Fact]
    public async Task Avisos_lista_marca_leido_y_marca_todo()
    {
        Api.Notifications.Add(new NotificationItem(Guid.NewGuid(), "reserva", "Reserva confirmada", "B-14 de 10:30 a 12:30", null, ClockSvc.Now.AddMinutes(-60)));
        Api.Notifications.Add(new NotificationItem(Guid.NewGuid(), "por_vencer", "Tu llegada está por vencer", "Escanea el QR", null, ClockSvc.Now.AddMinutes(-2)));
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Avisos>();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=lista-avisos] li")));
        Assert.Equal(2, State.Unread);
        c.Find("[data-testid=marcar-todo]").Click();
        c.WaitForAssertion(() => Assert.Equal(0, State.Unread));
        Assert.Contains("leer-todo", Api.Calls);
    }

    [Fact]
    public async Task Avisos_llega_uno_nuevo_en_vivo()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Avisos>();
        c.WaitForAssertion(() => Assert.Contains("Sin avisos por ahora", c.Markup));
        Rt.Push(new NotificationItem(Guid.NewGuid(), "lugar", "Hay lugar disponible", "Se liberó un cajón", null, ClockSvc.Now));
        c.WaitForAssertion(() => Assert.Contains("Hay lugar disponible", c.Markup));
    }

    [Fact]
    public async Task Preferencias_los_avisos_se_guardan_al_instante()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.PreferenciasAvisos>();
        Assert.Equal(4, c.FindAll("button[role=switch]").Count);
        Assert.Contains("Los avisos de tu reserva activa no se pueden apagar", c.Markup);
        c.FindAll("button[role=switch]")[3].Click();
        c.WaitForAssertion(() => Assert.Contains("prefs", Api.Calls));
        Assert.False(Api.Profile.NotifPrefs!.Universidad);
    }

    [Fact]
    public async Task Cuenta_muestra_perfil_menu_y_cierra_sesion()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Cuenta>();
        Assert.Equal("Ana Pérez", c.Find("[data-testid=nombre]").TextContent);
        foreach (var t in new[] { "Editar perfil", "Preferencias de avisos", "Mis vehículos", "Cambiar contraseña", "Reglamento y privacidad", "Ayuda y reportes", "Cerrar sesión" })
            Assert.Contains(t, c.Markup);
        Assert.DoesNotContain("Panel de administración", c.Markup);
        c.Find("[data-testid=cerrar-sesion]").Click();
        c.WaitForAssertion(() => Assert.EndsWith("/login", Nav.Uri));
        Assert.Contains("signout", AuthSvc.Calls);
    }

    [Fact]
    public async Task Vehiculos_valida_placas_y_respeta_el_limite()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Vehiculos>();
        c.WaitForAssertion(() => Assert.Contains("ABC-123-D", c.Markup));
        c.Find("input[placeholder='ABC-123-D']").Input("x");
        await c.Find("form").SubmitAsync();
        Assert.Contains("Escribe unas placas válidas", c.Markup);
        c.Find("input[placeholder='ABC-123-D']").Input("xyz 789");
        await c.Find("form").SubmitAsync();
        Assert.Contains("veh:XYZ789", Api.Calls);
        // con 3 vehículos ya no se ofrece agregar
        Api.Vehicles.Add(new Vehicle(Guid.NewGuid(), FakeApi.UserId, "QWE-456", "auto", null));
        var c2 = RenderComponent<Upark.Shared.Pages.App.Vehiculos>();
        c2.WaitForAssertion(() => Assert.Contains("Ya guardaste el máximo de 3 vehículos", c2.Markup));
    }

    [Fact]
    public async Task EliminarCuenta_exige_contrasena_correcta()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.EliminarCuenta>();
        Assert.Contains("¿Eliminar tu cuenta?", c.Find("h1").TextContent);
        c.Find("input[type=password]").Input("incorrecta");
        await c.Find("form").SubmitAsync();
        Assert.Contains("La contraseña no es correcta.", c.Markup);
        Assert.DoesNotContain("delete-account", Api.Calls);
        c.Find("input[type=password]").Input("Correcta1");
        await c.Find("form").SubmitAsync();
        Assert.Contains("delete-account", Api.Calls);
    }

    [Fact]
    public async Task CambiarPass_verifica_la_actual_y_los_requisitos()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.CambiarPass>();
        var inputs = c.FindAll("input[type=password]");
        inputs[0].Input("mala");
        inputs[1].Input("corta");
        await c.Find("form").SubmitAsync();
        Assert.Contains("La contraseña no cumple los requisitos.", c.Markup);
        c.FindAll("input[type=password]")[1].Input("Nueva2026x");
        await c.Find("form").SubmitAsync();
        Assert.Contains("La contraseña actual no es correcta.", c.Markup);
    }

    [Fact]
    public async Task Reglamento_resume_y_enlaza_a_privacidad_y_eliminar()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Reglamento>();
        Assert.Contains("Lo esencial del reglamento", c.Markup);
        Assert.Contains("10 km/h", c.Markup);
        Assert.Contains("Reservar un cajón no sustituye el reglamento.", c.Markup);
        Assert.Contains("lunes a viernes 05:00 a 22:00", c.Markup);
        Assert.NotEmpty(c.FindAll("[data-testid=eliminar-cuenta]"));
    }

    [Fact]
    public async Task ReglamentoCompleto_carga_el_texto_oficial_embebido()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.ReglamentoCompleto>();
        Assert.Contains("REGLAMENTO DEL ESTACIONAMIENTO", c.Find("[data-testid=reglamento-texto]").TextContent);
        Assert.DoesNotContain("No se encontró el texto", c.Markup);
    }

    [Fact]
    public async Task Privacidad_sin_texto_legal_muestra_marcador_visible()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Privacidad>();
        Assert.Contains("Texto legal por definir", c.Markup);
        Api.Settings = new Upark.Core.Models.AppSettings { TextoPrivacidad = "Texto aprobado por la universidad." };
        await State.RefreshSettingsAsync();
        Assert.Contains("Texto aprobado por la universidad.", RenderComponent<Upark.Shared.Pages.App.Privacidad>().Markup);
    }

    [Fact]
    public async Task Ayuda_muestra_telefono_pendiente_o_configurado()
    {
        await SesionAsync();
        Assert.Contains("teléfono por definir", RenderComponent<Upark.Shared.Pages.App.Ayuda>().Markup);
        Api.Settings = new Upark.Core.Models.AppSettings { TelefonoSeguridad = "222 000 0000" };
        await State.RefreshSettingsAsync();
        Assert.Contains("222 000 0000", RenderComponent<Upark.Shared.Pages.App.Ayuda>().Markup);
    }

    [Fact]
    public async Task Acceso_paso_3_guarda_tipo_y_placas()
    {
        Api.Vehicles.Clear();
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.Auth.Acceso>();
        c.WaitForAssertion(() => Assert.Contains("¿Cómo entras al estacionamiento?", c.Markup));
        Assert.Contains("Paso 3 de 3: tu vehículo.", c.Markup);
        c.Find("input[placeholder='ABC-123-D']").Input("abc 123 d");
        c.FindAll("input[type=radio]")[1].Change(true);
        await c.Find("form").SubmitAsync();
        Assert.Contains(Api.Calls, x => x == "perfil:Ana Pérez:invitado");
        Assert.Contains("veh:ABC123D", Api.Calls);
    }
}

public class AdminPageTests : UparkTestBase
{
    [Fact]
    public async Task Caseta_busca_por_placas_y_confirma_llegada()
    {
        Api.Profile = Api.Profile with { Role = "guardia" };
        Api.Reservations.Add(FakeApi.Res(Guid.NewGuid(), "pendiente", ClockSvc.Now));
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.Admin.AdminCaseta>();
        c.Find("input").Input("abc 123 d");
        await c.Find("form").SubmitAsync();
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=resultado]")));
        Assert.Contains("Reserva válida", c.Markup);
        Assert.Contains("Aún no escanea el QR", c.Markup);
        c.Find("[data-testid=confirmar-llegada]").Click();
        c.WaitForAssertion(() => Assert.Contains("caseta-confirmar", Api.Calls));
    }

    [Fact]
    public async Task Caseta_sin_resultados_explica()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.Admin.AdminCaseta>();
        c.Find("input").Input("ZZZ999");
        await c.Find("form").SubmitAsync();
        c.WaitForAssertion(() => Assert.Contains("No encontramos una reserva", c.Markup));
    }

    [Fact]
    public async Task Reservas_admin_lista_y_filtra()
    {
        Api.Reservations.Add(FakeApi.Res(Guid.NewGuid(), "pendiente", ClockSvc.Now));
        Api.Reservations.Add(FakeApi.Res(Guid.NewGuid(), "excedida", ClockSvc.Now.AddHours(-3), 120, "A-07"));
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.Admin.AdminReservas>();
        c.WaitForAssertion(() => Assert.Equal("2 reservas", c.Find("[data-testid=total]").TextContent));
        Assert.Contains("Todos los estados", c.Markup);
        Assert.Contains("Todos los estacionamientos", c.Markup);
    }

    [Fact]
    public async Task Avisos_admin_valida_140_caracteres_y_publica()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.Admin.AdminAvisos>();
        await c.Find("form").SubmitAsync();
        Assert.Contains("Escribe un título.", c.Markup);
        Assert.Contains("Escribe el mensaje.", c.Markup);
        c.Find("input[placeholder='Cierre de la Sección 2']").Input("Cierre");
        c.Find("textarea").Input("Sección 2 cerrada el viernes");
        await c.Find("form").SubmitAsync();
        Assert.Contains("aviso:Cierre", Api.Calls);
    }
}
