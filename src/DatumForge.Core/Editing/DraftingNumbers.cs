using System.Globalization;

namespace DatumForge.Core.Editing;

/// <summary>Presentation and discrete steps only. Model coordinates retain their original doubles.</summary>
public static class DraftingNumbers
{
    private const MidpointRounding Midpoint = MidpointRounding.ToEven;
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    internal static double Integer(double value) => Math.Round(value, Midpoint);

    // Use the shortest round-trip decimal spelling for decimal ties such as 2.675.
    // Parsing the exact binary expansion instead would round that input down to 2.67.
    private static bool TryDecimal(double value, out decimal number) =>
        decimal.TryParse(value.ToString("R", Invariant), NumberStyles.Float, Invariant, out number);

    internal static double Steps(double value, double spacing)
    {
        var ratio = value / spacing;
        // Division can put a decimal midpoint one binary step to either side.
        if (Math.Abs(Math.Abs(ratio % 1) - .5) <= GeometryTolerance.Resolution(ratio) * 2 &&
            Math.Abs(ratio) < 1e15 && spacing >= 1e-12 &&
            TryDecimal(value, out var v) && TryDecimal(spacing, out var s))
            return (double)decimal.Round(v / s, Midpoint);
        return Integer(ratio);
    }

    internal static string Fixed(double value, int places)
    {
        if (Math.Abs(value) >= 1e16 || !TryDecimal(value, out var number))
            return value.ToString($"F{places}", Invariant);
        var rounded = decimal.Round(number, places, Midpoint);
        return (rounded == 0 ? 0m : rounded).ToString($"F{places}", Invariant);
    }

    public static string Compact(double value, int places = 3) =>
        places == 0 ? Fixed(value, 0) : Fixed(value, places).TrimEnd('0').TrimEnd('.');
}
