using System.Text.Json;
using Upark.Core.Abstractions;
using Upark.Core.Models;
using Upark.Core.Rules;

namespace Upark.Shared.Services;

public sealed record CachedCounts(DateTimeOffset Guardado, List<SectionCount> Conteos);

/// <summary>
/// Estado global de la sesión de interfaz: perfil, ajustes, catálogo, avisos sin leer y conectividad.
/// Es un servicio singleton por aplicación; las pantallas lo leen y se suscriben a <see cref="Changed"/>.
/// </summary>
public sealed class AppState : IDisposable
{
    private const string CountsKey = "counts";

    private readonly IAuthService _auth;
    private readonly IUparkApi _api;
    private readonly IConnectivityService _net;
    private readonly IRealtimeClient _rt;
    private readonly ICacheStore _cache;
    private readonly IClock _clock;
    private bool _started;

    public AppState(IAuthService auth, IUparkApi api, IConnectivityService net, IRealtimeClient rt, ICacheStore cache, IClock clock, AppConfig config)
    {
        _auth = auth;
        _api = api;
        _net = net;
        _rt = rt;
        _cache = cache;
        _clock = clock;
        Config = config;
        _net.Changed += OnNetChanged;
        _rt.NotificationReceived += OnNotification;
    }

    public AppConfig Config { get; }
    public IClock Clock => _clock;
    public Profile? Profile { get; private set; }
    public AppSettings Settings { get; private set; } = new();
    public IReadOnlyList<Lot> Lots { get; private set; } = Array.Empty<Lot>();
    public IReadOnlyList<Section> Sections { get; private set; } = Array.Empty<Section>();
    public IReadOnlyList<Schedule> Schedules { get; private set; } = Array.Empty<Schedule>();
    public IReadOnlyList<ClosedDate> ClosedDates { get; private set; } = Array.Empty<ClosedDate>();
    public IReadOnlyList<SectionCount> Counts { get; private set; } = Array.Empty<SectionCount>();
    public DateTimeOffset? CountsAt { get; private set; }
    public bool CountsFromCache { get; private set; }
    public int Unread { get; private set; }
    public ReservationDetail? Vigente { get; private set; }
    public bool Online => _net.IsOnline;
    public bool AppStatusChecked { get; private set; }
    public AppStatus? Status { get; private set; }

    public bool SignedIn => _auth.IsSignedIn;
    public event Action? Changed;
    public event Action<NotificationItem>? NotificationArrived;

    public void Notify() => Changed?.Invoke();

    /// <summary>Arranque: restaura sesión, consulta mantenimiento/versión y conectividad.</summary>
    public async Task InitializeAsync()
    {
        if (_started) return;
        _started = true;
        await _net.InitializeAsync();
        await _auth.RestoreAsync();
        _auth.Changed += () => Changed?.Invoke();
        try
        {
            if (Config.Configurada) Status = await _api.GetAppStatusAsync();
        }
        catch (UparkException) { Status = null; }
        AppStatusChecked = true;
        Changed?.Invoke();
    }

    /// <summary>¿La versión instalada es menor que la mínima exigida por el servidor?</summary>
    public bool NecesitaActualizar()
    {
        if (Status is null) return false;
        return Version.TryParse(Config.Version, out var actual) && Version.TryParse(Status.VersionMinima, out var minima) && actual < minima;
    }

    public async Task LoadSessionDataAsync()
    {
        if (!_auth.IsSignedIn) return;
        Profile = await _api.GetProfileAsync();
        Settings = await _api.GetSettingsAsync();
        await LoadCatalogAsync();
        await RefreshVigenteAsync();
        await RefreshUnreadAsync();
        await _rt.StartAsync();
        Changed?.Invoke();
    }

    public async Task LoadCatalogAsync()
    {
        try
        {
            var lots = await _api.GetLotsAsync();
            var secs = await _api.GetSectionsAsync();
            var sch = await _api.GetSchedulesAsync();
            var closed = await _api.GetClosedDatesAsync();
            Lots = lots;
            Sections = secs;
            Schedules = sch;
            ClosedDates = closed;
            await RefreshCountsAsync();
        }
        catch (OfflineException) { await LoadCachedCountsAsync(); }
        Changed?.Invoke();
    }

    public async Task RefreshCountsAsync()
    {
        try
        {
            Counts = await _api.GetSectionCountsAsync();
            CountsAt = _clock.Now;
            CountsFromCache = false;
            await _cache.SetAsync(CountsKey, JsonSerializer.Serialize(new CachedCounts(CountsAt.Value, Counts.ToList()), UparkJson.Options));
        }
        catch (OfflineException) { await LoadCachedCountsAsync(); }
        Changed?.Invoke();
    }

    private async Task LoadCachedCountsAsync()
    {
        var raw = await _cache.GetAsync(CountsKey);
        if (string.IsNullOrEmpty(raw)) return;
        try
        {
            var c = JsonSerializer.Deserialize<CachedCounts>(raw, UparkJson.Options);
            if (c is null) return;
            Counts = c.Conteos;
            CountsAt = c.Guardado;
            CountsFromCache = true;
        }
        catch (JsonException) { }
    }

    public async Task RefreshProfileAsync()
    {
        Profile = await _api.GetProfileAsync();
        Changed?.Invoke();
    }

    public async Task RefreshSettingsAsync()
    {
        Settings = await _api.GetSettingsAsync();
        Changed?.Invoke();
    }

    public async Task RefreshVigenteAsync()
    {
        try
        {
            var todas = await _api.GetMyReservationsAsync();
            Vigente = todas.FirstOrDefault(r => r.Vigente);
        }
        catch (OfflineException) { }
        Changed?.Invoke();
    }

    public async Task RefreshUnreadAsync()
    {
        try
        {
            var n = await _api.GetNotificationsAsync();
            Unread = n.Count(x => x.NoLeida);
        }
        catch (OfflineException) { }
        Changed?.Invoke();
    }

    public void SetUnread(int n)
    {
        Unread = Math.Max(0, n);
        Changed?.Invoke();
    }

    public async Task SignOutAsync()
    {
        await _rt.StopAsync();
        await _auth.SignOutAsync();
        Profile = null;
        Vigente = null;
        Unread = 0;
        Changed?.Invoke();
    }

    // ---- Consultas de catálogo ----
    public Lot? LotByName(string nombre) => Lots.FirstOrDefault(l => string.Equals(l.Nombre, nombre, StringComparison.OrdinalIgnoreCase));
    public Lot? LotById(Guid id) => Lots.FirstOrDefault(l => l.Id == id);
    public Section? SectionById(Guid id) => Sections.FirstOrDefault(s => s.Id == id);
    public IEnumerable<Section> SectionsOf(Guid lotId) => Sections.Where(s => s.LotId == lotId).OrderBy(s => s.Nombre, StringComparer.CurrentCultureIgnoreCase);
    public SectionCount? CountOf(Guid sectionId) => Counts.FirstOrDefault(c => c.SectionId == sectionId);
    public OpenStatus Abierto(Guid lotId) => ScheduleRules.Evaluar(Schedules, ClosedDates, lotId, _clock.Now);

    private void OnNetChanged(bool online)
    {
        Changed?.Invoke();
        if (online) _ = RefreshAfterReconnectAsync();
    }

    private async Task RefreshAfterReconnectAsync()
    {
        try
        {
            if (_auth.IsSignedIn)
            {
                await RefreshCountsAsync();
                await RefreshVigenteAsync();
                await RefreshUnreadAsync();
            }
        }
        catch (UparkException) { }
    }

    private void OnNotification(NotificationItem n)
    {
        Unread++;
        NotificationArrived?.Invoke(n);
        Changed?.Invoke();
        // Una reserva puede haber cambiado de estado por el servidor (expiró, excedida...)
        _ = RefreshVigenteAsync();
    }

    public void Dispose()
    {
        _net.Changed -= OnNetChanged;
        _rt.NotificationReceived -= OnNotification;
    }
}
