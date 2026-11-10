using Microsoft.Extensions.DependencyInjection;
using Upark.Core.Abstractions;
using Upark.Shared.Services;

namespace Upark.Shared;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registra los servicios compartidos. Cada cabeza aporta <see cref="AppConfig"/> y, si lo necesita,
    /// reemplaza ISessionStore / ILocationService / IConnectivityService con su implementación nativa
    /// (registrándolas ANTES de llamar a este método: se usa TryAdd).
    /// </summary>
    public static IServiceCollection AddUparkShared(this IServiceCollection services)
    {
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<UparkJs>();
        services.TryAddScopedLocal<ISessionStore, JsSessionStore>();
        services.TryAddScopedLocal<ICacheStore, JsCacheStore>();
        services.TryAddScopedLocal<ILocationService, JsLocationService>();
        services.TryAddScopedLocal<IConnectivityService, JsConnectivityService>();
        services.TryAddScopedLocal<IQrScanner, JsQrScanner>();

        services.AddScoped<IAuthService, SupabaseAuthService>();
        services.AddScoped(sp => new UparkHttp(sp.GetRequiredService<HttpClient>(), sp.GetRequiredService<AppConfig>(),
            () => sp.GetRequiredService<IAuthService>().GetAccessTokenAsync()));
        services.AddScoped<IUparkApi, SupabaseApi>();
        services.AddScoped<IRealtimeClient, RealtimeClient>();
        services.AddScoped<AppState>();
        services.AddScoped<ToastService>();
        services.AddScoped<FlowState>();
        return services;
    }

    private static void TryAddScopedLocal<TService, TImpl>(this IServiceCollection s)
        where TService : class where TImpl : class, TService
    {
        if (!s.Any(d => d.ServiceType == typeof(TService))) s.AddScoped<TService, TImpl>();
    }
}
