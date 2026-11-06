using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Upark.Core.Models;

/// <summary>Estados de una reserva (texto tal como lo guarda Postgres).</summary>
public static class ReservaEstados
{
    public const string Pendiente = "pendiente";
    public const string Activa = "activa";
    public const string Finalizada = "finalizada";
    public const string Cancelada = "cancelada";
    public const string Expirada = "expirada";
    public const string Excedida = "excedida";
    public const string Reasignada = "reasignada";

    public static bool Bloquea(string estado) => estado is Pendiente or Activa or Excedida;
}

public static class SlotEstados
{
    public const string Libre = "libre";
    public const string Reservado = "reservado";
    public const string Ocupado = "ocupado";
    public const string Mantenimiento = "mantenimiento";
}

public static class Roles
{
    public const string User = "user";
    public const string Guardia = "guardia";
    public const string Admin = "admin";
}

public sealed record NotifPrefs(bool PorEmpezar = true, bool Expirada = true, bool Lugar = true, bool Universidad = true);

public sealed record Profile(
    Guid Id, string Nombre, string TipoAcceso, string Role, string Estado,
    DateTimeOffset? BloqueadoHasta, string? Email, NotifPrefs? NotifPrefs)
{
    public bool EsPersonal => Role is Roles.Guardia or Roles.Admin;
    public bool EsAdmin => Role == Roles.Admin;
    public bool EsInvitado => TipoAcceso == "invitado";
    public bool Bloqueado(DateTimeOffset ahora) => Estado == "bloqueado" && (BloqueadoHasta is null || BloqueadoHasta > ahora);

    public string Iniciales
    {
        get
        {
            var partes = Nombre.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (partes.Length == 0) return "U";
            return partes.Length == 1 ? partes[0][..1].ToUpperInvariant() : (partes[0][..1] + partes[^1][..1]).ToUpperInvariant();
        }
    }
}

public sealed record Vehicle(Guid Id, Guid UserId, string Placas, string Tipo, string? TarjetonNum)
{
    public string TipoTexto => Tipo == "moto" ? "Motocicleta" : "Automóvil";
}

public sealed record Lot(Guid Id, string Nombre, double Lat, double Lng, int RadioM, bool Activo)
{
    /// <summary>0,0 es el marcador de «sin configurar»: el GPS no se podrá validar hasta poner las coordenadas reales.</summary>
    public bool SinCoordenadas => Lat == 0 && Lng == 0;
}

public sealed record Section(Guid Id, Guid LotId, string Nombre, int? MaxMinutos);

public sealed record SectionCount(Guid SectionId, Guid LotId, string Nombre, int Libres, int Total);

public sealed record Schedule(Guid LotId, int DiaSemana, string Abre, string Cierra)
{
    public TimeSpan AbreHora => TimeSpan.Parse(Abre, CultureInfo.InvariantCulture);
    public TimeSpan CierraHora => TimeSpan.Parse(Cierra, CultureInfo.InvariantCulture);
}

public sealed record ClosedDate(string Fecha, string? Motivo)
{
    public DateOnly Date => DateOnly.ParseExact(Fecha, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}

public sealed record SlotInfo(
    Guid Id, Guid SectionId, string Codigo, string Tipo, string EstadoBase, bool Reservable,
    int? PosX, int? PosY, int? Ancho, int? Alto, string Estado, DateTimeOffset? Hasta)
{
    public bool EsAccesible => Tipo == "accesible";
    public bool Libre => Estado == SlotEstados.Libre && Reservable;
}

public sealed record SlotLiveChange(Guid SlotId, string Estado, DateTimeOffset? Hasta);

public sealed record ReservationDetail(
    Guid Id, Guid? UserId, Guid? VehicleId, Guid SlotId, DateTimeOffset Inicio, DateTimeOffset Fin,
    DateTimeOffset ToleranciaHasta, string Estado, DateTimeOffset? LlegadaEn, DateTimeOffset? SalidaEn, DateTimeOffset CreatedAt,
    string SlotCodigo, string SlotTipo, Guid SectionId, string SectionNombre, Guid LotId, string LotNombre,
    string? Placas, string? VehiculoTipo, string? TarjetonNum,
    string? UsuarioNombre, string? TipoAcceso, string? UsuarioEmail)
{
    public string Ubicacion => $"{LotNombre} · {SectionNombre}";
    public bool Vigente => ReservaEstados.Bloquea(Estado);
}

public sealed record NotificationItem(Guid Id, string Tipo, string Titulo, string? Cuerpo, DateTimeOffset? LeidaEn, DateTimeOffset CreatedAt)
{
    public bool NoLeida => LeidaEn is null;
}

public sealed record Announcement(Guid Id, string Titulo, string Mensaje, string Audiencia, DateTimeOffset Desde, DateTimeOffset? Hasta);

public sealed record Strike(Guid Id, string Motivo, DateTimeOffset CreatedAt, DateTimeOffset VenceEn, bool BloqueoAplicado);

public sealed record SuggestedSlot(Guid SlotId, string Codigo, string Descripcion);

public sealed record ReassignResult(Guid ReporteId, bool Verificado, bool Reasignada, Guid? ReservaId, string? Cajon, string? Motivo);

public sealed record AppStatus(bool Mantenimiento, string VersionMinima);

/// <summary>Ajustes públicos (vista public_settings) con valores por defecto iguales a los de la migración.</summary>
public sealed class AppSettings
{
    public int ToleranciaMin { get; init; } = 15;
    public int GraciaMin { get; init; } = 10;
    public int AnticipacionMaxH { get; init; } = 24;
    public int MaxVehiculos { get; init; } = 3;
    public int FaltasParaBloqueo { get; init; } = 3;
    public int VentanaFaltasDias { get; init; } = 30;
    public int DiasBloqueo { get; init; } = 7;
    public int LlegadaAnticipadaMin { get; init; } = 15;
    public bool InvitadoPuedeReservar { get; init; } = true;
    public string TelefonoSeguridad { get; init; } = "";
    public string TextoPrivacidad { get; init; } = "";
    public string TextoTerminos { get; init; } = "";
    public string CorreoSoporte { get; init; } = "";

    public static AppSettings From(IEnumerable<SettingRow> rows)
    {
        var d = rows.ToDictionary(r => r.Clave, r => r.Valor);

        int I(string k, int def) => d.TryGetValue(k, out var v) ? v.ValueKind switch
        {
            JsonValueKind.Number => (int)v.GetDouble(),
            JsonValueKind.String when int.TryParse(v.GetString(), out var n) => n,
            _ => def,
        } : def;

        bool B(string k, bool def) => d.TryGetValue(k, out var v) ? v.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String when bool.TryParse(v.GetString(), out var b) => b,
            _ => def,
        } : def;

        string S(string k) => d.TryGetValue(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

        return new AppSettings
        {
            ToleranciaMin = I("tolerancia_min", 15),
            GraciaMin = I("gracia_min", 10),
            AnticipacionMaxH = I("anticipacion_max_h", 24),
            MaxVehiculos = I("max_vehiculos", 3),
            FaltasParaBloqueo = I("faltas_para_bloqueo", 3),
            VentanaFaltasDias = I("ventana_faltas_dias", 30),
            DiasBloqueo = I("dias_bloqueo", 7),
            LlegadaAnticipadaMin = I("llegada_anticipada_min", 15),
            InvitadoPuedeReservar = B("invitado_puede_reservar", true),
            TelefonoSeguridad = S("telefono_seguridad"),
            TextoPrivacidad = S("texto_privacidad"),
            TextoTerminos = S("texto_terminos"),
            CorreoSoporte = S("correo_soporte"),
        };
    }
}

// ---- Panel de administración ----
public sealed record AdminSectionSummary(string Nombre, int Libres, int Total);
public sealed record AdminLotSummary(string Lot, int Libres, int Total, List<AdminSectionSummary> Secciones);
public sealed record OcupacionHora(int Hora, int N);
public sealed record AdminSummary(
    List<AdminLotSummary> Lots, int Pendientes, int Activas, int Excedidas, int ReportesAbiertos, List<OcupacionHora> OcupacionHora);

public sealed record ReportDetail(
    Guid Id, Guid? UserId, Guid SlotId, string Tipo, double? Lat, double? Lng, int? DistanciaM, bool Verificado, string Estado,
    string? Notas, JsonElement? Detalle, Guid? ReservationId, DateTimeOffset CreatedAt, string SlotCodigo, string SectionNombre,
    string LotNombre, string? UsuarioNombre, bool HayReservaActiva)
{
    public string? CajonNuevo => Detalle is { ValueKind: JsonValueKind.Object } d && d.TryGetProperty("cajon_nuevo", out var c) ? c.GetString() : null;
}

public sealed record UserAdmin(
    Guid Id, string Nombre, string? Email, string TipoAcceso, string Role, string Estado, DateTimeOffset? BloqueadoHasta,
    DateTimeOffset CreatedAt, int Faltas);

public sealed record SlotEvent(DateTimeOffset CreatedAt, Guid? SlotId, string Accion, string Origen, JsonElement? Detalle);

public sealed record QrSheetItem(Guid SlotId, string Codigo, string SectionNombre, string LotNombre, string Token);

public sealed record SettingRow(string Clave, JsonElement Valor);

// ---- Sesión ----
public sealed record StoredSession(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt, Guid UserId, string? Email);

public static class UparkJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };
}
