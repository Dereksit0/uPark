using Upark.Core.Models;

namespace Upark.Core.Rules;

public sealed record OpenStatus(bool Abierto, DateTimeOffset? AbreEn, DateTimeOffset? CierraEn);

/// <summary>
/// Cálculo de «abierto/cerrado» en el cliente a partir de <c>schedules</c> y <c>closed_dates</c> (públicos).
/// Es solo presentación: el servidor vuelve a validar el horario en <c>create_reservation</c>.
/// </summary>
public static class ScheduleRules
{
    public static (DateTimeOffset Abre, DateTimeOffset Cierra)? Ventana(
        IReadOnlyList<Schedule> horarios, IReadOnlyList<ClosedDate> cerrados, Guid lotId, DateOnly fecha)
    {
        if (cerrados.Any(c => c.Date == fecha)) return null;
        var dow = (int)fecha.DayOfWeek;
        var h = horarios.FirstOrDefault(x => x.LotId == lotId && x.DiaSemana == dow);
        if (h is null) return null;
        return (MxTime.FromMx(fecha, h.AbreHora), MxTime.FromMx(fecha, h.CierraHora));
    }

    public static OpenStatus Evaluar(
        IReadOnlyList<Schedule> horarios, IReadOnlyList<ClosedDate> cerrados, Guid lotId, DateTimeOffset ahora)
    {
        var hoy = MxTime.Fecha(ahora);
        var v = Ventana(horarios, cerrados, lotId, hoy);
        if (v is { } w && ahora >= w.Abre && ahora < w.Cierra) return new OpenStatus(true, null, w.Cierra);
        return new OpenStatus(false, SiguienteApertura(horarios, cerrados, lotId, ahora), null);
    }

    public static DateTimeOffset? SiguienteApertura(
        IReadOnlyList<Schedule> horarios, IReadOnlyList<ClosedDate> cerrados, Guid lotId, DateTimeOffset ahora)
    {
        var hoy = MxTime.Fecha(ahora);
        for (var i = 0; i < 15; i++)
        {
            var v = Ventana(horarios, cerrados, lotId, hoy.AddDays(i));
            if (v is { } w && w.Abre > ahora) return w.Abre;
        }
        return null;
    }

    /// <summary>Minutos que faltan para el cierre del día de <paramref name="inicio"/>; 0 si ese instante está cerrado.</summary>
    public static int MinutosHastaCierre(
        IReadOnlyList<Schedule> horarios, IReadOnlyList<ClosedDate> cerrados, Guid lotId, DateTimeOffset inicio)
    {
        var v = Ventana(horarios, cerrados, lotId, MxTime.Fecha(inicio));
        if (v is not { } w || inicio < w.Abre || inicio >= w.Cierra) return 0;
        return (int)Math.Floor((w.Cierra - inicio).TotalMinutes);
    }

    /// <summary>«Lunes a viernes 05:00 a 22:00» agrupando días con el mismo horario (para la pantalla Cerrado y Configuración).</summary>
    public static IReadOnlyList<(string Dias, string Horario)> Resumen(IReadOnlyList<Schedule> horarios, Guid lotId)
    {
        var porDia = horarios.Where(h => h.LotId == lotId).ToDictionary(h => h.DiaSemana);
        // Orden lunes..domingo
        var orden = new[] { 1, 2, 3, 4, 5, 6, 0 };
        var grupos = new List<(List<int> Dias, string? Horario)>();
        foreach (var d in orden)
        {
            string? hor = porDia.TryGetValue(d, out var s) ? $"{s.Abre[..5]} a {s.Cierra[..5]}" : null;
            if (grupos.Count > 0 && grupos[^1].Horario == hor) grupos[^1].Dias.Add(d);
            else grupos.Add((new List<int> { d }, hor));
        }
        return grupos.Select(g =>
        {
            var nombres = g.Dias.Count switch
            {
                1 => Cap(MxTime.NombreDia(g.Dias[0])) + (g.Dias[0] == 6 ? "s" : g.Dias[0] == 0 ? "s" : "s"),
                _ => $"{Cap(MxTime.NombreDia(g.Dias[0]))} a {MxTime.NombreDia(g.Dias[^1])}",
            };
            if (g.Dias.Count == 1 && g.Dias[0] == 0) nombres = "Domingos y festivos";
            return (nombres, g.Horario ?? "Cerrado");
        }).ToList();
    }

    private static string Cap(string s) => char.ToUpperInvariant(s[0]) + s[1..];
}
