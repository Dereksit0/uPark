using System.Text.Json;
using Upark.Core.Abstractions;
using Upark.Core.Models;

namespace Upark.App.Platform;

/// <summary>Sesión en el almacenamiento seguro del sistema (Keystore en Android, DPAPI en Windows).</summary>
public sealed class SecureStorageSessionStore : ISessionStore
{
    private const string Key = "upark.session";

    public async Task<StoredSession?> GetAsync()
    {
        try
        {
            var raw = await SecureStorage.Default.GetAsync(Key);
            return string.IsNullOrEmpty(raw) ? null : JsonSerializer.Deserialize<StoredSession>(raw, UparkJson.Options);
        }
        catch (Exception) { return null; } // el almacén puede invalidarse tras restaurar la app: se pide iniciar sesión de nuevo
    }

    public async Task SetAsync(StoredSession session)
        => await SecureStorage.Default.SetAsync(Key, JsonSerializer.Serialize(session, UparkJson.Options));

    public Task ClearAsync()
    {
        SecureStorage.Default.Remove(Key);
        return Task.CompletedTask;
    }
}

/// <summary>Ubicación puntual con la API nativa. No se guarda el recorrido.</summary>
public sealed class MauiLocationService : ILocationService
{
    public async Task<LocationResult> GetCurrentAsync()
    {
        try
        {
            var st = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
            if (st != PermissionStatus.Granted) st = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
            if (st != PermissionStatus.Granted) return LocationResult.Fallo(LocationError.Denegada);

            var loc = await Geolocation.Default.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.Best, TimeSpan.FromSeconds(15)));
            return loc is null
                ? LocationResult.Fallo(LocationError.NoDisponible)
                : new LocationResult(true, loc.Latitude, loc.Longitude, loc.Accuracy ?? 0, LocationError.Ninguno);
        }
        catch (FeatureNotEnabledException) { return LocationResult.Fallo(LocationError.NoDisponible); }
        catch (PermissionException) { return LocationResult.Fallo(LocationError.Denegada); }
        catch (TaskCanceledException) { return LocationResult.Fallo(LocationError.TiempoAgotado); }
        catch (Exception) { return LocationResult.Fallo(LocationError.NoDisponible); }
    }

    public async Task<bool> HasPermissionAsync()
        => await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>() == PermissionStatus.Granted;
}

public sealed class MauiConnectivityService : IConnectivityService
{
    public bool IsOnline => Connectivity.Current.NetworkAccess == NetworkAccess.Internet;
    public event Action<bool>? Changed;

    public Task InitializeAsync()
    {
        Connectivity.Current.ConnectivityChanged -= OnChanged;
        Connectivity.Current.ConnectivityChanged += OnChanged;
        return Task.CompletedTask;
    }

    private void OnChanged(object? sender, ConnectivityChangedEventArgs e) => Changed?.Invoke(e.NetworkAccess == NetworkAccess.Internet);
}
