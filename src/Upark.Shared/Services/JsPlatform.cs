using System.Text.Json;
using Microsoft.JSInterop;
using Upark.Core.Abstractions;
using Upark.Core.Models;

namespace Upark.Shared.Services;

/// <summary>Carga perezosa del módulo JS compartido.</summary>
public sealed class UparkJs
{
    private readonly IJSRuntime _js;
    private Task<IJSObjectReference>? _module;

    public UparkJs(IJSRuntime js) => _js = js;

    private Task<IJSObjectReference> Module => _module ??= _js.InvokeAsync<IJSObjectReference>("import", "./_content/Upark.Shared/js/upark.js").AsTask();

    public async ValueTask<T> CallAsync<T>(string fn, params object?[] args) => await (await Module).InvokeAsync<T>(fn, args);
    public async ValueTask CallVoidAsync(string fn, params object?[] args) => await (await Module).InvokeVoidAsync(fn, args);

    /// <summary>Llama a una función de un objeto exportado (p. ej. storage.get).</summary>
    public async ValueTask<T> ModuleObjectAsync<T>(string path, params object?[] args) => await (await Module).InvokeAsync<T>(path, args);
}

/// <summary>Sesión en localStorage (web). En MAUI se sustituye por SecureStorage.</summary>
public sealed class JsSessionStore : ISessionStore
{
    private const string Key = "session";
    private readonly UparkJs _js;
    public JsSessionStore(UparkJs js) => _js = js;

    public async Task<StoredSession?> GetAsync()
    {
        try
        {
            var raw = await _js.CallAsync<string?>("storage.get", Key);
            return string.IsNullOrEmpty(raw) ? null : JsonSerializer.Deserialize<StoredSession>(raw, UparkJson.Options);
        }
        catch (Exception ex) when (ex is JsonException or JSException or InvalidOperationException) { return null; }
    }

    public async Task SetAsync(StoredSession session) => await _js.CallVoidAsync("storage.set", Key, JsonSerializer.Serialize(session, UparkJson.Options));
    public async Task ClearAsync() => await _js.CallVoidAsync("storage.remove", Key);
}

public sealed class JsCacheStore : ICacheStore
{
    private readonly UparkJs _js;
    public JsCacheStore(UparkJs js) => _js = js;

    public async Task<string?> GetAsync(string key)
    {
        try { return await _js.CallAsync<string?>("storage.get", "cache:" + key); }
        catch (Exception ex) when (ex is JSException or InvalidOperationException) { return null; }
    }

    public async Task SetAsync(string key, string value)
    {
        try { await _js.CallVoidAsync("storage.set", "cache:" + key, value); }
        catch (Exception ex) when (ex is JSException or InvalidOperationException) { /* sin caché */ }
    }

    public async Task RemoveAsync(string key)
    {
        try { await _js.CallVoidAsync("storage.remove", "cache:" + key); }
        catch (Exception ex) when (ex is JSException or InvalidOperationException) { }
    }
}

public sealed class JsLocationService : ILocationService
{
    private readonly UparkJs _js;
    public JsLocationService(UparkJs js) => _js = js;

    private sealed record Pos(bool Ok, double Lat, double Lng, double Acc, string? Error);

    public async Task<LocationResult> GetCurrentAsync()
    {
        try
        {
            var p = await _js.CallAsync<Pos>("getPosition", 15000);
            if (p.Ok) return new LocationResult(true, p.Lat, p.Lng, p.Acc, LocationError.Ninguno);
            return LocationResult.Fallo(p.Error switch
            {
                "denegada" => LocationError.Denegada,
                "tiempo" => LocationError.TiempoAgotado,
                _ => LocationError.NoDisponible,
            });
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException) { return LocationResult.Fallo(LocationError.NoDisponible); }
    }

    public async Task<bool> HasPermissionAsync()
    {
        try { return await _js.CallAsync<string>("locationPermission") == "granted"; }
        catch (Exception ex) when (ex is JSException or InvalidOperationException) { return false; }
    }
}

public sealed class JsConnectivityService : IConnectivityService
{
    private readonly UparkJs _js;
    private DotNetObjectReference<JsConnectivityService>? _ref;
    public JsConnectivityService(UparkJs js) => _js = js;

    public bool IsOnline { get; private set; } = true;
    public event Action<bool>? Changed;

    public async Task InitializeAsync()
    {
        if (_ref is not null) return;
        _ref = DotNetObjectReference.Create(this);
        try { IsOnline = await _js.CallAsync<bool>("initConnectivity", _ref); }
        catch (Exception ex) when (ex is JSException or InvalidOperationException) { IsOnline = true; }
    }

    [JSInvokable]
    public void OnChanged(bool online)
    {
        IsOnline = online;
        Changed?.Invoke(online);
    }
}

public sealed class JsQrScanner : IQrScanner
{
    private readonly UparkJs _js;
    private DotNetObjectReference<JsQrScanner>? _ref;
    private Func<string, Task>? _onCode;
    public JsQrScanner(UparkJs js) => _js = js;

    private static CameraStatus Map(string? s) => s switch
    {
        "disponible" => CameraStatus.Disponible,
        "denegada" => CameraStatus.Denegada,
        _ => CameraStatus.NoDisponible,
    };

    public async Task<CameraStatus> CheckAsync()
    {
        try { return Map(await _js.CallAsync<string>("cameraStatus")); }
        catch (Exception ex) when (ex is JSException or InvalidOperationException) { return CameraStatus.NoDisponible; }
    }

    public async Task<CameraStatus> StartAsync(string videoElementId, Func<string, Task> onCode)
    {
        _onCode = onCode;
        _ref?.Dispose();
        _ref = DotNetObjectReference.Create(this);
        try { return Map(await _js.CallAsync<string>("startScan", videoElementId, _ref)); }
        catch (Exception ex) when (ex is JSException or InvalidOperationException) { return CameraStatus.NoDisponible; }
    }

    public async Task StopAsync()
    {
        try { await _js.CallVoidAsync("stopScan"); }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException) { }
        _ref?.Dispose();
        _ref = null;
    }

    public async Task<bool> TorchAvailableAsync()
    {
        try { return await _js.CallAsync<bool>("torchSupported"); }
        catch (Exception ex) when (ex is JSException or InvalidOperationException) { return false; }
    }

    public async Task<bool> SetTorchAsync(bool encendida)
    {
        try { return await _js.CallAsync<bool>("setTorch", encendida); }
        catch (Exception ex) when (ex is JSException or InvalidOperationException) { return false; }
    }

    public async Task VibrateAsync(int ms = 60)
    {
        try { await _js.CallVoidAsync("vibrate", ms); }
        catch (Exception ex) when (ex is JSException or InvalidOperationException) { }
    }

    [JSInvokable]
    public async Task OnCode(string text)
    {
        if (_onCode is not null) await _onCode(text);
    }
}
