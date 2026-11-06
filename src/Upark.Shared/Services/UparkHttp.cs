using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Upark.Core.Abstractions;
using Upark.Core.Models;
using Upark.Core.Rules;

namespace Upark.Shared.Services;

/// <summary>
/// Cliente HTTP mínimo para PostgREST/GoTrue/Edge Functions de Supabase. Se eligió REST directo en lugar de
/// supabase-csharp para mantener el paquete WASM pequeño y evitar dependencias reflexivas (ver docs/DECISIONES.md).
/// Nunca recibe la clave service_role: solo la anon (pública) y el JWT del usuario.
/// </summary>
public sealed class UparkHttp
{
    private readonly HttpClient _http;
    private readonly AppConfig _cfg;
    private readonly Func<Task<string?>> _token;

    public UparkHttp(HttpClient http, AppConfig cfg, Func<Task<string?>> tokenProvider)
    {
        _http = http;
        _cfg = cfg;
        _token = tokenProvider;
    }

    public string BaseUrl => _cfg.SupabaseUrl.TrimEnd('/');

    private async Task<HttpRequestMessage> BuildAsync(HttpMethod method, string url, object? body, bool useUserToken, IDictionary<string, string>? headers)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.TryAddWithoutValidation("apikey", _cfg.SupabaseAnonKey);
        var token = useUserToken ? await _token() : null;
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token ?? _cfg.SupabaseAnonKey);
        if (headers is not null)
            foreach (var h in headers) req.Headers.TryAddWithoutValidation(h.Key, h.Value);
        if (body is not null)
            req.Content = new StringContent(JsonSerializer.Serialize(body, UparkJson.Options), Encoding.UTF8, "application/json");
        return req;
    }

    public async Task<string> SendAsync(HttpMethod method, string url, object? body = null, bool useUserToken = true,
        IDictionary<string, string>? headers = null, CancellationToken ct = default)
    {
        HttpResponseMessage res;
        try
        {
            using var req = await BuildAsync(method, url, body, useUserToken, headers);
            res = await _http.SendAsync(req, ct);
        }
        catch (UparkException) { throw; }
        catch (HttpRequestException) { throw new OfflineException(); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new OfflineException(); }

        using (res)
        {
            var text = await res.Content.ReadAsStringAsync(ct);
            if (res.IsSuccessStatusCode) return text;
            throw ParseError(res.StatusCode, text);
        }
    }

    public static UparkException ParseError(HttpStatusCode status, string body)
    {
        string? message = null, code = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            var r = doc.RootElement;
            if (r.ValueKind == JsonValueKind.Object)
            {
                message = r.TryGetProperty("message", out var m) ? m.GetString() : r.TryGetProperty("msg", out var m2) ? m2.GetString() : null;
                code = r.TryGetProperty("code", out var c) ? c.ToString() : r.TryGetProperty("error_code", out var c2) ? c2.GetString() : null;
            }
        }
        catch (JsonException) { /* cuerpo no JSON */ }

        if (status == HttpStatusCode.Unauthorized || code is "PGRST301" or "PGRST303" || (message?.Contains("JWT", StringComparison.OrdinalIgnoreCase) ?? false))
            return new UparkException("no_autenticado", message);
        if (status == HttpStatusCode.Forbidden || code == "42501") return new UparkException("solo_admin", message);
        if (status == HttpStatusCode.TooManyRequests) return new UparkException("demasiados_intentos", message);
        if ((int)status >= 500 && code is null) return new OfflineException();
        // Las funciones SQL lanzan «raise exception 'codigo'»: el código llega como mensaje.
        if (message is not null && System.Text.RegularExpressions.Regex.IsMatch(message, "^[a-z_]+$"))
            return new UparkException(message);
        return new UparkException(code ?? "desconocido", message);
    }

    // ---- PostgREST ----
    public async Task<T> GetAsync<T>(string path, CancellationToken ct = default)
    {
        var text = await SendAsync(HttpMethod.Get, $"{BaseUrl}/rest/v1/{path}", ct: ct);
        return JsonSerializer.Deserialize<T>(text, UparkJson.Options) ?? throw new UparkException("desconocido", "Respuesta vacía");
    }

    public async Task<T> PostAsync<T>(string path, object body, bool representation = true, string? prefer = null, CancellationToken ct = default)
    {
        var text = await SendAsync(HttpMethod.Post, $"{BaseUrl}/rest/v1/{path}", body, headers: Prefer(representation, prefer), ct: ct);
        return JsonSerializer.Deserialize<T>(text, UparkJson.Options) ?? throw new UparkException("desconocido", "Respuesta vacía");
    }

    public Task PostAsync(string path, object body, string? prefer = null, CancellationToken ct = default)
        => SendAsync(HttpMethod.Post, $"{BaseUrl}/rest/v1/{path}", body, headers: Prefer(false, prefer), ct: ct);

    public Task PatchAsync(string path, object body, CancellationToken ct = default)
        => SendAsync(HttpMethod.Patch, $"{BaseUrl}/rest/v1/{path}", body, headers: Prefer(false, null), ct: ct);

    public Task DeleteAsync(string path, CancellationToken ct = default)
        => SendAsync(HttpMethod.Delete, $"{BaseUrl}/rest/v1/{path}", headers: Prefer(false, null), ct: ct);

    private static Dictionary<string, string> Prefer(bool representation, string? extra)
    {
        var parts = new List<string>();
        parts.Add(representation ? "return=representation" : "return=minimal");
        if (extra is not null) parts.Add(extra);
        return new Dictionary<string, string> { ["Prefer"] = string.Join(",", parts) };
    }

    public async Task<T> RpcAsync<T>(string fn, object? args = null, CancellationToken ct = default)
    {
        var text = await SendAsync(HttpMethod.Post, $"{BaseUrl}/rest/v1/rpc/{fn}", args ?? new { }, ct: ct);
        if (string.IsNullOrWhiteSpace(text)) return default!;
        return JsonSerializer.Deserialize<T>(text, UparkJson.Options)!;
    }

    public Task RpcAsync(string fn, object? args = null, CancellationToken ct = default)
        => SendAsync(HttpMethod.Post, $"{BaseUrl}/rest/v1/rpc/{fn}", args ?? new { }, ct: ct);

    /// <summary>RPC sin sesión (get_app_status): usa solo la clave anon.</summary>
    public async Task<T> RpcAnonAsync<T>(string fn, object? args = null, CancellationToken ct = default)
    {
        var text = await SendAsync(HttpMethod.Post, $"{BaseUrl}/rest/v1/rpc/{fn}", args ?? new { }, useUserToken: false, ct: ct);
        return JsonSerializer.Deserialize<T>(text, UparkJson.Options)!;
    }
}
