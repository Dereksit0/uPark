using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Upark.Core.Abstractions;
using Upark.Shared.Services;

namespace Upark.Shared.Tests;

/// <summary>Contexto bUnit con los servicios compartidos y dobles de prueba.</summary>
public abstract class UparkTestBase : TestContext
{
    protected readonly FakeApi Api = new();
    protected readonly FakeAuth AuthSvc = new();
    protected readonly FakeClock ClockSvc = new();
    protected readonly FakeConnectivity Net = new();
    protected readonly FakeRealtime Rt = new();
    protected readonly FakeCache Cache = new();
    protected readonly FakeScanner Scanner = new();
    protected readonly FakeLocation Location = new();

    protected UparkTestBase()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<IClock>(ClockSvc);
        Services.AddSingleton(new AppConfig("http://localhost:54321", "anon-publica", "1.0.0", "test"));
        Services.AddSingleton<IUparkApi>(Api);
        Services.AddSingleton<IAuthService>(AuthSvc);
        Services.AddSingleton<IConnectivityService>(Net);
        Services.AddSingleton<IRealtimeClient>(Rt);
        Services.AddSingleton<ICacheStore>(Cache);
        Services.AddSingleton<IQrScanner>(Scanner);
        Services.AddSingleton<ILocationService>(Location);
        Services.AddSingleton<UparkJs>();
        Services.AddSingleton<ToastService>();
        Services.AddSingleton<FlowState>();
        Services.AddSingleton<AppState>();
    }

    protected AppState State => Services.GetRequiredService<AppState>();
    protected ToastService Toasts => Services.GetRequiredService<ToastService>();
    protected Microsoft.AspNetCore.Components.NavigationManager Nav => Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();

    /// <summary>Carga el perfil, ajustes, catálogo y conteos como lo haría AppLayout.</summary>
    protected async Task SesionAsync()
    {
        await State.InitializeAsync();
        await State.LoadSessionDataAsync();
    }
}
