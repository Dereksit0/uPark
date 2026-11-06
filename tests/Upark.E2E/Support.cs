using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Upark.E2E;

/// <summary>
/// Entorno de E2E: Supabase local (supabase start + seed.sql) y la web publicada servida en UPARK_E2E_URL.
/// Variables: UPARK_E2E_URL, UPARK_SUPABASE_URL, UPARK_SUPABASE_ANON_KEY, UPARK_SUPABASE_SERVICE_KEY.
/// La clave de servicio solo se usa aquí, en pruebas, para preparar datos; nunca en la app.
/// </summary>
public static class Env
{
    public static string App => Environment.GetEnvironmentVariable("UPARK_E2E_URL") ?? "http://127.0.0.1:5000";
    public static string Api => Environment.GetEnvironmentVariable("UPARK_SUPABASE_URL") ?? "http://127.0.0.1:54321";
    public static string Anon => Environment.GetEnvironmentVariable("UPARK_SUPABASE_ANON_KEY") ?? "";
    public static string Service => Environment.GetEnvironmentVariable("UPARK_SUPABASE_SERVICE_KEY") ?? "";
    public static string Mail => Environment.GetEnvironmentVariable("UPARK_MAIL_URL") ?? "http://127.0.0.1:54324";
    public const string Password = "Prueba2026x";
}

public sealed class Backend
{
    private static readonly HttpClient Http = new();

    private static HttpRequestMessage Req(HttpMethod m, string path, object? body = null, bool svc = true)
    {
        var r = new HttpRequestMessage(m, Env.Api + path);
        r.Headers.Add("apikey", svc ? Env.Service : Env.Anon);
        r.Headers.Add("Authorization", "Bearer " + (svc ? Env.Service : Env.Anon));
        if (body is not null) r.Content = JsonContent.Create(body);
        return r;
    }

    public static async Task<Guid> CreateUserAsync(string email, string nombre, string role = "user", bool conVehiculo = true, string placas = "E2E-123-X")
    {
        var res = await Http.SendAsync(Req(HttpMethod.Post, "/auth/v1/admin/users",
            new { email, password = Env.Password, email_confirm = true, user_metadata = new { nombre } }));
        res.EnsureSuccessStatusCode();
        var id = Guid.Parse(JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetString()!);
        if (role != "user") (await Http.SendAsync(Req(HttpMethod.Patch, $"/rest/v1/profiles?id=eq.{id}", new { role }))).EnsureSuccessStatusCode();
        if (conVehiculo) (await Http.SendAsync(Req(HttpMethod.Post, "/rest/v1/vehicles", new { user_id = id, placas, tipo = "auto" }))).EnsureSuccessStatusCode();
        return id;
    }

    public static async Task<JsonElement> RpcAsync(string fn, object? args = null)
    {
        var res = await Http.SendAsync(Req(HttpMethod.Post, "/rest/v1/rpc/" + fn, args ?? new { }));
        var text = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"{fn}: {text}");
        return string.IsNullOrWhiteSpace(text) ? default : JsonDocument.Parse(text).RootElement.Clone();
    }

    public static async Task<JsonElement> GetAsync(string path)
    {
        var res = await Http.SendAsync(Req(HttpMethod.Get, "/rest/v1/" + path));
        res.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    public static async Task PostAsync(string path, object body) => (await Http.SendAsync(Req(HttpMethod.Post, "/rest/v1/" + path, body))).EnsureSuccessStatusCode();

    public static async Task<Guid> SlotIdAsync(string lot, string seccion, string codigo)
    {
        var rows = await GetAsync($"slot_map?select=id,codigo,section_id&codigo=eq.{codigo}");
        var secs = await GetAsync($"sections?select=id,nombre,lots(nombre)&nombre=eq.{Uri.EscapeDataString(seccion)}");
        var secId = secs.EnumerateArray().First(s => s.GetProperty("lots").GetProperty("nombre").GetString() == lot).GetProperty("id").GetString();
        return Guid.Parse(rows.EnumerateArray().First(r => r.GetProperty("section_id").GetString() == secId).GetProperty("id").GetString()!);
    }

    /// <summary>Lee el código de 6 dígitos del último correo (Mailpit/Inbucket de Supabase local).</summary>
    public static async Task<string> CodigoPorCorreoAsync(string email)
    {
        for (var i = 0; i < 30; i++)
        {
            var json = await Http.GetStringAsync($"{Env.Mail}/api/v1/search?query=" + Uri.EscapeDataString($"to:{email}"));
            var msgs = JsonDocument.Parse(json).RootElement.GetProperty("messages");
            if (msgs.GetArrayLength() > 0)
            {
                var id = msgs[0].GetProperty("ID").GetString();
                var body = await Http.GetStringAsync($"{Env.Mail}/api/v1/message/{id}");
                var m = Regex.Match(JsonDocument.Parse(body).RootElement.GetProperty("Text").GetString() ?? "", @"\b(\d{6})\b");
                if (m.Success) return m.Groups[1].Value;
            }
            await Task.Delay(1000);
        }
        throw new TimeoutException("No llegó el correo con el código.");
    }

    public static string NuevoCorreo(string prefijo) => $"{prefijo}{Guid.NewGuid():N}@correo.test";
}

/// <summary>Un navegador por clase de pruebas.</summary>
public abstract class E2EBase : IAsyncLifetime
{
    protected IPlaywright Pw = default!;
    protected IBrowser Browser = default!;

    public async Task InitializeAsync()
    {
        Pw = await Playwright.CreateAsync();
        Browser = await Pw.Chromium.LaunchAsync(new() { Headless = true });
    }

    public async Task DisposeAsync()
    {
        await Browser.CloseAsync();
        Pw.Dispose();
    }

    /// <summary>Contexto móvil con GPS en 0,0 (el seed deja las coordenadas de los estacionamientos en 0,0).</summary>
    protected Task<IBrowserContext> NuevoContextoAsync(bool movil = true) => Browser.NewContextAsync(new()
    {
        ViewportSize = movil ? new() { Width = 390, Height = 844 } : new() { Width = 1280, Height = 800 },
        Locale = "es-MX",
        TimezoneId = "America/Mexico_City",
        Geolocation = new() { Latitude = 0, Longitude = 0, Accuracy = 5 },
        Permissions = new[] { "geolocation" },
    });

    protected static async Task LoginAsync(IPage page, string email)
    {
        await page.GotoAsync(Env.App + "/login");
        await page.GetByLabel("Correo electrónico").FillAsync(email);
        await page.GetByLabel("Contraseña").First.FillAsync(Env.Password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Iniciar sesión" }).ClickAsync();
        await page.WaitForURLAsync("**/estacionamientos", new() { Timeout = 30000 });
    }

    protected static async Task<string> AxeAsync(IPage page)
    {
        await page.AddScriptTagAsync(new() { Content = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Assets", "axe.min.js")) });
        return await page.EvaluateAsync<string>(
            "async () => { const r = await axe.run(document, { runOnly: ['wcag2a','wcag2aa','wcag21aa','best-practice'] }); return JSON.stringify(r.violations.filter(v => v.impact === 'serious' || v.impact === 'critical').map(v => v.id + ': ' + v.nodes[0].html.slice(0, 100))); }");
    }
}
