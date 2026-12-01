using Upark.Core.Models;

namespace Upark.Core.Abstractions;

public sealed record SignInResult(bool Ok, bool Bloqueado, DateTimeOffset? BloqueadoHasta);

/// <summary>Autenticación (correo + contraseña, verificación y recuperación con código de 6 dígitos).</summary>
public interface IAuthService
{
    StoredSession? Current { get; }
    bool IsSignedIn { get; }
    event Action? Changed;

    Task RestoreAsync();
    Task SignUpAsync(string email, string password, string nombre);
    Task ResendSignUpCodeAsync(string email);
    /// <summary>Verifica el código del correo y deja la sesión iniciada.</summary>
    Task VerifySignUpAsync(string email, string code);
    Task<SignInResult> SignInAsync(string email, string password);
    Task SignOutAsync();
    Task RequestRecoveryAsync(string email);
    /// <summary>Verifica el código de recuperación (deja una sesión temporal para fijar la contraseña nueva).</summary>
    Task VerifyRecoveryAsync(string email, string code);
    Task UpdatePasswordAsync(string newPassword);
    /// <summary>Vuelve a iniciar sesión con la contraseña (reautenticación para acciones sensibles).</summary>
    Task<bool> ReauthenticateAsync(string password);
    /// <summary>Token vigente (lo renueva si está por vencer). Null si no hay sesión.</summary>
    Task<string?> GetAccessTokenAsync();
    /// <summary>Cierra las sesiones de otros dispositivos.</summary>
    Task SignOutOthersAsync();
}

public interface IRealtimeClient
{
    event Action<SlotLiveChange>? SlotChanged;
    event Action<NotificationItem>? NotificationReceived;
    event Action<bool>? ConnectionChanged;
    /// <summary>Estado actual: permite a una pantalla que se abre con la conexión ya establecida mostrar «En vivo».</summary>
    bool IsConnected { get; }
    Task StartAsync();
    Task StopAsync();
}

public sealed record ReservationRequest(Guid SlotId, Guid VehicleId, DateTimeOffset? Inicio, int Minutos);

/// <summary>
/// Acceso a datos. Toda regla de negocio vive en el servidor (funciones SQL); esta interfaz solo
/// expone lecturas y llamadas RPC. No hay implementación simulada en producción.
/// </summary>
public interface IUparkApi
{
    // Catálogo (público para usuarios con sesión)
    Task<IReadOnlyList<Lot>> GetLotsAsync();
    Task<IReadOnlyList<Section>> GetSectionsAsync();
    Task<IReadOnlyList<SectionCount>> GetSectionCountsAsync();
    Task<IReadOnlyList<Schedule>> GetSchedulesAsync();
    Task<IReadOnlyList<ClosedDate>> GetClosedDatesAsync();
    Task<IReadOnlyList<SlotInfo>> GetSlotMapAsync(Guid sectionId);
    Task<SlotInfo?> GetSlotAsync(Guid slotId);
    Task<AppSettings> GetSettingsAsync();
    Task<IReadOnlyList<Announcement>> GetAnnouncementsAsync();
    Task<AppStatus> GetAppStatusAsync();

    // Perfil
    Task<Profile?> GetProfileAsync();
    Task UpdateProfileAsync(string nombre, string tipoAcceso);
    Task UpdateNotifPrefsAsync(NotifPrefs prefs);
    Task<IReadOnlyList<Vehicle>> GetVehiclesAsync();
    Task<Vehicle> AddVehicleAsync(string placas, string tipo, string? tarjeton);
    Task UpdateVehicleAsync(Guid id, string placas, string tipo, string? tarjeton);
    Task DeleteVehicleAsync(Guid id);
    Task<IReadOnlyList<Strike>> GetMyStrikesAsync();
    Task DeleteMyAccountAsync();

    // Reservas
    Task<ReservationDetail> CreateReservationAsync(ReservationRequest req);
    Task<ReservationDetail> AssignSlotAsync(Guid sectionId, Guid vehicleId, DateTimeOffset? inicio, int minutos);
    Task<IReadOnlyList<SuggestedSlot>> SuggestSlotsAsync(Guid slotId, DateTimeOffset? inicio, int minutos);
    Task<ReservationDetail?> GetReservationAsync(Guid id);
    Task<IReadOnlyList<ReservationDetail>> GetMyReservationsAsync();
    Task CancelReservationAsync(Guid id);
    Task CheckoutReservationAsync(Guid id);
    Task ExtendReservationAsync(Guid id, int minutos);
    Task ConfirmArrivalAsync(Guid id, string token, double lat, double lng);
    Task ConfirmArrivalManualAsync(Guid id, string codigo, double lat, double lng);
    Task<ReassignResult> ReportAndReassignAsync(Guid reservationId, string tipo, double? lat, double? lng);
    Task ReportSlotIssueAsync(Guid slotId, string tipo, double? lat, double? lng);

    // Avisos
    Task<IReadOnlyList<NotificationItem>> GetNotificationsAsync();
    Task MarkNotificationReadAsync(Guid id);
    Task MarkAllNotificationsReadAsync();
    Task<bool> HasAlertAsync(Guid sectionId);
    Task SetAlertAsync(Guid sectionId, bool activa);

    // Personal / administración
    Task<AdminSummary> GetAdminSummaryAsync();
    Task<IReadOnlyList<ReservationDetail>> GetAdminReservationsAsync(DateTimeOffset desde, DateTimeOffset hasta, string? estado, Guid? lotId);
    Task<IReadOnlyList<ReservationDetail>> FindReservationsByPlateAsync(string placas);
    Task<IReadOnlyList<ReservationDetail>> GetSlotReservationsAsync(Guid slotId);
    Task StaffConfirmArrivalAsync(Guid reservationId, string? notas);
    Task<IReadOnlyList<ReportDetail>> GetReportsAsync();
    Task ResolveReportAsync(Guid reportId, string accion, string? notas);
    Task SetSlotEstadoAsync(Guid slotId, string accion);
    Task RotateQrAsync(Guid slotId);
    Task<IReadOnlyList<SlotEvent>> GetSlotEventsAsync(Guid slotId);
    Task<IReadOnlyList<UserAdmin>> GetUsersAsync(string? busqueda);
    Task<IReadOnlyList<Strike>> GetUserStrikesAsync(Guid userId);
    Task BlockUserAsync(Guid userId, int dias, string? motivo);
    Task UnblockUserAsync(Guid userId);
    Task SetRoleAsync(Guid userId, string role);
    Task AddClosedDateAsync(DateOnly fecha, string? motivo);
    Task RemoveClosedDateAsync(DateOnly fecha);
    Task<IReadOnlyList<Announcement>> GetAllAnnouncementsAsync();
    Task PublishAnnouncementAsync(string titulo, string mensaje, string audiencia, DateTimeOffset? hasta);
    Task DeleteAnnouncementAsync(Guid id);
    Task<IReadOnlyDictionary<string, System.Text.Json.JsonElement>> GetAllSettingsAsync();
    Task UpdateSettingAsync(string clave, System.Text.Json.JsonElement valor);
    Task UpdateSectionAsync(Guid sectionId, string nombre, int? maxMinutos);
    Task UpdateLotGeoAsync(Guid lotId, double lat, double lng, int radioM);
    Task<int> SetReservablePctAsync(Guid sectionId, int pct);
    Task UpdateScheduleAsync(Guid lotId, int dia, string? abre, string? cierra);
    Task<IReadOnlyList<QrSheetItem>> GetQrSheetAsync(Guid? sectionId);
}
