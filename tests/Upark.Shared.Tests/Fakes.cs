using System.Text.Json;
using Upark.Core.Abstractions;
using Upark.Core.Models;
using Upark.Core.Rules;

namespace Upark.Shared.Tests;

// Dobles de prueba: viven SOLO en el proyecto de pruebas, nunca en el código de producción.

public sealed class FakeClock : IClock
{
    public DateTimeOffset Now { get; set; } = new(2026, 11, 9, 16, 0, 0, TimeSpan.Zero); // lunes 10:00 CDMX
}

public sealed class FakeAuth : IAuthService
{
    public StoredSession? Current { get; set; } = new("jwt", "refresh", DateTimeOffset.UtcNow.AddHours(1), Guid.Parse("11111111-1111-1111-1111-111111111111"), "ana@correo.com");
    public bool IsSignedIn => Current is not null;
    public event Action? Changed;

    public SignInResult NextSignIn { get; set; } = new(true, false, null);
    public Exception? SignInThrows { get; set; }
    public Exception? VerifyThrows { get; set; }
    public Exception? SignUpThrows { get; set; }
    public List<string> Calls { get; } = new();

    public Task RestoreAsync() => Task.CompletedTask;
    public Task SignUpAsync(string email, string password, string nombre) { Calls.Add($"signup:{email}"); if (SignUpThrows is not null) throw SignUpThrows; return Task.CompletedTask; }
    public Task ResendSignUpCodeAsync(string email) { Calls.Add("resend"); return Task.CompletedTask; }
    public Task VerifySignUpAsync(string email, string code) { Calls.Add($"verify:{code}"); if (VerifyThrows is not null) throw VerifyThrows; return Task.CompletedTask; }
    public Task<SignInResult> SignInAsync(string email, string password) { Calls.Add($"signin:{email}"); if (SignInThrows is not null) throw SignInThrows; return Task.FromResult(NextSignIn); }
    public Task SignOutAsync() { Current = null; Calls.Add("signout"); Changed?.Invoke(); return Task.CompletedTask; }
    public Task RequestRecoveryAsync(string email) { Calls.Add("recover"); return Task.CompletedTask; }
    public Task VerifyRecoveryAsync(string email, string code) => Task.CompletedTask;
    public Task UpdatePasswordAsync(string newPassword) => Task.CompletedTask;
    public Task<bool> ReauthenticateAsync(string password) => Task.FromResult(password == "Correcta1");
    public Task<string?> GetAccessTokenAsync() => Task.FromResult<string?>(Current?.AccessToken);
    public Task SignOutOthersAsync() => Task.CompletedTask;
}

public sealed class FakeConnectivity : IConnectivityService
{
    public bool IsOnline { get; set; } = true;
    public event Action<bool>? Changed;
    public Task InitializeAsync() => Task.CompletedTask;
    public void Set(bool v) { IsOnline = v; Changed?.Invoke(v); }
}

public sealed class FakeRealtime : IRealtimeClient
{
    public event Action<SlotLiveChange>? SlotChanged;
    public event Action<NotificationItem>? NotificationReceived;
    public event Action<bool>? ConnectionChanged;
    public bool IsConnected { get; private set; }
    public Task StartAsync() => Task.CompletedTask;
    public Task StopAsync() => Task.CompletedTask;
    public void Push(SlotLiveChange c) => SlotChanged?.Invoke(c);
    public void Push(NotificationItem n) => NotificationReceived?.Invoke(n);
    public void Connection(bool v) { IsConnected = v; ConnectionChanged?.Invoke(v); }
}

public sealed class FakeCache : ICacheStore
{
    public Dictionary<string, string> Data { get; } = new();
    public Task<string?> GetAsync(string key) => Task.FromResult(Data.TryGetValue(key, out var v) ? v : null);
    public Task SetAsync(string key, string value) { Data[key] = value; return Task.CompletedTask; }
    public Task RemoveAsync(string key) { Data.Remove(key); return Task.CompletedTask; }
}

public sealed class FakeScanner : IQrScanner
{
    public CameraStatus Status { get; set; } = CameraStatus.Disponible;
    public Func<string, Task>? OnCode { get; private set; }
    public Task<CameraStatus> CheckAsync() => Task.FromResult(Status);
    public Task<CameraStatus> StartAsync(string videoElementId, Func<string, Task> onCode) { OnCode = onCode; return Task.FromResult(Status); }
    public Task StopAsync() => Task.CompletedTask;
    public bool Torch { get; set; } = true;
    public bool TorchOn { get; private set; }
    public int Vibrations { get; private set; }
    public Task<bool> TorchAvailableAsync() => Task.FromResult(Torch);
    public Task<bool> SetTorchAsync(bool encendida) { TorchOn = encendida; return Task.FromResult(true); }
    public Task VibrateAsync(int ms = 60) { Vibrations++; return Task.CompletedTask; }
}

public sealed class FakeLocation : ILocationService
{
    public LocationResult Result { get; set; } = new(true, 19.0, -98.2, 5, LocationError.Ninguno);
    public Task<LocationResult> GetCurrentAsync() => Task.FromResult(Result);
    public Task<bool> HasPermissionAsync() => Task.FromResult(true);
}

/// <summary>API en memoria con datos de prueba. Cada prueba ajusta lo que necesita.</summary>
public sealed class FakeApi : IUparkApi
{
    public static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid LotUmad = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    public static readonly Guid LotImm = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002");
    public static readonly Guid Sec1 = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000001");
    public static readonly Guid Sec2 = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");
    public static readonly Guid SecImm = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000003");
    public static readonly Guid SlotA1 = Guid.Parse("cccccccc-0000-0000-0000-000000000001");
    public static readonly Guid SlotA2 = Guid.Parse("cccccccc-0000-0000-0000-000000000002");
    public static readonly Guid SlotB1 = Guid.Parse("cccccccc-0000-0000-0000-000000000003");

    public Profile Profile { get; set; } = new(UserId, "Ana Pérez", "tarjeton", "user", "activo", null, "ana@correo.com", new NotifPrefs());
    public AppSettings Settings { get; set; } = new();
    public List<Lot> Lots { get; set; } = new() { new(LotUmad, "UMAD", 19, -98.2, 150, true), new(LotImm, "IMM", 19.01, -98.21, 150, true) };
    public List<Section> Sections { get; set; } = new() { new(Sec1, LotUmad, "Sección 1", null), new(Sec2, LotUmad, "Sección 2", null), new(SecImm, LotImm, "Sección 1", null) };
    public List<SectionCount> Counts { get; set; } = new() { new(Sec1, LotUmad, "Sección 1", 18, 40), new(Sec2, LotUmad, "Sección 2", 16, 32), new(SecImm, LotImm, "Sección 1", 2, 50) };
    public List<Schedule> Schedules { get; set; } = Enumerable.Range(0, 7).Where(d => d != 0).SelectMany(d => new[] { LotUmad, LotImm }.Select(l => new Schedule(l, d, "05:00:00", d == 6 ? "16:00:00" : "22:00:00"))).ToList();
    public List<ClosedDate> Closed { get; set; } = new();
    public List<SlotInfo> Slots { get; set; } = new()
    {
        new(SlotA1, Sec1, "A-01", "normal", "activo", true, null, null, null, null, "libre", null),
        new(SlotA2, Sec1, "A-02", "normal", "activo", true, null, null, null, null, "ocupado", new DateTimeOffset(2026, 11, 9, 18, 30, 0, TimeSpan.Zero)),
        new(SlotB1, Sec1, "B-01", "accesible", "activo", true, null, null, null, null, "reservado", null),
    };
    public List<Vehicle> Vehicles { get; set; } = new() { new(Guid.Parse("dddddddd-0000-0000-0000-000000000001"), UserId, "ABC-123-D", "auto", null) };
    public List<ReservationDetail> Reservations { get; set; } = new();
    public List<NotificationItem> Notifications { get; set; } = new();
    public List<Announcement> Announcements { get; set; } = new();
    public List<Strike> Strikes { get; set; } = new();
    public List<SuggestedSlot> Suggestions { get; set; } = new();
    public AppStatus Status { get; set; } = new(false, "0.0.0");

    public Exception? ThrowOn { get; set; }          // lecturas generales
    public Exception? CreateThrows { get; set; }
    public Exception? ArrivalThrows { get; set; }
    public ReassignResult? ReassignResult { get; set; }
    public List<string> Calls { get; } = new();

    private void Gate() { if (ThrowOn is not null) throw ThrowOn; }

    public Task<IReadOnlyList<Lot>> GetLotsAsync() { Gate(); return Task.FromResult<IReadOnlyList<Lot>>(Lots); }
    public Task<IReadOnlyList<Section>> GetSectionsAsync() { Gate(); return Task.FromResult<IReadOnlyList<Section>>(Sections); }
    public Task<IReadOnlyList<SectionCount>> GetSectionCountsAsync() { Gate(); return Task.FromResult<IReadOnlyList<SectionCount>>(Counts); }
    public Task<IReadOnlyList<Schedule>> GetSchedulesAsync() { Gate(); return Task.FromResult<IReadOnlyList<Schedule>>(Schedules); }
    public Task<IReadOnlyList<ClosedDate>> GetClosedDatesAsync() { Gate(); return Task.FromResult<IReadOnlyList<ClosedDate>>(Closed); }
    public Task<IReadOnlyList<SlotInfo>> GetSlotMapAsync(Guid sectionId) { Gate(); return Task.FromResult<IReadOnlyList<SlotInfo>>(Slots.Where(s => s.SectionId == sectionId).ToList()); }
    public Task<SlotInfo?> GetSlotAsync(Guid slotId) { Gate(); return Task.FromResult(Slots.FirstOrDefault(s => s.Id == slotId)); }
    public Task<AppSettings> GetSettingsAsync() { Gate(); return Task.FromResult(Settings); }
    public Task<IReadOnlyList<Announcement>> GetAnnouncementsAsync() => Task.FromResult<IReadOnlyList<Announcement>>(Announcements);
    public Task<AppStatus> GetAppStatusAsync() => Task.FromResult(Status);
    public Task<Profile?> GetProfileAsync() { Gate(); return Task.FromResult<Profile?>(Profile); }
    public Task UpdateProfileAsync(string nombre, string tipoAcceso) { Calls.Add($"perfil:{nombre}:{tipoAcceso}"); Profile = Profile with { Nombre = nombre, TipoAcceso = tipoAcceso }; return Task.CompletedTask; }
    public Task UpdateNotifPrefsAsync(NotifPrefs prefs) { Calls.Add("prefs"); Profile = Profile with { NotifPrefs = prefs }; return Task.CompletedTask; }
    public Task<IReadOnlyList<Vehicle>> GetVehiclesAsync() { Gate(); return Task.FromResult<IReadOnlyList<Vehicle>>(Vehicles); }
    public Task<Vehicle> AddVehicleAsync(string placas, string tipo, string? tarjeton) { Calls.Add($"veh:{placas}"); var v = new Vehicle(Guid.NewGuid(), UserId, placas, tipo, tarjeton); Vehicles.Add(v); return Task.FromResult(v); }
    public Task UpdateVehicleAsync(Guid id, string placas, string tipo, string? tarjeton) => Task.CompletedTask;
    public Task DeleteVehicleAsync(Guid id) { Vehicles.RemoveAll(v => v.Id == id); return Task.CompletedTask; }
    public Task<IReadOnlyList<Strike>> GetMyStrikesAsync() => Task.FromResult<IReadOnlyList<Strike>>(Strikes);
    public Task DeleteMyAccountAsync() { Calls.Add("delete-account"); return Task.CompletedTask; }

    public static ReservationDetail Res(Guid id, string estado, DateTimeOffset inicio, int minutos = 120, string codigo = "B-14") => new(
        id, UserId, Vehicles0, SlotA1, inicio, inicio.AddMinutes(minutos), inicio.AddMinutes(15), estado, null, null, inicio.AddMinutes(-5),
        codigo, "normal", Sec1, "Sección 1", LotUmad, "UMAD", "ABC-123-D", "auto", null, "Ana Pérez", "tarjeton", "ana@correo.com");
    private static readonly Guid Vehicles0 = Guid.Parse("dddddddd-0000-0000-0000-000000000001");

    public Task<ReservationDetail> CreateReservationAsync(ReservationRequest req)
    {
        Calls.Add($"crear:{req.SlotId}:{req.Minutos}:{(req.Inicio is null ? "ahora" : "prog")}");
        if (CreateThrows is not null) throw CreateThrows;
        var r = Res(Guid.NewGuid(), "pendiente", new DateTimeOffset(2026, 11, 9, 16, 0, 0, TimeSpan.Zero), req.Minutos);
        Reservations.Add(r);
        return Task.FromResult(r);
    }

    public Task<ReservationDetail> AssignSlotAsync(Guid sectionId, Guid vehicleId, DateTimeOffset? inicio, int minutos)
    {
        Calls.Add("asignar");
        if (CreateThrows is not null) throw CreateThrows;
        var r = Res(Guid.NewGuid(), "pendiente", new DateTimeOffset(2026, 11, 9, 16, 0, 0, TimeSpan.Zero), minutos, "A-01");
        Reservations.Add(r);
        return Task.FromResult(r);
    }

    public Task<IReadOnlyList<SuggestedSlot>> SuggestSlotsAsync(Guid slotId, DateTimeOffset? inicio, int minutos) => Task.FromResult<IReadOnlyList<SuggestedSlot>>(Suggestions);
    public Task<ReservationDetail?> GetReservationAsync(Guid id) { Gate(); return Task.FromResult(Reservations.FirstOrDefault(r => r.Id == id)); }
    public Task<IReadOnlyList<ReservationDetail>> GetMyReservationsAsync() { Gate(); return Task.FromResult<IReadOnlyList<ReservationDetail>>(Reservations.OrderByDescending(r => r.Inicio).ToList()); }
    public Task CancelReservationAsync(Guid id) { Calls.Add("cancelar"); return Task.CompletedTask; }
    public Task CheckoutReservationAsync(Guid id) { Calls.Add("salida"); return Task.CompletedTask; }
    public Task ExtendReservationAsync(Guid id, int minutos) { Calls.Add($"extender:{minutos}"); return Task.CompletedTask; }
    public Task ConfirmArrivalAsync(Guid id, string token, double lat, double lng) { Calls.Add($"llegada-qr:{token}"); if (ArrivalThrows is not null) throw ArrivalThrows; return Task.CompletedTask; }
    public Task ConfirmArrivalManualAsync(Guid id, string codigo, double lat, double lng) { Calls.Add($"llegada-manual:{codigo}"); if (ArrivalThrows is not null) throw ArrivalThrows; return Task.CompletedTask; }
    public Task<ReassignResult> ReportAndReassignAsync(Guid reservationId, string tipo, double? lat, double? lng) { Calls.Add($"reporte:{tipo}"); return Task.FromResult(ReassignResult ?? new ReassignResult(Guid.NewGuid(), true, true, Guid.NewGuid(), "A-05", null)); }
    public Task ReportSlotIssueAsync(Guid slotId, string tipo, double? lat, double? lng) { Calls.Add($"reportar:{tipo}"); return Task.CompletedTask; }
    public Task<IReadOnlyList<NotificationItem>> GetNotificationsAsync() { Gate(); return Task.FromResult<IReadOnlyList<NotificationItem>>(Notifications); }
    public Task MarkNotificationReadAsync(Guid id) { Calls.Add("leer"); return Task.CompletedTask; }
    public Task MarkAllNotificationsReadAsync() { Calls.Add("leer-todo"); return Task.CompletedTask; }
    public Task<bool> HasAlertAsync(Guid sectionId) => Task.FromResult(false);
    public Task SetAlertAsync(Guid sectionId, bool activa) { Calls.Add($"alerta:{activa}"); return Task.CompletedTask; }

    // Administración: no se usan en estas pruebas de pantallas de estudiante
    public Task<AdminSummary> GetAdminSummaryAsync() => throw new NotImplementedException();
    public Task<IReadOnlyList<ReservationDetail>> GetAdminReservationsAsync(DateTimeOffset desde, DateTimeOffset hasta, string? estado, Guid? lotId) => Task.FromResult<IReadOnlyList<ReservationDetail>>(Reservations);
    public Task<IReadOnlyList<ReservationDetail>> FindReservationsByPlateAsync(string placas) => Task.FromResult<IReadOnlyList<ReservationDetail>>(Reservations.Where(r => r.Placas?.Replace("-", "") == PlateRules.Normalize(placas).Replace("-", "")).ToList());
    public Task<IReadOnlyList<ReservationDetail>> GetSlotReservationsAsync(Guid slotId) => Task.FromResult<IReadOnlyList<ReservationDetail>>(Array.Empty<ReservationDetail>());
    public Task StaffConfirmArrivalAsync(Guid reservationId, string? notas) { Calls.Add("caseta-confirmar"); return Task.CompletedTask; }
    public Task<IReadOnlyList<ReportDetail>> GetReportsAsync() => Task.FromResult<IReadOnlyList<ReportDetail>>(Array.Empty<ReportDetail>());
    public Task ResolveReportAsync(Guid reportId, string accion, string? notas) => Task.CompletedTask;
    public Task SetSlotEstadoAsync(Guid slotId, string accion) { Calls.Add($"slot:{accion}"); return Task.CompletedTask; }
    public Task RotateQrAsync(Guid slotId) => Task.CompletedTask;
    public Task<IReadOnlyList<SlotEvent>> GetSlotEventsAsync(Guid slotId) => Task.FromResult<IReadOnlyList<SlotEvent>>(Array.Empty<SlotEvent>());
    public Task<IReadOnlyList<UserAdmin>> GetUsersAsync(string? busqueda) => Task.FromResult<IReadOnlyList<UserAdmin>>(Array.Empty<UserAdmin>());
    public Task<IReadOnlyList<Strike>> GetUserStrikesAsync(Guid userId) => Task.FromResult<IReadOnlyList<Strike>>(Strikes);
    public Task BlockUserAsync(Guid userId, int dias, string? motivo) => Task.CompletedTask;
    public Task UnblockUserAsync(Guid userId) => Task.CompletedTask;
    public Task SetRoleAsync(Guid userId, string role) => Task.CompletedTask;
    public Task AddClosedDateAsync(DateOnly fecha, string? motivo) => Task.CompletedTask;
    public Task RemoveClosedDateAsync(DateOnly fecha) => Task.CompletedTask;
    public Task<IReadOnlyList<Announcement>> GetAllAnnouncementsAsync() => Task.FromResult<IReadOnlyList<Announcement>>(Announcements);
    public Task PublishAnnouncementAsync(string titulo, string mensaje, string audiencia, DateTimeOffset? hasta) { Calls.Add($"aviso:{titulo}"); return Task.CompletedTask; }
    public Task DeleteAnnouncementAsync(Guid id) => Task.CompletedTask;
    public Task<IReadOnlyDictionary<string, JsonElement>> GetAllSettingsAsync() => Task.FromResult<IReadOnlyDictionary<string, JsonElement>>(new Dictionary<string, JsonElement>());
    public Task UpdateSettingAsync(string clave, JsonElement valor) { Calls.Add($"config:{clave}"); return Task.CompletedTask; }
    public Task UpdateSectionAsync(Guid sectionId, string nombre, int? maxMinutos) => Task.CompletedTask;
    public Task UpdateLotGeoAsync(Guid lotId, double lat, double lng, int radioM) => Task.CompletedTask;
    public Task<int> SetReservablePctAsync(Guid sectionId, int pct) => Task.FromResult(10);
    public Task UpdateScheduleAsync(Guid lotId, int dia, string? abre, string? cierra) => Task.CompletedTask;
    public Task<IReadOnlyList<QrSheetItem>> GetQrSheetAsync(Guid? sectionId) => Task.FromResult<IReadOnlyList<QrSheetItem>>(Array.Empty<QrSheetItem>());
}
