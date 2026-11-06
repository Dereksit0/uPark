using System.Text.RegularExpressions;

namespace Upark.Core.Rules;

public readonly record struct PasswordCheck(bool Largo, bool Mayuscula, bool Minuscula, bool Numero)
{
    public bool Valida => Largo && Mayuscula && Minuscula && Numero;
}

public static class PasswordRules
{
    public const int Minimo = 8;

    public static PasswordCheck Check(string? password)
    {
        var p = password ?? "";
        return new PasswordCheck(p.Length >= Minimo, p.Any(char.IsUpper), p.Any(char.IsLower), p.Any(char.IsDigit));
    }
}

public static partial class PlateRules
{
    [GeneratedRegex("^[A-Z0-9-]{5,10}$")]
    private static partial Regex PlateRegex();

    /// <summary>Mayúsculas, sin espacios.</summary>
    public static string Normalize(string? placas) => Regex.Replace((placas ?? "").Trim(), @"\s+", "").ToUpperInvariant();

    public static bool IsValid(string? placas) => PlateRegex().IsMatch(Normalize(placas));
}

public static partial class EmailRules
{
    [GeneratedRegex(@"^[^\s@]+@[^\s@]+\.[^\s@]{2,}$")]
    private static partial Regex EmailRegex();

    public static string Normalize(string? email) => (email ?? "").Trim().ToLowerInvariant();

    public static bool IsValid(string? email) => EmailRegex().IsMatch(Normalize(email)) && Normalize(email).Length <= 254;

    /// <summary>«derek@gmail.com» -> «d•••@gmail.com».</summary>
    public static string Mask(string? email)
    {
        var e = Normalize(email);
        var at = e.IndexOf('@');
        if (at <= 0) return "tu correo";
        return e[0] + "•••" + e[at..];
    }
}

public static class CodeRules
{
    public const int Largo = 6;

    public static string Digits(string? s) => new((s ?? "").Where(char.IsDigit).ToArray());

    public static bool IsComplete(string? s) => Digits(s).Length == Largo;
}
