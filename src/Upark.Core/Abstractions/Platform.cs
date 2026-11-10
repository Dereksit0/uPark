using Upark.Core.Models;

namespace Upark.Core.Abstractions;

/// <summary>Reloj inyectable (las pruebas lo controlan).</summary>
public interface IClock
{
    DateTimeOffset Now { get; }
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset Now => DateTimeOffset.UtcNow;
}

/// <summary>Guarda la sesión: localStorage en web, SecureStorage en MAUI.</summary>
public interface ISessionStore
{
    Task<StoredSession?> GetAsync();
    Task SetAsync(StoredSession session);
    Task ClearAsync();
}

/// <summary>Caché local sencilla (últimos datos para el estado «Sin conexión»). No guarda secretos.</summary>
public interface ICacheStore
{
    Task<string?> GetAsync(string key);
    Task SetAsync(string key, string value);
    Task RemoveAsync(string key);
}

public enum CameraStatus { Disponible, Denegada, NoDisponible }

/// <summary>Escáner de QR. La implementación vive en cada cabeza (JS en web; ver DECISIONES.md para MAUI).</summary>
public interface IQrScanner
{
    Task<CameraStatus> CheckAsync();
    /// <summary>Abre la cámara en el elemento &lt;video&gt; indicado y llama a <paramref name="onCode"/> con cada QR leído.</summary>
    Task<CameraStatus> StartAsync(string videoElementId, Func<string, Task> onCode);
    Task StopAsync();
    /// <summary>¿La cámara activa tiene linterna? (solo después de StartAsync).</summary>
    Task<bool> TorchAvailableAsync();
    Task<bool> SetTorchAsync(bool encendida);
    Task VibrateAsync(int ms = 60);
}

public enum LocationError { Ninguno, Denegada, NoDisponible, TiempoAgotado }

public sealed record LocationResult(bool Ok, double Lat, double Lng, double PrecisionM, LocationError Error)
{
    public static LocationResult Fallo(LocationError e) => new(false, 0, 0, 0, e);
}

public interface ILocationService
{
    /// <summary>Ubicación puntual. Solo se llama al confirmar llegada o reportar un cajón; no se guarda el recorrido.</summary>
    Task<LocationResult> GetCurrentAsync();
    Task<bool> HasPermissionAsync();
}

public interface IConnectivityService
{
    bool IsOnline { get; }
    event Action<bool>? Changed;
    Task InitializeAsync();
}

public sealed record AppConfig(string SupabaseUrl, string SupabaseAnonKey, string Version, string Plataforma)
{
    public bool Configurada => !string.IsNullOrWhiteSpace(SupabaseUrl) && !string.IsNullOrWhiteSpace(SupabaseAnonKey);
}
