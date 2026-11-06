using System.Text.Json;
using Upark.Core.Models;
using Upark.Core.Rules;

namespace Upark.Core.Tests;

public class MxTimeTests
{
    // 9 nov 2026 16:30 UTC = 10:30 en CDMX (UTC-6)
    private static readonly DateTimeOffset T = new(2026, 11, 9, 16, 30, 0, TimeSpan.Zero);

    [Fact] public void Hora_convierte_a_cdmx() => Assert.Equal("10:30", MxTime.Hora(T));
    [Fact] public void Rango_formatea() => Assert.Equal("10:30 a 12:30", MxTime.Rango(T, T.AddHours(2)));
    [Fact] public void Dia_corto_en_espanol() => Assert.Equal("lun 9 nov", MxTime.DiaCorto(T));
    [Fact] public void Dia_corto_capitalizado() => Assert.Equal("Lun 9 nov", MxTime.DiaCortoCap(T));
    [Fact] public void Dia_largo() => Assert.Equal("lunes 9 nov", MxTime.DiaLargo(T));

    [Theory]
    [InlineData(0, "Hoy")]
    [InlineData(1, "Mañana")]
    [InlineData(-1, "Ayer")]
    public void Dia_relativo(int dias, string esperado) => Assert.Equal(esperado, MxTime.DiaRelativo(T.AddDays(dias), T));

    [Fact] public void Dia_relativo_lejano_usa_fecha() => Assert.Equal("Vie 13 nov", MxTime.DiaRelativo(T.AddDays(4), T));

    [Fact]
    public void Dia_relativo_usa_el_dia_de_cdmx_no_el_de_utc()
    {
        // 10 nov 03:00 UTC = 9 nov 21:00 en CDMX: sigue siendo «hoy»
        var tarde = new DateTimeOffset(2026, 11, 10, 3, 0, 0, TimeSpan.Zero);
        Assert.Equal("Hoy", MxTime.DiaRelativo(tarde, T));
    }

    [Fact] public void Horario_reserva_de_hoy() => Assert.Equal("Hoy 10:30 a 12:30", MxTime.HorarioReserva(T, T.AddHours(2), T));
    [Fact] public void Horario_reserva_pasada() => Assert.Equal("Lun 2 nov · 10:30 a 12:30", MxTime.HorarioReserva(T.AddDays(-7), T.AddDays(-7).AddHours(2), T));

    [Theory]
    [InlineData(78, "1 h 18 min")]
    [InlineData(49, "49 min")]
    [InlineData(120, "2 h")]
    [InlineData(0, "0 min")]
    public void Duracion(int min, string esperado) => Assert.Equal(esperado, MxTime.Duracion(TimeSpan.FromMinutes(min)));

    [Fact] public void Restante_redondea_hacia_arriba() => Assert.Equal("1 h 49 min", MxTime.Restante(TimeSpan.FromMinutes(108.2)));
    [Fact] public void Restante_menos_de_un_minuto() => Assert.Equal("menos de 1 min", MxTime.Restante(TimeSpan.FromSeconds(30)));
    [Fact] public void Restante_vencido() => Assert.Equal("0 min", MxTime.Restante(TimeSpan.FromSeconds(-5)));
    [Fact] public void Cuenta_regresiva_mmss() => Assert.Equal("2:48", MxTime.Mmss(TimeSpan.FromSeconds(167.2)));
    [Fact] public void Cuenta_regresiva_no_negativa() => Assert.Equal("0:00", MxTime.Mmss(TimeSpan.FromSeconds(-3)));

    [Theory]
    [InlineData(20, "Justo ahora")]
    [InlineData(120, "Hace 2 min")]
    [InlineData(3600 * 2, "Hace 2 h")]
    public void Hace_cuanto(int segundos, string esperado) => Assert.Equal(esperado, MxTime.HaceCuanto(T.AddSeconds(-segundos), T));

    [Fact] public void FromMx_construye_el_instante_local()
        => Assert.Equal(T, MxTime.FromMx(new DateOnly(2026, 11, 9), new TimeSpan(10, 30, 0)));
}

public class ValidationTests
{
    [Theory]
    [InlineData("abc", false, false, true, false)]
    [InlineData("abcdefgh", true, false, true, false)]
    [InlineData("Abcdefg1", true, true, true, true)]
    [InlineData("ABCDEFG1", true, true, false, true)]
    public void Password_checks(string pw, bool largo, bool mayus, bool minus, bool num)
    {
        var c = PasswordRules.Check(pw);
        Assert.Equal(largo, c.Largo);
        Assert.Equal(mayus, c.Mayuscula);
        Assert.Equal(minus, c.Minuscula);
        Assert.Equal(num, c.Numero);
    }

    [Fact] public void Password_valida() => Assert.True(PasswordRules.Check("Upark2026x").Valida);
    [Fact] public void Password_nula_no_truena() => Assert.False(PasswordRules.Check(null).Valida);

    [Theory]
    [InlineData(" abc 123 d ", "ABC123D")]
    [InlineData("abc-123-d", "ABC-123-D")]
    public void Placas_normalizadas(string entrada, string esperado) => Assert.Equal(esperado, PlateRules.Normalize(entrada));

    [Theory]
    [InlineData("ABC-123-D", true)]
    [InlineData("abc 123", true)]
    [InlineData("AB1", false)]
    [InlineData("ABC*123", false)]
    [InlineData("", false)]
    public void Placas_validas(string p, bool ok) => Assert.Equal(ok, PlateRules.IsValid(p));

    [Theory]
    [InlineData("derek@gmail.com", "d•••@gmail.com")]
    [InlineData("  A@b.mx ", "a•••@b.mx")]
    [InlineData("sin-arroba", "tu correo")]
    public void Correo_enmascarado(string e, string esperado) => Assert.Equal(esperado, EmailRules.Mask(e));

    [Theory]
    [InlineData("nombre@correo.com", true)]
    [InlineData("nombre@correo", false)]
    [InlineData("@correo.com", false)]
    [InlineData("a b@correo.com", false)]
    public void Correo_valido(string e, bool ok) => Assert.Equal(ok, EmailRules.IsValid(e));

    [Fact] public void Codigo_solo_digitos() => Assert.Equal("472019", CodeRules.Digits("4 7-2 0a1 9"));
    [Fact] public void Codigo_completo() { Assert.True(CodeRules.IsComplete("472019")); Assert.False(CodeRules.IsComplete("4720")); }
}

public class ErrorCatalogTests
{
    [Theory]
    [InlineData("cajon_ocupado", ErrorDestino.Conflicto)]
    [InlineData("ya_tienes_reserva", ErrorDestino.LimiteReservas)]
    [InlineData("fuera_de_horario", ErrorDestino.Cerrado)]
    [InlineData("usuario_bloqueado", ErrorDestino.Bloqueado)]
    [InlineData("qr_invalido", ErrorDestino.LlegadaError)]
    [InlineData("cajon_equivocado", ErrorDestino.LlegadaError)]
    [InlineData("fuera_del_estacionamiento", ErrorDestino.LlegadaUbicacion)]
    [InlineData("tolerancia_vencida", ErrorDestino.PaseExpirada)]
    [InlineData("no_autenticado", ErrorDestino.SesionExpirada)]
    public void Destinos(string codigo, ErrorDestino destino) => Assert.Equal(destino, ErrorCatalog.Desde(codigo).Destino);

    [Fact] public void Codigo_desconocido_da_mensaje_generico() => Assert.Equal(ErrorCatalog.Generico, ErrorCatalog.Desde("algo_raro"));
    [Fact] public void Nulo_da_mensaje_generico() => Assert.Equal(ErrorCatalog.Generico, ErrorCatalog.Desde((string?)null));
    [Fact] public void Excepcion_de_servidor() => Assert.Equal("Alguien reservó este cajón hace un instante.", ErrorCatalog.Desde(new UparkException("cajon_ocupado")).Mensaje);
    [Fact] public void Sin_red() => Assert.Equal(ErrorDestino.SinConexion, ErrorCatalog.Desde(new HttpRequestException()).Destino);
    [Fact] public void Los_mensajes_estan_en_espanol_y_sin_emoji()
    {
        foreach (var c in new[] { "cajon_ocupado", "muy_temprano", "limite_vehiculos", "demasiados_intentos", "sin_cajones" })
        {
            var m = ErrorCatalog.Desde(c).Mensaje;
            Assert.DoesNotContain(m, ch => char.IsSurrogate(ch));
            Assert.False(string.IsNullOrWhiteSpace(m));
        }
    }
}

public class ScheduleRulesTests
{
    private static readonly Guid Lot = Guid.NewGuid();

    private static readonly List<Schedule> Horarios = Enumerable.Range(1, 5).Select(d => new Schedule(Lot, d, "05:00:00", "22:00:00"))
        .Append(new Schedule(Lot, 6, "06:00:00", "16:00:00")).ToList();

    private static readonly List<ClosedDate> Cerrados = new() { new ClosedDate("2026-11-16", "Festivo de prueba") };

    private static DateTimeOffset Mx(int d, int h, int m = 0) => MxTime.FromMx(new DateOnly(2026, 11, d), new TimeSpan(h, m, 0));

    [Fact] public void Lunes_10_abierto() => Assert.True(ScheduleRules.Evaluar(Horarios, Cerrados, Lot, Mx(9, 10)).Abierto);
    [Fact] public void Lunes_0430_cerrado_abre_a_las_5() => Assert.Equal(Mx(9, 5), ScheduleRules.Evaluar(Horarios, Cerrados, Lot, Mx(9, 4, 30)).AbreEn);
    [Fact] public void Lunes_22_en_punto_cerrado() => Assert.False(ScheduleRules.Evaluar(Horarios, Cerrados, Lot, Mx(9, 22)).Abierto);
    [Fact] public void Despues_del_cierre_abre_manana() => Assert.Equal(Mx(10, 5), ScheduleRules.Evaluar(Horarios, Cerrados, Lot, Mx(9, 23)).AbreEn);
    [Fact] public void Sabado_cierra_a_las_16() => Assert.False(ScheduleRules.Evaluar(Horarios, Cerrados, Lot, Mx(7, 16)).Abierto);
    [Fact] public void Domingo_cerrado_abre_el_lunes() => Assert.Equal(Mx(9, 5), ScheduleRules.Evaluar(Horarios, Cerrados, Lot, Mx(8, 12)).AbreEn);
    [Fact] public void Festivo_cerrado_salta_al_dia_siguiente() => Assert.Equal(Mx(17, 5), ScheduleRules.Evaluar(Horarios, Cerrados, Lot, Mx(16, 10)).AbreEn);
    [Fact] public void Minutos_hasta_el_cierre() => Assert.Equal(90, ScheduleRules.MinutosHastaCierre(Horarios, Cerrados, Lot, Mx(9, 20, 30)));
    [Fact] public void Minutos_hasta_el_cierre_cerrado_es_cero() => Assert.Equal(0, ScheduleRules.MinutosHastaCierre(Horarios, Cerrados, Lot, Mx(8, 10)));

    [Fact]
    public void Resumen_agrupa_dias_con_el_mismo_horario()
    {
        var r = ScheduleRules.Resumen(Horarios, Lot);
        Assert.Equal(("Lunes a viernes", "05:00 a 22:00"), r[0]);
        Assert.Equal(("Sábados", "06:00 a 16:00"), r[1]);
        Assert.Equal(("Domingos y festivos", "Cerrado"), r[2]);
    }
}

public class ReservationRulesTests
{
    private static readonly DateTimeOffset Ahora = MxTime.FromMx(new DateOnly(2026, 11, 9), new TimeSpan(10, 0, 0));

    private static ReservationDetail R(string estado, TimeSpan offsetInicio, int duracionMin = 120) => new(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Ahora + offsetInicio, Ahora + offsetInicio + TimeSpan.FromMinutes(duracionMin),
        Ahora + offsetInicio + TimeSpan.FromMinutes(15), estado, null, null, Ahora, "B-14", "normal", Guid.NewGuid(), "Sección 1",
        Guid.NewGuid(), "UMAD", "ABC-123-D", "auto", null, "Derek", "tarjeton", null);

    [Fact] public void Pendiente_con_tiempo() => Assert.Equal(PassKind.Pendiente, ReservationRules.Clasificar(R("pendiente", TimeSpan.Zero), Ahora));
    [Fact] public void Pendiente_urgente_a_menos_de_5_min() => Assert.Equal(PassKind.PendienteUrgente, ReservationRules.Clasificar(R("pendiente", TimeSpan.FromMinutes(-11)), Ahora));
    [Fact] public void Pendiente_futura() => Assert.Equal(PassKind.PendienteFutura, ReservationRules.Clasificar(R("pendiente", TimeSpan.FromHours(2)), Ahora));
    [Fact] public void Pendiente_con_tolerancia_vencida_se_ve_expirada() => Assert.Equal(PassKind.Expirada, ReservationRules.Clasificar(R("pendiente", TimeSpan.FromMinutes(-20)), Ahora));
    [Theory]
    [InlineData("activa", PassKind.Confirmada)]
    [InlineData("excedida", PassKind.Excedida)]
    [InlineData("expirada", PassKind.Expirada)]
    [InlineData("finalizada", PassKind.Finalizada)]
    [InlineData("cancelada", PassKind.Cancelada)]
    [InlineData("reasignada", PassKind.Reasignada)]
    public void Estados_terminales(string estado, PassKind esperado) => Assert.Equal(esperado, ReservationRules.Clasificar(R(estado, TimeSpan.Zero), Ahora));

    [Fact] public void Puede_confirmar_en_la_ventana() => Assert.True(ReservationRules.PuedeConfirmarLlegada(R("pendiente", TimeSpan.FromMinutes(10)), Ahora));
    [Fact] public void No_puede_confirmar_muy_temprano() => Assert.False(ReservationRules.PuedeConfirmarLlegada(R("pendiente", TimeSpan.FromMinutes(30)), Ahora));
    [Fact] public void No_puede_confirmar_si_ya_esta_activa() => Assert.False(ReservationRules.PuedeConfirmarLlegada(R("activa", TimeSpan.Zero), Ahora));

    [Fact] public void Duraciones_base() => Assert.Equal(new[] { 30, 60, 120, 240 }, ReservationRules.Duraciones(null, 600));
    [Fact] public void Duraciones_limitadas_por_el_cierre() => Assert.Equal(new[] { 30, 60 }, ReservationRules.Duraciones(null, 90));
    [Fact] public void Duraciones_limitadas_por_la_seccion() => Assert.Equal(new[] { 30, 60, 120 }, ReservationRules.Duraciones(150, 600));
    [Fact] public void Duraciones_si_solo_caben_minutos_sueltos() => Assert.Equal(new[] { 15 }, ReservationRules.Duraciones(null, 20));
    [Fact] public void Duraciones_vacias_si_ya_cerro() => Assert.Empty(ReservationRules.Duraciones(null, 0));
    [Fact] public void Etiquetas_de_duracion() { Assert.Equal("30 min", ReservationRules.EtiquetaDuracion(30)); Assert.Equal("2 h", ReservationRules.EtiquetaDuracion(120)); Assert.Equal("1 h 30 min", ReservationRules.EtiquetaDuracion(90)); }

    [Fact] public void Historial_expirada() => Assert.Contains("no llegaste a tiempo", ReservationRules.ResumenHistorial(R("expirada", TimeSpan.FromDays(-3)), Ahora));
    [Fact] public void Historial_activa_hoy() => Assert.Equal("Hoy 10:00 a 12:00 · UMAD · Sección 1", ReservationRules.ResumenHistorial(R("activa", TimeSpan.Zero), Ahora));

    [Fact]
    public void Faltas_vigentes_ignora_las_vencidas()
    {
        var faltas = new[]
        {
            new Strike(Guid.NewGuid(), "reserva_expirada", Ahora.AddDays(-3), Ahora.AddDays(27), false),
            new Strike(Guid.NewGuid(), "reserva_expirada", Ahora.AddDays(-40), Ahora.AddDays(-10), false),
        };
        Assert.Equal(1, ReservationRules.FaltasVigentes(faltas, Ahora));
    }
}

public class OccupancyAndLayoutTests
{
    [Theory]
    [InlineData(18, 40, OcupacionNivel.HayLugar)]
    [InlineData(4, 50, OcupacionNivel.CasiLleno)]
    [InlineData(2, 40, OcupacionNivel.CasiLleno)]
    [InlineData(0, 40, OcupacionNivel.Lleno)]
    public void Nivel(int libres, int total, OcupacionNivel esperado) => Assert.Equal(esperado, OccupancyRules.Nivel(libres, total));

    [Fact] public void Etiqueta() => Assert.Equal("Casi lleno", OccupancyRules.Etiqueta(OcupacionNivel.CasiLleno));

    private static SlotInfo S(string codigo, int? x = null, int? y = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), codigo, "normal", "activo", true, x, y, null, null, "libre", null);

    [Theory]
    [InlineData("B-14", "B", 14)]
    [InlineData("a-01", "A", 1)]
    [InlineData("C 7", "C", 7)]
    public void Parse_codigo(string codigo, string fila, int numero) => Assert.Equal((fila, numero), SlotLayout.Parse(codigo));

    [Fact] public void Parse_codigo_invalido() => Assert.Null(SlotLayout.Parse("???"));

    [Fact]
    public void Layout_automatico_ordena_por_fila_y_numero()
    {
        var r = SlotLayout.Calcular(new[] { S("A-01"), S("A-02"), S("B-01"), S("C-01") });
        var a1 = r.Slots.First(p => p.Slot.Codigo == "A-01");
        var a2 = r.Slots.First(p => p.Slot.Codigo == "A-02");
        var b1 = r.Slots.First(p => p.Slot.Codigo == "B-01");
        var c1 = r.Slots.First(p => p.Slot.Codigo == "C-01");
        Assert.Equal(a1.Y, a2.Y);
        Assert.True(a2.X > a1.X);
        Assert.Equal(a1.X, b1.X);
        Assert.Equal(SlotLayout.Alto + SlotLayout.Hueco, b1.Y - a1.Y);            // filas A y B van juntas
        Assert.True(c1.Y - b1.Y > SlotLayout.Alto + SlotLayout.Hueco);            // pasillo antes de la fila C
        Assert.True(r.Ancho > a2.X && r.Alto > c1.Y);
    }

    [Fact]
    public void Layout_respeta_posiciones_del_admin()
    {
        var r = SlotLayout.Calcular(new[] { S("A-01", 100, 200), S("A-02", 300, 400) });
        Assert.Equal((100, 200), (r.Slots[0].X, r.Slots[0].Y));
    }

    [Fact] public void Layout_vacio() => Assert.Empty(SlotLayout.Calcular(Array.Empty<SlotInfo>()).Slots);
}

public class QrAndSettingsTests
{
    [Fact]
    public void Token_valido_se_analiza()
    {
        var id = Guid.NewGuid();
        Assert.True(QrToken.TryParse($"{id}.3.{new string('a', 64)}", out var slot, out var v));
        Assert.Equal(id, slot);
        Assert.Equal(3, v);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hola")]
    [InlineData("a.b.c")]
    public void Token_invalido(string t) => Assert.False(QrToken.TryParse(t, out _, out _));

    [Fact]
    public void Ajustes_con_valores_por_defecto_si_faltan()
    {
        var s = AppSettings.From(Array.Empty<SettingRow>());
        Assert.Equal(15, s.ToleranciaMin);
        Assert.Equal(3, s.MaxVehiculos);
        Assert.True(s.InvitadoPuedeReservar);
    }

    [Fact]
    public void Ajustes_leen_numeros_booleanos_y_texto()
    {
        static JsonElement J(string raw) => JsonDocument.Parse(raw).RootElement.Clone();
        var s = AppSettings.From(new[]
        {
            new SettingRow("tolerancia_min", J("20")),
            new SettingRow("invitado_puede_reservar", J("false")),
            new SettingRow("telefono_seguridad", J("\"222 000 0000\"")),
            new SettingRow("max_vehiculos", J("\"2\"")),
        });
        Assert.Equal(20, s.ToleranciaMin);
        Assert.False(s.InvitadoPuedeReservar);
        Assert.Equal("222 000 0000", s.TelefonoSeguridad);
        Assert.Equal(2, s.MaxVehiculos);
    }

    [Fact]
    public void Json_snake_case_hacia_los_modelos()
    {
        const string json = "{\"id\":\"11111111-1111-1111-1111-111111111111\",\"nombre\":\"Ana\",\"tipo_acceso\":\"invitado\",\"role\":\"user\",\"estado\":\"activo\",\"bloqueado_hasta\":null,\"email\":\"a@x.mx\",\"notif_prefs\":{\"por_empezar\":false,\"expirada\":true,\"lugar\":true,\"universidad\":true}}";
        var p = JsonSerializer.Deserialize<Profile>(json, UparkJson.Options)!;
        Assert.True(p.EsInvitado);
        Assert.False(p.NotifPrefs!.PorEmpezar);
        Assert.Equal("A", p.Iniciales);
    }

    [Fact]
    public void Iniciales_de_nombre_completo() => Assert.Equal("DR", new Profile(Guid.NewGuid(), "Derek Ramírez", "tarjeton", "user", "activo", null, null, null).Iniciales);

    [Fact]
    public void Perfil_bloqueado_solo_mientras_dura()
    {
        var ahora = DateTimeOffset.UtcNow;
        var p = new Profile(Guid.NewGuid(), "Ana", "tarjeton", "user", "bloqueado", ahora.AddDays(2), null, null);
        Assert.True(p.Bloqueado(ahora));
        Assert.False(p.Bloqueado(ahora.AddDays(3)));
    }
}
