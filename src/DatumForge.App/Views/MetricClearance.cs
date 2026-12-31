namespace DatumForge.App.Views;

internal enum HoleFit { Close, Normal, Loose }

// ISO 273:1979 nominal screw and clearance diameters in millimeters.
// Close, Normal and Loose correspond to the fine, medium and coarse series.
internal sealed record MetricClearance(double Screw, double Close, double Normal, double Loose)
{
    internal string Name => FormattableString.Invariant($"M{Screw}");

    internal double Diameter(HoleFit fit) => fit switch
    {
        HoleFit.Close => Close,
        HoleFit.Normal => Normal,
        HoleFit.Loose => Loose,
        _ => throw new ArgumentOutOfRangeException(nameof(fit))
    };

    internal static IReadOnlyList<MetricClearance> Sizes { get; } =
    [
        new(1, 1.1, 1.2, 1.3), new(1.2, 1.3, 1.4, 1.5), new(1.4, 1.5, 1.6, 1.8),
        new(1.6, 1.7, 1.8, 2), new(1.8, 2, 2.1, 2.2), new(2, 2.2, 2.4, 2.6),
        new(2.5, 2.7, 2.9, 3.1), new(3, 3.2, 3.4, 3.6), new(3.5, 3.7, 3.9, 4.2),
        new(4, 4.3, 4.5, 4.8), new(4.5, 4.8, 5, 5.3), new(5, 5.3, 5.5, 5.8),
        new(6, 6.4, 6.6, 7), new(7, 7.4, 7.6, 8), new(8, 8.4, 9, 10),
        new(10, 10.5, 11, 12), new(12, 13, 13.5, 14.5), new(14, 15, 15.5, 16.5),
        new(16, 17, 17.5, 18.5), new(18, 19, 20, 21), new(20, 21, 22, 24),
        new(22, 23, 24, 26), new(24, 25, 26, 28), new(27, 28, 30, 32),
        new(30, 31, 33, 35), new(33, 34, 36, 38), new(36, 37, 39, 42),
        new(39, 40, 42, 45), new(42, 43, 45, 48), new(45, 46, 48, 52),
        new(48, 50, 52, 56), new(52, 54, 56, 62), new(56, 58, 62, 66),
        new(60, 62, 66, 70), new(64, 66, 70, 74), new(68, 70, 74, 78),
        new(72, 74, 78, 82), new(76, 78, 82, 86), new(80, 82, 86, 91),
        new(85, 87, 91, 96), new(90, 93, 96, 101), new(95, 98, 101, 107),
        new(100, 104, 107, 112), new(105, 109, 112, 117), new(110, 114, 117, 122),
        new(115, 119, 122, 127), new(120, 124, 127, 132), new(125, 129, 132, 137),
        new(130, 134, 137, 144), new(140, 144, 147, 155), new(150, 155, 158, 165)
    ];
}
