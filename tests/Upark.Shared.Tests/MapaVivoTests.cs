using Bunit;
using Upark.Core.Models;

namespace Upark.Shared.Tests;

public class MapaVivoTests : UparkTestBase
{
    [Fact]
    public async Task Cuando_se_llena_la_seccion_el_mapa_pasa_a_sin_lugares_en_vivo()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Mapa>(p => p.Add(x => x.LotSlug, "umad").Add(x => x.SecId, FakeApi.Sec1));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("g.u-slot")));
        Rt.Push(new SlotLiveChange(FakeApi.SlotA1, "ocupado", ClockSvc.Now.AddHours(1)));   // el único libre se ocupa
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=sin-lugares]")));
    }

    [Fact]
    public async Task Cuando_se_libera_un_cajon_el_mapa_lo_pinta_libre_sin_recargar()
    {
        await SesionAsync();
        var c = RenderComponent<Upark.Shared.Pages.App.Mapa>(p => p.Add(x => x.LotSlug, "umad").Add(x => x.SecId, FakeApi.Sec1));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("g.u-slot")));
        Assert.Equal("ocupado", c.FindAll("g.u-slot").First(g => g.GetAttribute("data-slot") == "A-02").GetAttribute("data-estado"));
        Rt.Push(new SlotLiveChange(FakeApi.SlotA2, "libre", null));
        c.WaitForAssertion(() => Assert.Equal("libre", c.FindAll("g.u-slot").First(g => g.GetAttribute("data-slot") == "A-02").GetAttribute("data-estado")));
        Assert.Contains("Solo libres · 2", c.Markup);
    }

    [Fact]
    public async Task Si_realtime_ya_estaba_conectado_al_abrir_el_mapa_muestra_en_vivo()
    {
        await SesionAsync();
        Rt.Connection(true);   // la conexión se estableció antes de abrir la pantalla (caso real tras iniciar sesión)
        var c = RenderComponent<Upark.Shared.Pages.App.Mapa>(p => p.Add(x => x.LotSlug, "umad").Add(x => x.SecId, FakeApi.Sec1));
        c.WaitForAssertion(() => Assert.NotEmpty(c.FindAll("[data-testid=en-vivo]")));
    }
}
