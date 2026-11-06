using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Upark.Core.Abstractions;
using Upark.Core.Models;
using Upark.Core.Rules;

namespace Upark.Shared.Services;

/// <summary>
/// Autenticación con GoTrue (Supabase Auth) por REST. El inicio de sesión pasa por la Edge Function
/// <c>auth-login</c> para aplicar en el servidor el bloqueo de 15 minutos tras 5 fallos.
/// Los mensajes de error son genéricos: nunca revelan si un correo existe.
/// </summary>
public sealed class SupabaseAuthService : IAuthService
{
    private readonly HttpClient _http;
    private readonly AppConfig _cfg;
    private readonly ISessionStore _store;
    private readonly IClock _clock;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    public SupabaseAuthService(HttpClient http, AppConfig cfg, ISessionStore store, IClock clock)
    {
        _http = http;
        _cfg = cfg;
        _store = store;
        _clock = clock;
    }

    public StoredSession? Current { get; private set; }
    public bool IsSignedIn => Current is not null;
    public event Action? Changed;

    private string Base => _cfg.SupabaseUrl.TrimEnd('/');

    public async Task RestoreAsync()
    {
        Current = await _store.GetAsync();
        if (Current is not null && Current.ExpiresAt - _clock.Now < TimeSpan.FromMinutes(1))
        {
            await RefreshAsync();
        }
        Changed?.Invoke();
    }

    private async Task<(HttpStatusCode Status, string Body)> SendAsync(HttpMethod method, string url, object? body, string? bearer = null, bool functionCall = false)
    {
        try
        {
            using var req = new HttpRequestMessage(method, url);
            req.Headers.TryAddWithoutValidation("apikey", _cfg.SupabaseAnonKey);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer ?? _cfg.SupabaseAnonKey);
            if (body is not null) req.Content = new StringContent(JsonSerializer.Serialize(body, UparkJson.Options), Encoding.UTF8, "application/json");
            using var res = await _http.SendAsync(req);
            return (res.StatusCode, await res.Content.ReadAsStringAsync());
        }
        catch (HttpRequestException) { throw new OfflineException(); }
        catch (TaskCanceledException) { throw new OfflineException(); }
    }

    private async Task SetSessionFromAsync(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        var access = r.GetProperty("access_token").GetString()!;
        var refresh = r.GetProperty("refresh_token").GetString()!;
        var expiresIn = r.TryGetProperty("expires_in", out var e) ? e.GetInt32() : 3600;
        var user = r.GetProperty("user");
        var id = Guid.Parse(user.GetProperty("id").GetString()!);
        var email = user.TryGetProperty("email", out var em) ? em.GetString() : null;
        Current = new StoredSession(access, refresh, _clock.Now.AddSeconds(expiresIn), id, email);
        await _store.SetAsync(Current);
        Changed?.Invoke();
    }

    private static UparkException Fail(HttpStatusCode status, string body, string generic = "credenciales")
    {
        if (status == HttpStatusCode.TooManyRequests) return new UparkException("demasiados_intentos");
        if ((int)status >= 500) return new OfflineException();
        // GoTrue devuelve «error_code» (p. ej. weak_password, otp_expired). Se traducen a códigos propios.
        try
        {
            using var doc = JsonDocument.Parse(body);
            var code = doc.RootElement.TryGetProperty("error_code", out var c) ? c.GetString() : null;
            if (code is "weak_password") return new UparkException("contrasena_debil");
            if (code is "otp_expired") return new UparkException("codigo_vencido");
            if (code is "over_email_send_rate_limit" or "over_request_rate_limit") return new UparkException("demasiados_intentos");
        }
        catch (JsonException) { /* sin cuerpo JSON */ }
        return new UparkException(generic);
    }

    public async Task SignUpAsync(string email, string password, string nombre)
    {
        var (st, body) = await SendAsync(HttpMethod.Post, $"{Base}/auth/v1/signup",
            new { email = EmailRules.Normalize(email), password, data = new { nombre = nombre.Trim() } });
        if (st is HttpStatusCode.OK) return; // por seguridad también se responde 200 si el correo ya existe
        throw Fail(st, body, "registro");
    }

    public async Task ResendSignUpCodeAsync(string email)
    {
        var (st, body) = await SendAsync(HttpMethod.Post, $"{Base}/auth/v1/resend", new { type = "signup", email = EmailRules.Normalize(email) });
        if (!st.Equals(HttpStatusCode.OK)) throw Fail(st, body, "reenvio");
    }

    public async Task VerifySignUpAsync(string email, string code)
    {
        var (st, body) = await SendAsync(HttpMethod.Post, $"{Base}/auth/v1/verify",
            new { type = "signup", email = EmailRules.Normalize(email), token = CodeRules.Digits(code) });
        if (st != HttpStatusCode.OK) throw Fail(st, body, "codigo_incorrecto");
        await SetSessionFromAsync(body);
    }

    public async Task<SignInResult> SignInAsync(string email, string password)
    {
        var (st, body) = await SendAsync(HttpMethod.Post, $"{Base}/functions/v1/auth-login",
            new { email = EmailRules.Normalize(email), password });
        if (st == HttpStatusCode.OK)
        {
            await SetSessionFromAsync(body);
            return new SignInResult(true, false, null);
        }
        if (st == HttpStatusCode.TooManyRequests)
        {
            DateTimeOffset? hasta = null;
            try
            {
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("hasta", out var h) && h.ValueKind == JsonValueKind.String) hasta = h.GetDateTimeOffset();
            }
            catch (JsonException) { }
            return new SignInResult(false, true, hasta);
        }
        if ((int)st >= 500) throw new OfflineException();
        return new SignInResult(false, false, null);
    }

    public async Task<bool> ReauthenticateAsync(string password)
    {
        var email = Current?.Email;
        if (email is null) return false;
        var r = await SignInAsync(email, password);
        return r.Ok;
    }

    public async Task SignOutAsync()
    {
        var token = Current?.AccessToken;
        Current = null;
        await _store.ClearAsync();
        Changed?.Invoke();
        if (token is not null)
        {
            try { await SendAsync(HttpMethod.Post, $"{Base}/auth/v1/logout?scope=local", null, token); }
            catch (UparkException) { /* sin red: la sesión local ya se borró */ }
        }
    }

    public async Task SignOutOthersAsync()
    {
        var token = await GetAccessTokenAsync();
        if (token is null) return;
        await SendAsync(HttpMethod.Post, $"{Base}/auth/v1/logout?scope=others", null, token);
    }

    public async Task RequestRecoveryAsync(string email)
    {
        // Misma respuesta exista o no la cuenta.
        var (st, body) = await SendAsync(HttpMethod.Post, $"{Base}/auth/v1/recover", new { email = EmailRules.Normalize(email) });
        if (st == HttpStatusCode.TooManyRequests || (int)st >= 500) throw Fail(st, body);
    }

    public async Task VerifyRecoveryAsync(string email, string code)
    {
        var (st, body) = await SendAsync(HttpMethod.Post, $"{Base}/auth/v1/verify",
            new { type = "recovery", email = EmailRules.Normalize(email), token = CodeRules.Digits(code) });
        if (st != HttpStatusCode.OK) throw Fail(st, body, "codigo_incorrecto");
        await SetSessionFromAsync(body);
    }

    public async Task UpdatePasswordAsync(string newPassword)
    {
        var token = await GetAccessTokenAsync() ?? throw new UparkException("no_autenticado");
        var (st, body) = await SendAsync(HttpMethod.Put, $"{Base}/auth/v1/user", new { password = newPassword }, token);
        if (st != HttpStatusCode.OK) throw Fail(st, body, "contrasena");
        // Al cambiar la contraseña se cierran las demás sesiones.
        try { await SendAsync(HttpMethod.Post, $"{Base}/auth/v1/logout?scope=others", null, token); }
        catch (UparkException) { }
    }

    public async Task<string?> GetAccessTokenAsync()
    {
        if (Current is null) return null;
        if (Current.ExpiresAt - _clock.Now < TimeSpan.FromSeconds(60)) await RefreshAsync();
        return Current?.AccessToken;
    }

    private async Task RefreshAsync()
    {
        await _refreshLock.WaitAsync();
        try
        {
            var cur = Current;
            if (cur is null || cur.ExpiresAt - _clock.Now >= TimeSpan.FromSeconds(60)) return; // otro hilo ya renovó
            var (st, body) = await SendAsync(HttpMethod.Post, $"{Base}/auth/v1/token?grant_type=refresh_token", new { refresh_token = cur.RefreshToken });
            if (st == HttpStatusCode.OK)
            {
                await SetSessionFromAsync(body);
            }
            else if (st is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                Current = null;
                await _store.ClearAsync();
                Changed?.Invoke();
            }
        }
        catch (OfflineException)
        {
            // Sin red: se conserva la sesión; las llamadas fallarán como «sin conexión» y se reintenta después.
        }
        finally { _refreshLock.Release(); }
    }
}
