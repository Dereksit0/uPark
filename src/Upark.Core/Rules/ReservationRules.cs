using Upark.Core.Models;

namespace Upark.Core.Rules;

public enum PassKind
{
    Pendiente,          // tiene que llegar y escanear
    PendienteUrgente,   // quedan 5 min o menos de tolerancia
    PendienteFutura,    // aún no empieza
    Confirmada,         // activa: ya está en su cajón
    Excedida,
    Expirada,
    Finalizada,
    Cancelada,
    Reasignada,
}

public static class ReservationRules
{
    public static readonly int[] DuracionesBase = { 30, 60, 120, 240 };
    public const int UrgenteMinutos = 5;

    /// <summary>Duraciones ofrecidas: las base que cumplen el máximo por visita y caben antes del cierre.</summary>
    public static IReadOnlyList<int> Duraciones(int? maxMinutos, int minutosHastaCierre)
    {
        var tope = Math.Min(maxMinutos ?? int.MaxValue, minutosHastaCierre);
        var lista = DuracionesBase.Where(d => d <= tope).ToList();
        if (lista.Count == 0 && tope >= 15) lista.Add(tope / 15 * 15);
        return lista;
    }

    public static string EtiquetaDuracion(int minutos) => minutos < 60 ? $"{minutos} min" : minutos % 60 == 0 ? $"{minutos / 60} h" : $"{minutos / 60} h {minutos % 60} min";

    public static PassKind Clasificar(ReservationDetail r, DateTimeOffset ahora, int llegadaAnticipadaMin = 15)
    {
        switch (r.Estado)
        {
            case ReservaEstados.Activa: return PassKind.Confirmada;
            case ReservaEstados.Excedida: return PassKind.Excedida;
            case ReservaEstados.Expirada: return PassKind.Expirada;
            case ReservaEstados.Finalizada: return PassKind.Finalizada;
            case ReservaEstados.Cancelada: return PassKind.Cancelada;
            case ReservaEstados.Reasignada: return PassKind.Reasignada;
        }
        // Pendiente
        if (ahora > r.ToleranciaHasta) return PassKind.Expirada; // el servidor la marcará en el siguiente minuto
        if (ahora < r.Inicio - TimeSpan.FromMinutes(llegadaAnticipadaMin)) return PassKind.PendienteFutura;
        return r.ToleranciaHasta - ahora <= TimeSpan.FromMinutes(UrgenteMinutos) ? PassKind.PendienteUrgente : PassKind.Pendiente;
    }

    /// <summary>¿Puede confirmar llegada ya? (ventana: desde N min antes del inicio hasta el fin de la tolerancia)</summary>
    public static bool PuedeConfirmarLlegada(ReservationDetail r, DateTimeOffset ahora, int llegadaAnticipadaMin = 15)
        => r.Estado == ReservaEstados.Pendiente && ahora >= r.Inicio - TimeSpan.FromMinutes(llegadaAnticipadaMin) && ahora <= r.ToleranciaHasta;

    public static string EtiquetaEstado(string estado) => estado switch
    {
        ReservaEstados.Pendiente => "Pendiente",
        ReservaEstados.Activa => "Activa",
        ReservaEstados.Finalizada => "Finalizada",
        ReservaEstados.Cancelada => "Cancelada",
        ReservaEstados.Expirada => "Expirada",
        ReservaEstados.Excedida => "Excedida",
        ReservaEstados.Reasignada => "Reasignada",
        _ => estado,
    };

    /// <summary>Texto del historial: «Hoy 10:30 a 12:30 · UMAD · Sección 1», «Vie 30 oct · no llegaste a tiempo».</summary>
    public static string ResumenHistorial(ReservationDetail r, DateTimeOffset ahora) => r.Estado switch
    {
        ReservaEstados.Expirada => $"{MxTime.DiaCortoCap(r.Inicio)} · no llegaste a tiempo",
        ReservaEstados.Cancelada => $"{MxTime.DiaCortoCap(r.Inicio)} · cancelada por ti",
        ReservaEstados.Reasignada => $"{MxTime.DiaCortoCap(r.Inicio)} · cambiaste de cajón",
        _ => $"{MxTime.HorarioReserva(r.Inicio, r.Fin, ahora)} · {r.Ubicacion}",
    };

    public static int FaltasVigentes(IEnumerable<Strike> faltas, DateTimeOffset ahora) => faltas.Count(f => f.VenceEn > ahora);
}

public enum OcupacionNivel { HayLugar, CasiLleno, Lleno }

public static class OccupancyRules
{
    /// <summary>Hasta 15 % de cajones libres se considera «Casi lleno».</summary>
    public const double UmbralCasiLleno = 0.15;

    public static OcupacionNivel Nivel(int libres, int total)
    {
        if (libres <= 0) return OcupacionNivel.Lleno;
        if (total > 0 && (double)libres / total <= UmbralCasiLleno) return OcupacionNivel.CasiLleno;
        return OcupacionNivel.HayLugar;
    }

    public static string Etiqueta(OcupacionNivel n) => n switch
    {
        OcupacionNivel.HayLugar => "Hay lugar",
        OcupacionNivel.CasiLleno => "Casi lleno",
        _ => "Lleno",
    };
}

public static class QrToken
{
    /// <summary>Un token es <c>slotId.versión.firma</c>. Se analiza solo para mostrar «Escaneaste B-22»; la firma la valida el servidor.</summary>
    public static bool TryParse(string? token, out Guid slotId, out int version)
    {
        slotId = default;
        version = 0;
        var partes = (token ?? "").Trim().Split('.');
        return partes.Length == 3 && Guid.TryParse(partes[0], out slotId) && int.TryParse(partes[1], out version) && partes[2].Length == 64;
    }
}
