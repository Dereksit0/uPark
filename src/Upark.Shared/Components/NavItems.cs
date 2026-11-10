namespace Upark.Shared.Components;

/// <summary>Pestañas principales y su regla de «activa» (por prefijo de ruta).</summary>
public static class NavItems
{
    public sealed record Item(string Href, string Label, string Icon, string[] Prefixes);

    public static readonly Item[] Principales =
    {
        new("/estacionamientos", "Disponibilidad", "parking", new[] { "/estacionamiento", "/reservar" }),
        new("/reservas", "Reservas", "list", new[] { "/reserva" }),
        new("/escanear", "Escanear", "scan", new[] { "/escanear" }),
        new("/avisos", "Avisos", "bell", new[] { "/avisos" }),
        new("/cuenta", "Perfil", "user", new[] { "/cuenta" }),
    };

    /// <summary>¿La ruta actual pertenece a esta pestaña? Ej.: /reserva/{id}/llegada -> Reservas.</summary>
    public static bool Activa(Item item, string path)
    {
        path = "/" + path.Trim('/');
        return item.Prefixes.Any(p => path.Equals(p, StringComparison.OrdinalIgnoreCase) || path.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase)
            || (p == "/reserva" && path.Equals("/reservas", StringComparison.OrdinalIgnoreCase)));
    }

    public static string PathOf(string uri, string baseUri)
    {
        var rel = uri.StartsWith(baseUri, StringComparison.OrdinalIgnoreCase) ? uri[baseUri.Length..] : uri;
        var q = rel.IndexOfAny(new[] { '?', '#' });
        return "/" + (q >= 0 ? rel[..q] : rel).Trim('/');
    }
}
