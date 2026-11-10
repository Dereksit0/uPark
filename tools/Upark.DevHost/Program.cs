using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.StaticFiles;

// Uso: dotnet run --project tools/Upark.DevHost -- --web publish/web/wwwroot --supabase http://127.0.0.1:54321 --port 5443
var opts = ParseArgs(args);
var webDir = Path.GetFullPath(opts.GetValueOrDefault("web", "publish/web/wwwroot"));
var supabase = opts.GetValueOrDefault("supabase", "http://127.0.0.1:54321");
var port = int.Parse(opts.GetValueOrDefault("port", "5443"));
if (!Directory.Exists(webDir)) { Console.Error.WriteLine($"No existe {webDir}. Publica primero la web."); return 1; }

var ips = LanIps();
var caDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "upark-dev-ca");
Directory.CreateDirectory(caDir);
var (ca, caCrt) = LoadOrCreateCa(caDir);
var server = CreateServerCert(ca, ips);

// Cabeceras de seguridad de vercel.json (la misma CSP que producción)
var headers = new Dictionary<string, string>();
var vj = Path.Combine(webDir, "vercel.json");
if (File.Exists(vj))
{
    using var doc = JsonDocument.Parse(File.ReadAllText(vj));
    foreach (var h in doc.RootElement.GetProperty("headers").EnumerateArray())
        if (h.GetProperty("source").GetString() == "/(.*)")
            foreach (var kv in h.GetProperty("headers").EnumerateArray())
                headers[kv.GetProperty("key").GetString()!] = kv.GetProperty("value").GetString()!;
}

var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = Array.Empty<string>() });
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.ConfigureKestrel(k => k.ListenAnyIP(port, o => o.UseHttps(server)));

string[] prefijos = { "auth", "rest", "realtime", "functions", "storage" };
builder.Services.AddReverseProxy().LoadFromMemory(
    prefijos.Select(p => new Yarp.ReverseProxy.Configuration.RouteConfig
    {
        RouteId = p,
        ClusterId = "supabase",
        Match = new() { Path = $"/{p}/{{**resto}}" },
    }).ToList(),
    new[]
    {
        new Yarp.ReverseProxy.Configuration.ClusterConfig
        {
            ClusterId = "supabase",
            Destinations = new Dictionary<string, Yarp.ReverseProxy.Configuration.DestinationConfig> { ["d"] = new() { Address = supabase } },
        },
    });

var app = builder.Build();

app.Use(async (ctx, next) =>
{
    foreach (var (k, v) in headers) ctx.Response.Headers[k] = v;
    ctx.Response.Headers["Cache-Control"] = "no-store";
    await next();
});

// El teléfono descarga este certificado para confiar en el servidor de desarrollo
app.MapGet("/dev-ca.crt", () => Results.File(caCrt, "application/x-x509-ca-cert", "uPark-dev-ca.crt"));

app.MapReverseProxy();

var ct = new FileExtensionContentTypeProvider();
ct.Mappings[".wasm"] = "application/wasm";
ct.Mappings[".webmanifest"] = "application/manifest+json";
app.UseStaticFiles(new StaticFileOptions { FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(webDir), ContentTypeProvider = ct, ServeUnknownFileTypes = true });
// Fallback de aplicación de una sola página
app.MapFallback(async ctx =>
{
    ctx.Response.ContentType = "text/html; charset=utf-8";
    await ctx.Response.SendFileAsync(Path.Combine(webDir, "index.html"));
});

Console.WriteLine();
Console.WriteLine("uPark DevHost (solo desarrollo)");
foreach (var ip in ips) Console.WriteLine($"  Web:            https://{ip}:{port}");
Console.WriteLine($"  Certificado:    https://{(ips.FirstOrDefault()?.ToString() ?? "localhost")}:{port}/dev-ca.crt   (instálalo en el teléfono)");
Console.WriteLine($"  Supabase local: {supabase}  (reenviado en el mismo origen)");
Console.WriteLine("  Ctrl+C para detener.");
await app.RunAsync();
return 0;

// ---------------- utilidades ----------------
static Dictionary<string, string> ParseArgs(string[] a)
{
    var d = new Dictionary<string, string>();
    for (var i = 0; i + 1 < a.Length; i += 2) if (a[i].StartsWith("--")) d[a[i][2..]] = a[i + 1];
    return d;
}

static List<IPAddress> LanIps()
{
    var res = new List<IPAddress>();
    foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
    {
        if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
        var desc = ni.Description.ToLowerInvariant();
        if (desc.Contains("virtual") || desc.Contains("vethernet") || desc.Contains("wsl") || desc.Contains("hyper-v") || desc.Contains("vpn")) continue;
        foreach (var ua in ni.GetIPProperties().UnicastAddresses)
            if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address) && !ua.Address.ToString().StartsWith("169.254"))
                res.Add(ua.Address);
    }
    return res;
}

static (X509Certificate2 Ca, byte[] Crt) LoadOrCreateCa(string dir)
{
    var pfx = Path.Combine(dir, "ca.pfx");
    if (File.Exists(pfx))
    {
        var c = X509CertificateLoader.LoadPkcs12FromFile(pfx, "upark-dev", X509KeyStorageFlags.Exportable);
        if (c.NotAfter > DateTime.UtcNow.AddDays(30)) return (c, c.Export(X509ContentType.Cert));
    }
    using var rsa = RSA.Create(2048);
    var req = new CertificateRequest("CN=uPark Dev CA (solo desarrollo)", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
    req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
    req.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(req.PublicKey, false));
    var ca = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(5));
    File.WriteAllBytes(pfx, ca.Export(X509ContentType.Pfx, "upark-dev"));
    var loaded = X509CertificateLoader.LoadPkcs12FromFile(pfx, "upark-dev", X509KeyStorageFlags.Exportable);
    return (loaded, loaded.Export(X509ContentType.Cert));
}

static X509Certificate2 CreateServerCert(X509Certificate2 ca, List<IPAddress> ips)
{
    using var rsa = RSA.Create(2048);
    var req = new CertificateRequest("CN=uPark DevHost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    var san = new SubjectAlternativeNameBuilder();
    san.AddDnsName("localhost");
    san.AddIpAddress(IPAddress.Loopback);
    foreach (var ip in ips) san.AddIpAddress(ip);
    req.CertificateExtensions.Add(san.Build());
    req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
    req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
    req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") }, false)); // serverAuth
    var serial = new byte[16]; RandomNumberGenerator.Fill(serial);
    // iOS exige certificados de servidor de 398 días o menos
    using var cert = req.Create(ca, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(300), serial);
    var conClave = cert.CopyWithPrivateKey(rsa);
    return X509CertificateLoader.LoadPkcs12(conClave.Export(X509ContentType.Pfx, "x"), "x");
}
