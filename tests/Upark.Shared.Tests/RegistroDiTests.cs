using System.Reflection;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Upark.Core.Abstractions;

namespace Upark.Shared.Tests;

/// <summary>
/// Garantiza que AddUparkShared registra todo lo que piden las pantallas con [Inject] / @inject
/// (un servicio faltante solo se nota al abrir la pantalla en la app real).
/// </summary>
public class RegistroDiTests
{
    private sealed class FakeJs : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => default;
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => default;
    }

    [Fact]
    public void Todas_las_dependencias_de_las_pantallas_estan_registradas()
    {
        var services = new ServiceCollection();
        services.AddSingleton(new AppConfig("http://localhost", "anon", "1.0.0", "test"));
        services.AddSingleton<HttpClient>();
        services.AddSingleton<IJSRuntime>(new FakeJs());
        services.AddUparkShared();
        // NavigationManager lo aporta el host de Blazor; aquí basta con reconocerlo.
        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = false });
        var isService = provider.GetRequiredService<IServiceProviderIsService>();

        var faltan = new List<string>();
        foreach (var tipo in typeof(Upark.Shared.UparkRouter).Assembly.GetTypes().Where(t => typeof(IComponent).IsAssignableFrom(t) && !t.IsAbstract))
        {
            var props = tipo.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(p => p.GetCustomAttribute<InjectAttribute>() is not null);
            foreach (var p in props)
            {
                if (p.PropertyType == typeof(NavigationManager) || p.PropertyType == typeof(IJSRuntime)) continue;
                if (!isService.IsService(p.PropertyType)) faltan.Add($"{tipo.Name} necesita {p.PropertyType.Name}");
            }
        }
        Assert.Empty(faltan);
    }
}
