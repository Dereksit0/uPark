using System.Reflection;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Upark.Core.Abstractions;
using Upark.Shared;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<UparkRouter>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// La URL y la clave anónima de Supabase son públicas por diseño (la seguridad la da RLS).
// Se leen de wwwroot/appsettings.json, que el build/CI genera a partir de variables de entorno.
var version = Assembly.GetExecutingAssembly().GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "1.0.0";
builder.Services.AddSingleton(new AppConfig(
    builder.Configuration["Supabase:Url"] ?? "",
    builder.Configuration["Supabase:AnonKey"] ?? "",
    version,
    "web"));

builder.Services.AddScoped(_ => new HttpClient());
builder.Services.AddUparkShared();

await builder.Build().RunAsync();
