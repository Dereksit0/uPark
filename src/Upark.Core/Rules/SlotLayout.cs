using System.Text.RegularExpressions;
using Upark.Core.Models;

namespace Upark.Core.Rules;

public sealed record PositionedSlot(SlotInfo Slot, int X, int Y, int Ancho, int Alto);

public sealed record SlotLayoutResult(IReadOnlyList<PositionedSlot> Slots, int Ancho, int Alto);

/// <summary>
/// Dibuja el plano en una cuadrícula: la letra del código es la fila y el número la columna (B-14 = fila B, cajón 14).
/// Si el administrador definió posiciones (<c>pos_x/pos_y</c>) se respetan; si no, se calculan.
/// Las filas se agrupan de dos en dos (cajón contra cajón) con un pasillo entre cada par.
/// </summary>
public static partial class SlotLayout
{
    public const int Ancho = 46, Alto = 62, Hueco = 6, Pasillo = 44, Margen = 16;

    [GeneratedRegex(@"^([A-Za-z]+)[-\s]?(\d+)$")]
    private static partial Regex CodigoRegex();

    public static (string Fila, int Numero)? Parse(string codigo)
    {
        var m = CodigoRegex().Match((codigo ?? "").Trim());
        return m.Success ? (m.Groups[1].Value.ToUpperInvariant(), int.Parse(m.Groups[2].Value)) : null;
    }

    public static SlotLayoutResult Calcular(IReadOnlyList<SlotInfo> slots)
    {
        if (slots.Count == 0) return new SlotLayoutResult(Array.Empty<PositionedSlot>(), 0, 0);

        var colocados = new List<PositionedSlot>(slots.Count);
        if (slots.All(s => s.PosX is not null && s.PosY is not null))
        {
            foreach (var s in slots) colocados.Add(new PositionedSlot(s, s.PosX!.Value, s.PosY!.Value, s.Ancho ?? Ancho, s.Alto ?? Alto));
        }
        else
        {
            var filas = slots.Select(s => Parse(s.Codigo)?.Fila ?? "~").Distinct().OrderBy(f => f, StringComparer.Ordinal).ToList();
            var indiceFila = filas.Select((f, i) => (f, i)).ToDictionary(x => x.f, x => x.i);
            var sinNumero = 0;
            foreach (var s in slots.OrderBy(s => s.Codigo, StringComparer.Ordinal))
            {
                var p = Parse(s.Codigo);
                var fila = indiceFila[p?.Fila ?? "~"];
                var col = p is { } pp ? pp.Numero - 1 : sinNumero++;
                var x = Margen + col * (Ancho + Hueco);
                var y = Margen + fila * (Alto + Hueco) + (fila / 2) * Pasillo;
                colocados.Add(new PositionedSlot(s, x, y, Ancho, Alto));
            }
        }

        var w = colocados.Max(c => c.X + c.Ancho) + Margen;
        var h = colocados.Max(c => c.Y + c.Alto) + Margen;
        return new SlotLayoutResult(colocados, w, h);
    }
}
