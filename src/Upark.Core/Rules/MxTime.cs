using System.Globalization;

namespace Upark.Core.Rules;

/// <summary>
/// Hora de Ciudad de México y formatos en español de México. No depende de ICU/cultura del dispositivo
/// (Blazor WebAssembly puede cargar un ICU reducido), por eso los nombres de días y meses viven aquí.
/// </summary>
public static class MxTime
{
    private static readonly TimeSpan Fixed = TimeSpan.FromHours(-6); // México eliminó el horario de verano en 2022.
    private static readonly TimeZoneInfo? Tz = Resolve();

    private static readonly string[] DiasCortos = { "dom", "lun", "mar", "mié", "jue", "vie", "sáb" };
    private static readonly string[] DiasLargos = { "domingo", "lunes", "martes", "miércoles", "jueves", "viernes", "sábado" };
    private static readonly string[] Meses = { "ene", "feb", "mar", "abr", "may", "jun", "jul", "ago", "sep", "oct", "nov", "dic" };

    private static TimeZoneInfo? Resolve()
    {
        foreach (var id in new[] { "America/Mexico_City", "Central Standard Time (Mexico)" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { /* se intenta el siguiente */ }
        }
        return null;
    }

    public static DateTimeOffset ToMx(DateTimeOffset t)
    {
        if (Tz is null) return t.ToOffset(Fixed);
        return TimeZoneInfo.ConvertTime(t, Tz);
    }

    public static DateOnly Fecha(DateTimeOffset t) => DateOnly.FromDateTime(ToMx(t).DateTime);

    /// <summary>Instante en que son <paramref name="hora"/> en CDMX del día <paramref name="fecha"/>.</summary>
    public static DateTimeOffset FromMx(DateOnly fecha, TimeSpan hora)
    {
        var local = fecha.ToDateTime(TimeOnly.MinValue).Add(hora);
        var offset = Tz?.GetUtcOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified)) ?? Fixed;
        return new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), offset);
    }

    /// <summary>«10:30»</summary>
    public static string Hora(DateTimeOffset t) => ToMx(t).ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>«10:30 a 12:30»</summary>
    public static string Rango(DateTimeOffset a, DateTimeOffset b) => $"{Hora(a)} a {Hora(b)}";

    /// <summary>«lun 2 nov»</summary>
    public static string DiaCorto(DateTimeOffset t)
    {
        var m = ToMx(t);
        return $"{DiasCortos[(int)m.DayOfWeek]} {m.Day} {Meses[m.Month - 1]}";
    }

    /// <summary>«Lun 2 nov»</summary>
    public static string DiaCortoCap(DateTimeOffset t)
    {
        var s = DiaCorto(t);
        return char.ToUpperInvariant(s[0]) + s[1..];
    }

    /// <summary>«13 nov»</summary>
    public static string DiaMes(DateTimeOffset t)
    {
        var m = ToMx(t);
        return $"{m.Day} {Meses[m.Month - 1]}";
    }

    /// <summary>«viernes 6 nov»</summary>
    public static string DiaLargo(DateTimeOffset t)
    {
        var m = ToMx(t);
        return $"{DiasLargos[(int)m.DayOfWeek]} {m.Day} {Meses[m.Month - 1]}";
    }

    public static string NombreDia(int diaSemana) => DiasLargos[((diaSemana % 7) + 7) % 7];

    /// <summary>«Hoy», «Mañana» o «Vie 30 oct».</summary>
    public static string DiaRelativo(DateTimeOffset t, DateTimeOffset ahora)
    {
        var d = Fecha(t);
        var hoy = Fecha(ahora);
        if (d == hoy) return "Hoy";
        if (d == hoy.AddDays(1)) return "Mañana";
        if (d == hoy.AddDays(-1)) return "Ayer";
        return DiaCortoCap(t);
    }

    /// <summary>«Hoy 10:30 a 12:30» / «Mañana 10:30 a 12:30» / «Lun 2 nov · 8:00 a 10:00».</summary>
    public static string HorarioReserva(DateTimeOffset ini, DateTimeOffset fin, DateTimeOffset ahora)
    {
        var rel = DiaRelativo(ini, ahora);
        return rel is "Hoy" or "Mañana" ? $"{rel} {Rango(ini, fin)}" : $"{rel} · {Rango(ini, fin)}";
    }

    /// <summary>«1 h 18 min», «49 min», «2 h».</summary>
    public static string Duracion(TimeSpan d)
    {
        var min = (int)Math.Round(Math.Max(0, d.TotalMinutes), MidpointRounding.AwayFromZero);
        if (min < 60) return $"{min} min";
        var h = min / 60;
        var r = min % 60;
        return r == 0 ? $"{h} h" : $"{h} h {r} min";
    }

    /// <summary>Tiempo restante hacia arriba al minuto: «12 min», «1 h 49 min». Menos de 1 minuto: «menos de 1 min».</summary>
    public static string Restante(TimeSpan d)
    {
        if (d <= TimeSpan.Zero) return "0 min";
        if (d < TimeSpan.FromMinutes(1)) return "menos de 1 min";
        var min = (int)Math.Ceiling(d.TotalMinutes);
        return Duracion(TimeSpan.FromMinutes(min));
    }

    /// <summary>Cuenta regresiva «m:ss» para el último tramo.</summary>
    public static string Mmss(TimeSpan d)
    {
        if (d < TimeSpan.Zero) d = TimeSpan.Zero;
        var total = (int)Math.Ceiling(d.TotalSeconds);
        return $"{total / 60}:{total % 60:00}";
    }

    /// <summary>«Hace 2 min», «Hace 1 h», «Ayer», «Vie 30 oct».</summary>
    public static string HaceCuanto(DateTimeOffset t, DateTimeOffset ahora)
    {
        var d = ahora - t;
        if (d < TimeSpan.FromMinutes(1)) return "Justo ahora";
        if (d < TimeSpan.FromHours(1)) return $"Hace {(int)d.TotalMinutes} min";
        if (d < TimeSpan.FromHours(24) && Fecha(t) == Fecha(ahora)) return $"Hace {(int)d.TotalHours} h";
        if (Fecha(t) == Fecha(ahora).AddDays(-1)) return "Ayer";
        return DiaCortoCap(t);
    }
}
