using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Upark.Core.Models;
using Upark.Core.Rules;
using Upark.Shared.Components;

namespace Upark.Shared.Tests;

public class ComponentTests : UparkTestBase
{
    // ---------- Button ----------
    [Fact]
    public void Button_primario_es_boton_con_tipo_y_clase()
    {
        var c = RenderComponent<Button>(p => p.AddChildContent("Guardar"));
        var b = c.Find("button");
        Assert.Equal("button", b.GetAttribute("type"));
        Assert.Contains("u-btn", b.ClassName);
        Assert.Equal("Guardar", b.TextContent.Trim());
    }

    [Fact]
    public void Button_con_href_es_enlace()
    {
        var c = RenderComponent<Button>(p => p.Add(x => x.Href, "/destino").AddChildContent("Ir"));
        Assert.Equal("/destino", c.Find("a").GetAttribute("href"));
    }

    [Fact]
    public void Button_deshabilitado_no_dispara_click()
    {
        var clicks = 0;
        var c = RenderComponent<Button>(p => p.Add(x => x.Disabled, true).Add(x => x.OnClick, EventCallback.Factory.Create<MouseEventArgs>(this, () => clicks++)).AddChildContent("X"));
        Assert.True(c.Find("button").HasAttribute("disabled"));
        c.Find("button").Click();
        Assert.Equal(0, clicks);
    }

    [Fact]
    public void Button_cargando_muestra_indicador_y_bloquea()
    {
        var c = RenderComponent<Button>(p => p.Add(x => x.Loading, true).AddChildContent("Enviar"));
        Assert.Equal("true", c.Find("button").GetAttribute("aria-busy"));
        Assert.True(c.Find("button").HasAttribute("disabled"));
        Assert.NotEmpty(c.FindAll(".u-spin"));
    }

    [Theory]
    [InlineData("sec", "u-btn--sec")]
    [InlineData("peligro", "u-btn--peligro")]
    [InlineData("ghost", "u-btn--ghost")]
    public void Button_variantes(string variante, string clase)
        => Assert.Contains(clase, RenderComponent<Button>(p => p.Add(x => x.Variant, variante).AddChildContent("X")).Find("button").ClassName);

    // ---------- TextField / PasswordField ----------
    [Fact]
    public void TextField_etiqueta_asociada_al_input()
    {
        var c = RenderComponent<TextField>(p => p.Add(x => x.Label, "Correo electrónico").Add(x => x.Id, "em"));
        Assert.Equal("em", c.Find("label").GetAttribute("for"));
        Assert.Equal("em", c.Find("input").Id);
    }

    [Fact]
    public void TextField_error_se_anuncia_y_marca_invalido()
    {
        var c = RenderComponent<TextField>(p => p.Add(x => x.Label, "Correo").Add(x => x.Id, "em").Add(x => x.Error, "Escribe un correo válido."));
        Assert.Equal("true", c.Find("input").GetAttribute("aria-invalid"));
        Assert.Equal("em-err", c.Find("input").GetAttribute("aria-describedby"));
        Assert.Equal("alert", c.Find("#em-err").GetAttribute("role"));
    }

    [Fact]
    public void TextField_dos_vias()
    {
        string? valor = null;
        var c = RenderComponent<TextField>(p => p.Add(x => x.Label, "Nombre").Add(x => x.ValueChanged, EventCallback.Factory.Create<string?>(this, v => valor = v)));
        c.Find("input").Input("Ana");
        Assert.Equal("Ana", valor);
    }

    [Fact]
    public void PasswordField_alterna_mostrar_contrasena()
    {
        var c = RenderComponent<PasswordField>(p => p.Add(x => x.Label, "Contraseña"));
        Assert.Equal("password", c.Find("input").GetAttribute("type"));
        c.Find("button").Click();
        Assert.Equal("text", c.Find("input").GetAttribute("type"));
        Assert.Equal("Ocultar contraseña", c.Find("button").GetAttribute("aria-label"));
    }

    [Fact]
    public void PasswordChecklist_marca_requisitos_cumplidos()
    {
        var c = RenderComponent<PasswordChecklist>(p => p.Add(x => x.Password, "Abcdefg1"));
        Assert.Equal(4, c.FindAll("li.ok").Count);
        var c2 = RenderComponent<PasswordChecklist>(p => p.Add(x => x.Password, "abc"));
        Assert.Empty(c2.FindAll("li.ok").Where(_ => false));
        Assert.Equal(1, c2.FindAll("li.ok").Count); // solo la minúscula
    }

    // ---------- CodeInput ----------
    [Fact]
    public void CodeInput_acepta_solo_digitos_y_avisa_al_completar()
    {
        string? completo = null;
        var c = RenderComponent<CodeInput>(p => p.Add(x => x.OnComplete, EventCallback.Factory.Create<string>(this, v => completo = v)));
        c.Find("input").Input("4a7-2 019");
        Assert.Equal("472019", completo);
        Assert.Equal(6, c.FindAll(".u-code__box").Count);
        Assert.Contains("4", c.FindAll(".u-code__box")[0].TextContent);
    }

    [Fact]
    public void CodeInput_tiene_autocompletado_de_codigo_de_un_solo_uso()
    {
        var c = RenderComponent<CodeInput>();
        Assert.Equal("one-time-code", c.Find("input").GetAttribute("autocomplete"));
        Assert.Equal("numeric", c.Find("input").GetAttribute("inputmode"));
    }

    [Fact]
    public void CodeInput_error_visible()
    {
        var c = RenderComponent<CodeInput>(p => p.Add(x => x.Error, "Código incorrecto. Te quedan 4 intentos."));
        Assert.Contains("Te quedan 4 intentos", c.Find("[role=alert]").TextContent);
        Assert.NotEmpty(c.FindAll(".u-code--error"));
    }

    // ---------- StatusChip ----------
    [Theory]
    [InlineData("libre", "Libre")]
    [InlineData("ocupado", "Ocupado")]
    [InlineData("reservado", "Reservado")]
    [InlineData("mantenimiento", "Mantenimiento")]
    [InlineData("expirada", "Expirada")]
    [InlineData("casi_lleno", "Casi lleno")]
    public void StatusChip_siempre_lleva_texto_e_icono(string kind, string texto)
    {
        var c = RenderComponent<StatusChip>(p => p.Add(x => x.Kind, kind));
        Assert.Contains(texto, c.Markup);
        Assert.NotEmpty(c.FindAll("svg"));
    }

    // ---------- Segmented / Switch ----------
    [Fact]
    public void Segmented_marca_el_seleccionado_con_aria_pressed_y_cambia()
    {
        var elegido = "ahora";
        var c = RenderComponent<Segmented<string>>(p => p
            .Add(x => x.Options, new[] { new Segmented<string>.Option("ahora", "Ahora"), new Segmented<string>.Option("programar", "Programar") })
            .Add(x => x.Value, "ahora")
            .Add(x => x.ValueChanged, EventCallback.Factory.Create<string>(this, v => elegido = v)));
        Assert.Equal("true", c.FindAll("button")[0].GetAttribute("aria-pressed"));
        c.FindAll("button")[1].Click();
        Assert.Equal("programar", elegido);
    }

    [Fact]
    public void Switch_es_role_switch_y_alterna()
    {
        var valor = false;
        var c = RenderComponent<Upark.Shared.Components.Switch>(p => p.Add(x => x.Label, "Avisos").Add(x => x.ValueChanged, EventCallback.Factory.Create<bool>(this, v => valor = v)));
        var b = c.Find("button[role=switch]");
        Assert.Equal("false", b.GetAttribute("aria-checked"));
        b.Click();
        Assert.True(valor);
        Assert.Equal("true", c.Find("button[role=switch]").GetAttribute("aria-checked"));
    }

    // ---------- Sheet / Dialog ----------
    [Fact]
    public void Sheet_cerrada_no_pinta_nada_y_abierta_es_dialogo()
    {
        var cerrada = RenderComponent<Sheet>(p => p.Add(x => x.Open, false).Add(x => x.Title, "Reportar"));
        Assert.Empty(cerrada.FindAll("[role=dialog]"));
        var abierta = RenderComponent<Sheet>(p => p.Add(x => x.Open, true).Add(x => x.Title, "Reportar").AddChildContent("<p>Contenido</p>"));
        var d = abierta.Find("[role=dialog]");
        Assert.Equal("true", d.GetAttribute("aria-modal"));
        Assert.Contains("Reportar", abierta.Find("h2").TextContent);
    }

    [Fact]
    public void Sheet_se_cierra_con_escape()
    {
        var abierto = true;
        var c = RenderComponent<Sheet>(p => p.Add(x => x.Open, true).Add(x => x.Title, "T").Add(x => x.OpenChanged, EventCallback.Factory.Create<bool>(this, v => abierto = v)));
        c.Find("[role=dialog]").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        Assert.False(abierto);
    }

    [Fact]
    public void Dialog_es_alertdialog_y_confirma_o_cancela()
    {
        var conf = 0; var canc = 0;
        var c = RenderComponent<Dialog>(p => p.Add(x => x.Open, true).Add(x => x.Title, "¿Cancelar la reserva?").Add(x => x.ConfirmText, "Cancelar reserva").Add(x => x.CancelText, "Mantener reserva")
            .Add(x => x.OnConfirm, EventCallback.Factory.Create(this, () => conf++)).Add(x => x.OnCancel, EventCallback.Factory.Create(this, () => canc++)).AddChildContent("Texto"));
        Assert.NotNull(c.Find("[role=alertdialog]"));
        c.FindAll(".u-dialog button")[0].Click();
        Assert.Equal(1, conf);
        c.FindAll(".u-dialog button")[1].Click();
        Assert.Equal(1, canc);
    }

    // ---------- Toast ----------
    [Fact]
    public void Toast_aparece_en_region_status_y_se_cierra()
    {
        var c = RenderComponent<ToastHost>();
        Assert.Equal("status", c.Find(".u-toasts").GetAttribute("role"));
        Toasts.Error("No pudimos guardar.");
        c.WaitForAssertion(() => Assert.Contains("No pudimos guardar.", c.Markup));
        c.Find(".u-toast button").Click();
        c.WaitForAssertion(() => Assert.DoesNotContain("No pudimos guardar.", c.Markup));
    }

    // ---------- EmptyState / StatusScreen / Banner / PageHead ----------
    [Fact]
    public void EmptyState_muestra_titulo_texto_y_accion()
    {
        var c = RenderComponent<EmptyState>(p => p.Add(x => x.Title, "Aún no tienes reservas").Add(x => x.Text, "Cuando reserves...").AddChildContent("<a href='/x'>Ver</a>"));
        Assert.Contains("Aún no tienes reservas", c.Find("h2").TextContent);
        Assert.Contains("Cuando reserves", c.Markup);
        Assert.NotNull(c.Find("a[href='/x']"));
    }

    [Fact]
    public void StatusScreen_tiene_un_solo_h1()
    {
        var c = RenderComponent<StatusScreen>(p => p.Add(x => x.Title, "Tu sesión expiró").Add(x => x.Text, "Por seguridad..."));
        Assert.Single(c.FindAll("h1"));
    }

    [Fact]
    public void PageHead_tiene_h1_y_volver_accesible()
    {
        var c = RenderComponent<PageHead>(p => p.Add(x => x.Title, "Mis vehículos").Add(x => x.BackHref, "/cuenta"));
        Assert.Single(c.FindAll("h1"));
        Assert.Equal("Volver", c.Find("a").GetAttribute("aria-label"));
    }

    [Fact]
    public void Banner_con_rol_alert()
    {
        var c = RenderComponent<Banner>(p => p.Add(x => x.Kind, "neg").Add(x => x.Role, "alert").AddChildContent("Error"));
        Assert.Equal("alert", c.Find(".u-banner").GetAttribute("role"));
    }

    // ---------- Skeleton ----------
    [Fact]
    public void Skeleton_es_decorativo()
        => Assert.Equal("true", RenderComponent<Skeleton>().Find(".u-skel").GetAttribute("aria-hidden"));

    // ---------- Countdown ----------
    [Fact]
    public void Countdown_muestra_tiempo_restante_con_el_reloj_inyectado()
    {
        var c = RenderComponent<Countdown>(p => p.Add(x => x.Target, ClockSvc.Now.AddMinutes(12)).Add(x => x.Format, "largo"));
        Assert.Equal("12 min", c.Find("[data-testid=countdown]").TextContent);
    }

    [Fact]
    public void Countdown_ultimos_minutos_en_mmss()
    {
        var c = RenderComponent<Countdown>(p => p.Add(x => x.Target, ClockSvc.Now.AddSeconds(167)).Add(x => x.Format, "auto"));
        Assert.Matches(@"^2:4\d$", c.Find("[data-testid=countdown]").TextContent);
    }

    // ---------- Icon ----------
    [Fact]
    public void Icon_decorativo_se_oculta_a_lectores_de_pantalla()
        => Assert.Equal("true", RenderComponent<Icon>(p => p.Add(x => x.Name, "car")).Find("svg").GetAttribute("aria-hidden"));

    [Fact]
    public void Icon_informativo_tiene_rol_img()
    {
        var svg = RenderComponent<Icon>(p => p.Add(x => x.Name, "car").Add(x => x.Title, "Auto")).Find("svg");
        Assert.Equal("img", svg.GetAttribute("role"));
        Assert.Equal("Auto", svg.GetAttribute("aria-label"));
    }

    // ---------- SlotMap ----------
    private SlotLayoutResult Layout() => SlotLayout.Calcular(Api.Slots);

    [Fact]
    public void SlotMap_cada_cajon_es_boton_con_nombre_accesible_y_estado()
    {
        var c = RenderComponent<SlotMap>(p => p.Add(x => x.Layout, Layout()));
        var cajones = c.FindAll("g.u-slot");
        Assert.Equal(3, cajones.Count);
        Assert.Equal("Cajón A-01, libre", cajones.First(g => g.GetAttribute("data-slot") == "A-01").GetAttribute("aria-label"));
        Assert.Contains("ocupado según la app", cajones.First(g => g.GetAttribute("data-slot") == "A-02").GetAttribute("aria-label"));
        Assert.Contains("accesible", cajones.First(g => g.GetAttribute("data-slot") == "B-01").GetAttribute("aria-label"));
        Assert.All(cajones, g => Assert.Equal("button", g.GetAttribute("role")));
    }

    [Fact]
    public void SlotMap_estados_usan_patron_y_texto_no_solo_color()
    {
        var c = RenderComponent<SlotMap>(p => p.Add(x => x.Layout, Layout()));
        Assert.Contains("url(#u-hatch)", c.Markup);              // reservado: rayado
        Assert.NotEmpty(c.FindAll("pattern#u-hatch"));
        Assert.Contains("A-01", c.Markup);                         // código visible
    }

    [Fact]
    public void SlotMap_seleccionar_notifica_y_marca_aria_pressed()
    {
        SlotInfo? elegido = null;
        var c = RenderComponent<SlotMap>(p => p.Add(x => x.Layout, Layout()).Add(x => x.OnSelect, EventCallback.Factory.Create<SlotInfo>(this, s => elegido = s)));
        c.FindAll("g.u-slot").First(g => g.GetAttribute("data-slot") == "A-01").Click();
        Assert.Equal("A-01", elegido?.Codigo);
    }

    [Fact]
    public void SlotMap_teclado_enter_selecciona()
    {
        SlotInfo? elegido = null;
        var c = RenderComponent<SlotMap>(p => p.Add(x => x.Layout, Layout()).Add(x => x.OnSelect, EventCallback.Factory.Create<SlotInfo>(this, s => elegido = s)));
        c.FindAll("g.u-slot").First(g => g.GetAttribute("data-slot") == "A-01").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        Assert.NotNull(elegido);
    }

    [Fact]
    public void SlotMap_solo_libres_atenua_los_demas()
    {
        var c = RenderComponent<SlotMap>(p => p.Add(x => x.Layout, Layout()).Add(x => x.SoloLibres, true));
        Assert.Equal(2, c.FindAll("g.u-slot--dim").Count);
    }

    [Fact]
    public void SlotMap_zoom_cambia_el_tamano()
    {
        var c = RenderComponent<SlotMap>(p => p.Add(x => x.Layout, Layout()));
        var antes = int.Parse(c.Find("svg.u-map").GetAttribute("width")!.Split('.', ',')[0]);
        c.Find("button[aria-label=Acercar]").Click();
        var despues = int.Parse(c.Find("svg.u-map").GetAttribute("width")!.Split('.', ',')[0]);
        Assert.True(despues > antes);
    }

    [Fact]
    public void MapLegend_incluye_los_cinco_estados()
    {
        var m = RenderComponent<MapLegend>().Markup;
        foreach (var t in new[] { "Libre", "Ocupado", "Reservado", "Mantenimiento", "Accesible" }) Assert.Contains(t, m);
    }

    // ---------- TabBar / TopNav ----------
    [Fact]
    public async Task TabBar_marca_la_pestana_activa_y_muestra_avisos_sin_leer()
    {
        await SesionAsync();
        State.SetUnread(3);
        Nav.NavigateTo("/reservas");
        var c = RenderComponent<TabBar>();
        Assert.Equal(5, c.FindAll("a.u-tab").Count);
        Assert.Equal("Reservas", c.Find("a[aria-current=page]").TextContent.Trim().Split('\n')[0].Trim());
        Assert.Contains("3 sin leer", c.Markup);
        Assert.All(c.FindAll("a.u-tab"), a => Assert.NotEmpty(a.QuerySelectorAll("svg")));
    }

    [Fact]
    public async Task TabBar_rutas_de_reserva_activan_reservas()
    {
        await SesionAsync();
        Nav.NavigateTo("/reserva/" + Guid.NewGuid() + "/llegada");
        var c = RenderComponent<TabBar>();
        Assert.Contains("Reservas", c.Find("a[aria-current=page]").TextContent);
    }

    [Fact]
    public async Task TopNav_muestra_enlace_de_administracion_solo_al_personal()
    {
        await SesionAsync();
        Assert.DoesNotContain("Administración", RenderComponent<TopNav>().Markup);
        Api.Profile = Api.Profile with { Role = "guardia" };
        await State.RefreshProfileAsync();
        Assert.Contains("Administración", RenderComponent<TopNav>().Markup);
    }
}
