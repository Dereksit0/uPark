using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Upark.App.Platform;
using Upark.Core.Abstractions;
using Upark.Shared;

namespace Upark.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
        builder.Services.AddMauiBlazorWebView();

        // Configuración pública (URL y clave anónima de Supabase) empacada con la app.
        // Preferencia: appsettings.Local.json (desarrollo, fuera de git) y luego appsettings.json (CI/producción).
        var cfg = LeerConfig();
        var version = Assembly.GetExecutingAssembly().GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "1.0.0";
        builder.Services.AddSingleton(new AppConfig(cfg.Url, cfg.AnonKey, version, DeviceInfo.Platform.ToString().ToLowerInvariant()));
        builder.Services.AddSingleton(new HttpClient());

        // Implementaciones nativas (se registran antes de AddUparkShared, que usa TryAdd).
        builder.Services.AddScoped<ISessionStore, SecureStorageSessionStore>();
        builder.Services.AddScoped<ILocationService, MauiLocationService>();
        builder.Services.AddScoped<IConnectivityService, MauiConnectivityService>();
        builder.Services.AddUparkShared();

        WebViewPermissions.Configure();

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif
        return builder.Build();
    }

    private static (string Url, string AnonKey) LeerConfig()
    {
        foreach (var nombre in new[] { "appsettings.Local.json", "appsettings.json" })
        {
            try
            {
                using var s = FileSystem.OpenAppPackageFileAsync(nombre).GetAwaiter().GetResult();
                using var doc = JsonDocument.Parse(s);
                var sb = doc.RootElement.GetProperty("Supabase");
                var url = sb.GetProperty("Url").GetString() ?? "";
                var key = sb.GetProperty("AnonKey").GetString() ?? "";
                if (!string.IsNullOrWhiteSpace(url) && !string.IsNullOrWhiteSpace(key)) return (url, key);
            }
            catch (Exception) { /* el archivo no existe en este empaquetado: se prueba el siguiente */ }
        }
        return ("", "");
    }
}
