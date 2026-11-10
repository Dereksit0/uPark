using System.Text.Json;
using Upark.Core.Abstractions;
using Upark.Core.Models;
using Upark.Core.Rules;

namespace Upark.Shared.Services;

/// <summary>Implementación de <see cref="IUparkApi"/> sobre PostgREST. No contiene reglas de negocio: solo llama al servidor.</summary>
public sealed class SupabaseApi : IUparkApi
{
    private readonly UparkHttp _h;
    private readonly IAuthService _auth;
    private readonly IClock _clock;

    public SupabaseApi(UparkHttp http, IAuthService auth, IClock clock)
    {
        _h = http;
        _auth = auth;
        _clock = clock;
    }

    private Guid Uid => _auth.Current?.UserId ?? throw new UparkException("no_autenticado");

    private static string Iso(DateTimeOffset t) => Uri.EscapeDataString(t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"));

    // ---------- Catálogo ----------
    public async Task<IReadOnlyList<Lot>> GetLotsAsync() => await _h.GetAsync<List<Lot>>("lots?select=id,nombre,lat,lng,radio_m,activo&order=nombre");
    public async Task<IReadOnlyList<Section>> GetSectionsAsync() => await _h.GetAsync<List<Section>>("sections?select=id,lot_id,nombre,max_minutos&order=nombre");
    public async Task<IReadOnlyList<SectionCount>> GetSectionCountsAsync() => await _h.GetAsync<List<SectionCount>>("section_counts?select=section_id,lot_id,nombre,libres,total");
    public async Task<IReadOnlyList<Schedule>> GetSchedulesAsync() => await _h.GetAsync<List<Schedule>>("schedules?select=lot_id,dia_semana,abre,cierra");

    public async Task<IReadOnlyList<ClosedDate>> GetClosedDatesAsync()
    {
        var desde = MxTime.Fecha(_clock.Now).AddDays(-1).ToString("yyyy-MM-dd");
        return await _h.GetAsync<List<ClosedDate>>($"closed_dates?select=fecha,motivo&fecha=gte.{desde}&order=fecha");
    }

    public async Task<IReadOnlyList<SlotInfo>> GetSlotMapAsync(Guid sectionId)
        => await _h.GetAsync<List<SlotInfo>>($"slot_map?select=*&section_id=eq.{sectionId}&order=codigo");

    public async Task<SlotInfo?> GetSlotAsync(Guid slotId)
        => (await _h.GetAsync<List<SlotInfo>>($"slot_map?select=*&id=eq.{slotId}")).FirstOrDefault();

    public async Task<AppSettings> GetSettingsAsync()
        => AppSettings.From(await _h.GetAsync<List<SettingRow>>("public_settings?select=clave,valor"));

    public async Task<IReadOnlyList<Announcement>> GetAnnouncementsAsync()
    {
        var now = _clock.Now;
        var todos = await _h.GetAsync<List<Announcement>>("announcements?select=id,titulo,mensaje,audiencia,desde,hasta&order=desde.desc&limit=20");
        return todos.Where(a => a.Desde <= now && (a.Hasta is null || a.Hasta > now)).ToList();
    }

    public Task<AppStatus> GetAppStatusAsync() => _h.RpcAnonAsync<AppStatus>("get_app_status");

    // ---------- Perfil ----------
    public async Task<Profile?> GetProfileAsync()
    {
        var rows = await _h.GetAsync<List<Profile>>($"profiles?select=id,nombre,tipo_acceso,role,estado,bloqueado_hasta,email,notif_prefs&id=eq.{Uid}");
        return rows.FirstOrDefault();
    }

    public Task UpdateProfileAsync(string nombre, string tipoAcceso)
        => _h.PatchAsync($"profiles?id=eq.{Uid}", new { nombre = nombre.Trim(), tipo_acceso = tipoAcceso });

    public Task UpdateNotifPrefsAsync(NotifPrefs prefs) => _h.PatchAsync($"profiles?id=eq.{Uid}", new { notif_prefs = prefs });

    public async Task<IReadOnlyList<Vehicle>> GetVehiclesAsync()
        => await _h.GetAsync<List<Vehicle>>("vehicles?select=id,user_id,placas,tipo,tarjeton_num&order=created_at");

    public async Task<Vehicle> AddVehicleAsync(string placas, string tipo, string? tarjeton)
    {
        var rows = await _h.PostAsync<List<Vehicle>>("vehicles", new { user_id = Uid, placas = PlateRules.Normalize(placas), tipo, tarjeton_num = string.IsNullOrWhiteSpace(tarjeton) ? null : tarjeton.Trim() });
        return rows[0];
    }

    public Task UpdateVehicleAsync(Guid id, string placas, string tipo, string? tarjeton)
        => _h.PatchAsync($"vehicles?id=eq.{id}", new { placas = PlateRules.Normalize(placas), tipo, tarjeton_num = string.IsNullOrWhiteSpace(tarjeton) ? null : tarjeton.Trim() });

    public Task DeleteVehicleAsync(Guid id) => _h.DeleteAsync($"vehicles?id=eq.{id}");

    public async Task<IReadOnlyList<Strike>> GetMyStrikesAsync()
        => await _h.GetAsync<List<Strike>>($"strikes?select=id,motivo,created_at,vence_en,bloqueo_aplicado&user_id=eq.{Uid}&order=created_at.desc");

    public Task DeleteMyAccountAsync() => _h.RpcAsync("delete_my_account");

    // ---------- Reservas ----------
    private async Task<ReservationDetail> DetailAfter(JsonElement row)
    {
        var id = row.GetProperty("id").GetGuid();
        return await GetReservationAsync(id) ?? throw new UparkException("reserva_invalida");
    }

    public async Task<ReservationDetail> CreateReservationAsync(ReservationRequest r)
        => await DetailAfter(await _h.RpcAsync<JsonElement>("create_reservation", new { p_slot = r.SlotId, p_vehicle = r.VehicleId, p_inicio = r.Inicio, p_minutos = r.Minutos }));

    public async Task<ReservationDetail> AssignSlotAsync(Guid sectionId, Guid vehicleId, DateTimeOffset? inicio, int minutos)
        => await DetailAfter(await _h.RpcAsync<JsonElement>("assign_slot", new { p_section = sectionId, p_vehicle = vehicleId, p_inicio = inicio, p_minutos = minutos }));

    public async Task<IReadOnlyList<SuggestedSlot>> SuggestSlotsAsync(Guid slotId, DateTimeOffset? inicio, int minutos)
        => await _h.RpcAsync<List<SuggestedSlot>>("suggest_slots", new { p_slot = slotId, p_inicio = inicio, p_minutos = minutos }) ?? new();

    public async Task<ReservationDetail?> GetReservationAsync(Guid id)
        => (await _h.GetAsync<List<ReservationDetail>>($"reservations_detail?select=*&id=eq.{id}")).FirstOrDefault();

    public async Task<IReadOnlyList<ReservationDetail>> GetMyReservationsAsync()
        => await _h.GetAsync<List<ReservationDetail>>($"reservations_detail?select=*&user_id=eq.{Uid}&order=inicio.desc&limit=100");

    public Task CancelReservationAsync(Guid id) => _h.RpcAsync("cancel_reservation", new { p_reservation = id });
    public Task CheckoutReservationAsync(Guid id) => _h.RpcAsync("checkout_reservation", new { p_reservation = id });
    public Task ExtendReservationAsync(Guid id, int minutos) => _h.RpcAsync("extend_reservation", new { p_reservation = id, p_minutos = minutos });
    public Task ConfirmArrivalAsync(Guid id, string token, double lat, double lng)
        => _h.RpcAsync("confirm_arrival", new { p_reservation = id, p_token = token, p_lat = lat, p_lng = lng });
    public Task ConfirmArrivalManualAsync(Guid id, string codigo, double lat, double lng)
        => _h.RpcAsync("confirm_arrival_manual", new { p_reservation = id, p_codigo = codigo, p_lat = lat, p_lng = lng });

    public async Task<ReassignResult> ReportAndReassignAsync(Guid reservationId, string tipo, double? lat, double? lng)
        => await _h.RpcAsync<ReassignResult>("report_and_reassign", new { p_reservation = reservationId, p_tipo = tipo, p_lat = lat, p_lng = lng });

    public Task ReportSlotIssueAsync(Guid slotId, string tipo, double? lat, double? lng)
        => _h.RpcAsync("report_slot_issue", new { p_slot = slotId, p_tipo = tipo, p_lat = lat, p_lng = lng });

    // ---------- Avisos ----------
    public async Task<IReadOnlyList<NotificationItem>> GetNotificationsAsync()
        => await _h.GetAsync<List<NotificationItem>>("notifications?select=id,tipo,titulo,cuerpo,leida_en,created_at&order=created_at.desc&limit=50");

    public Task MarkNotificationReadAsync(Guid id) => _h.PatchAsync($"notifications?id=eq.{id}", new { leida_en = _clock.Now });
    public Task MarkAllNotificationsReadAsync() => _h.PatchAsync("notifications?leida_en=is.null", new { leida_en = _clock.Now });

    public async Task<bool> HasAlertAsync(Guid sectionId)
        => (await _h.GetAsync<List<JsonElement>>($"alerts_subscriptions?select=id&section_id=eq.{sectionId}&activa=eq.true")).Count > 0;

    public Task SetAlertAsync(Guid sectionId, bool activa)
        => _h.PostAsync("alerts_subscriptions?on_conflict=user_id,section_id", new { user_id = Uid, section_id = sectionId, activa }, "resolution=merge-duplicates");

    // ---------- Personal / administración ----------
    public async Task<AdminSummary> GetAdminSummaryAsync() => await _h.RpcAsync<AdminSummary>("admin_summary");

    public async Task<IReadOnlyList<ReservationDetail>> GetAdminReservationsAsync(DateTimeOffset desde, DateTimeOffset hasta, string? estado, Guid? lotId)
    {
        var q = $"reservations_detail?select=*&inicio=gte.{Iso(desde)}&inicio=lt.{Iso(hasta)}&order=inicio.desc&limit=300";
        if (!string.IsNullOrEmpty(estado)) q += $"&estado=eq.{estado}";
        if (lotId is { } l) q += $"&lot_id=eq.{l}";
        return await _h.GetAsync<List<ReservationDetail>>(q);
    }

    public async Task<IReadOnlyList<ReservationDetail>> FindReservationsByPlateAsync(string placas)
    {
        var p = PlateRules.Normalize(placas).Replace("-", "");
        var hoy = MxTime.Fecha(_clock.Now);
        var ini = MxTime.FromMx(hoy, TimeSpan.Zero);
        return await _h.GetAsync<List<ReservationDetail>>(
            $"reservations_detail?select=*&placas_norm=ilike.*{Uri.EscapeDataString(p)}*&inicio=gte.{Iso(ini.AddDays(-1))}&inicio=lt.{Iso(ini.AddDays(2))}&order=inicio.desc&limit=20");
    }

    public async Task<IReadOnlyList<ReservationDetail>> GetSlotReservationsAsync(Guid slotId)
        => await _h.GetAsync<List<ReservationDetail>>($"reservations_detail?select=*&slot_id=eq.{slotId}&estado=in.(pendiente,activa,excedida)&order=inicio&limit=5");

    public Task StaffConfirmArrivalAsync(Guid reservationId, string? notas)
        => _h.RpcAsync("staff_confirm_arrival", new { p_reservation = reservationId, p_notas = notas });

    public async Task<IReadOnlyList<ReportDetail>> GetReportsAsync()
        => await _h.GetAsync<List<ReportDetail>>("reports_detail?select=*&order=created_at.desc&limit=100");

    public Task ResolveReportAsync(Guid reportId, string accion, string? notas)
        => _h.RpcAsync("admin_resolve_report", new { p_report = reportId, p_accion = accion, p_notas = notas });

    public Task SetSlotEstadoAsync(Guid slotId, string accion) => _h.RpcAsync("admin_set_slot_estado", new { p_slot = slotId, p_accion = accion });
    public Task RotateQrAsync(Guid slotId) => _h.RpcAsync("admin_rotate_qr", new { p_slot = slotId });

    public async Task<IReadOnlyList<SlotEvent>> GetSlotEventsAsync(Guid slotId)
        => await _h.GetAsync<List<SlotEvent>>($"slot_events?select=created_at,slot_id,accion,origen,detalle&slot_id=eq.{slotId}&order=created_at.desc&limit=8");

    public async Task<IReadOnlyList<UserAdmin>> GetUsersAsync(string? busqueda)
    {
        var q = "users_admin?select=*&order=created_at.desc&limit=100";
        if (!string.IsNullOrWhiteSpace(busqueda))
        {
            var b = Uri.EscapeDataString(busqueda.Trim().Replace("*", "").Replace(",", " "));
            q += $"&or=(nombre.ilike.*{b}*,email.ilike.*{b}*)";
        }
        return await _h.GetAsync<List<UserAdmin>>(q);
    }

    public async Task<IReadOnlyList<Strike>> GetUserStrikesAsync(Guid userId)
        => await _h.GetAsync<List<Strike>>($"strikes?select=id,motivo,created_at,vence_en,bloqueo_aplicado&user_id=eq.{userId}&order=created_at.desc&limit=20");

    public Task BlockUserAsync(Guid userId, int dias, string? motivo) => _h.RpcAsync("admin_block_user", new { p_user = userId, p_dias = dias, p_motivo = motivo });
    public Task UnblockUserAsync(Guid userId) => _h.RpcAsync("admin_unblock_user", new { p_user = userId });

    public Task SetRoleAsync(Guid userId, string role) => _h.RpcAsync("admin_set_role", new { p_user = userId, p_role = role });
    public Task AddClosedDateAsync(DateOnly fecha, string? motivo)
        => _h.PostAsync("closed_dates?on_conflict=fecha", new { fecha = fecha.ToString("yyyy-MM-dd"), motivo }, "resolution=merge-duplicates");
    public Task RemoveClosedDateAsync(DateOnly fecha) => _h.DeleteAsync($"closed_dates?fecha=eq.{fecha:yyyy-MM-dd}");

    public async Task<IReadOnlyList<Announcement>> GetAllAnnouncementsAsync()
        => await _h.GetAsync<List<Announcement>>("announcements?select=id,titulo,mensaje,audiencia,desde,hasta&order=desde.desc&limit=50");

    public Task PublishAnnouncementAsync(string titulo, string mensaje, string audiencia, DateTimeOffset? hasta)
        => _h.PostAsync("announcements", new { titulo = titulo.Trim(), mensaje = mensaje.Trim(), audiencia, hasta });

    public Task DeleteAnnouncementAsync(Guid id) => _h.DeleteAsync($"announcements?id=eq.{id}");

    public async Task<IReadOnlyDictionary<string, JsonElement>> GetAllSettingsAsync()
        => (await _h.GetAsync<List<SettingRow>>("settings?select=clave,valor")).ToDictionary(r => r.Clave, r => r.Valor);

    public Task UpdateSettingAsync(string clave, JsonElement valor) => _h.RpcAsync("admin_update_setting", new { p_clave = clave, p_valor = valor });
    public Task UpdateSectionAsync(Guid sectionId, string nombre, int? maxMinutos) => _h.RpcAsync("admin_update_section", new { p_section = sectionId, p_nombre = nombre, p_max_minutos = maxMinutos });
    public Task UpdateLotGeoAsync(Guid lotId, double lat, double lng, int radioM) => _h.RpcAsync("admin_update_lot_geo", new { p_lot = lotId, p_lat = lat, p_lng = lng, p_radio = radioM });
    public Task<int> SetReservablePctAsync(Guid sectionId, int pct) => _h.RpcAsync<int>("admin_set_reservable_pct", new { p_section = sectionId, p_pct = pct });

    public Task UpdateScheduleAsync(Guid lotId, int dia, string? abre, string? cierra)
        => abre is null || cierra is null
            ? _h.DeleteAsync($"schedules?lot_id=eq.{lotId}&dia_semana=eq.{dia}")
            : _h.PostAsync("schedules?on_conflict=lot_id,dia_semana", new { lot_id = lotId, dia_semana = dia, abre, cierra }, "resolution=merge-duplicates");

    public async Task<IReadOnlyList<QrSheetItem>> GetQrSheetAsync(Guid? sectionId)
        => await _h.RpcAsync<List<QrSheetItem>>("admin_qr_sheet", new { p_section = sectionId }) ?? new();
}
