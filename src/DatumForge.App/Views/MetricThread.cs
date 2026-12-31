namespace DatumForge.App.Views;

// Metric pitches and suggested cutting-tap drills in millimeters.
// Coarse sizes follow Thürmer Tools with the 10.2 mm M12 drill from Rapid Manufacturing.
// See docs/mechanical.md for the charts. Keep the actual drill sizes, including rounding.
internal sealed record MetricThread(double Diameter, double Pitch, double Drill)
{
    internal string Name => FormattableString.Invariant($"M{Diameter}");

    internal static IReadOnlyList<MetricThread> Coarse { get; } =
    [
        new(1, 0.25, 0.75), new(1.2, 0.25, 0.95), new(1.4, 0.3, 1.1),
        new(1.6, 0.35, 1.25), new(1.8, 0.35, 1.45), new(2, 0.4, 1.6),
        new(2.2, 0.45, 1.75), new(2.5, 0.45, 2.05), new(3, 0.5, 2.5),
        new(3.5, 0.6, 2.9), new(4, 0.7, 3.3), new(4.5, 0.75, 3.75),
        new(5, 0.8, 4.2), new(6, 1, 5), new(7, 1, 6),
        new(8, 1.25, 6.8), new(9, 1.25, 7.8), new(10, 1.5, 8.5),
        new(11, 1.5, 9.5), new(12, 1.75, 10.2), new(14, 2, 12),
        new(16, 2, 14), new(18, 2.5, 15.5), new(20, 2.5, 17.5),
        new(22, 2.5, 19.5), new(24, 3, 21), new(27, 3, 24),
        new(30, 3.5, 26.5), new(33, 3.5, 29.5), new(36, 4, 32),
        new(39, 4, 35), new(42, 4.5, 37.5), new(45, 4.5, 40.5),
        new(48, 5, 43), new(52, 5, 47), new(56, 5.5, 50.5),
        new(60, 5.5, 54.5), new(64, 6, 58), new(68, 6, 62)
    ];

    // Fine pitches for the same nominal sizes. Gühring DIN 336 with additional
    // combinations from VÖLKEL. List the largest fine pitch first for each size.
    internal static IReadOnlyList<MetricThread> Fine { get; } =
    [
        new(2.5, 0.35, 2.15), new(3, 0.35, 2.65), new(3.5, 0.35, 3.15),
        new(4, 0.5, 3.5), new(4, 0.35, 3.65), new(4.5, 0.5, 4),
        new(5, 0.75, 4.25), new(5, 0.5, 4.5),
        new(6, 0.75, 5.2), new(6, 0.5, 5.5),
        new(7, 0.75, 6.2), new(7, 0.5, 6.5),
        new(8, 1, 7), new(8, 0.75, 7.2), new(8, 0.5, 7.5),
        new(9, 1, 8), new(9, 0.75, 8.2), new(9, 0.5, 8.5),
        new(10, 1.25, 8.8), new(10, 1, 9), new(10, 0.75, 9.2), new(10, 0.5, 9.5),
        new(11, 1.25, 9.8), new(11, 1, 10), new(11, 0.75, 10.2),
        new(12, 1.5, 10.5), new(12, 1.25, 10.8), new(12, 1, 11), new(12, 0.75, 11.2), new(12, 0.5, 11.5),
        new(14, 1.5, 12.5), new(14, 1.25, 12.8), new(14, 1, 13), new(14, 0.75, 13.25), new(14, 0.5, 13.5),
        new(16, 1.5, 14.5), new(16, 1.25, 14.8), new(16, 1, 15), new(16, 0.75, 15.25), new(16, 0.5, 15.5),
        new(18, 2, 16), new(18, 1.5, 16.5), new(18, 1.25, 16.75), new(18, 1, 17), new(18, 0.75, 17.25), new(18, 0.5, 17.5),
        new(20, 2, 18), new(20, 1.5, 18.5), new(20, 1.25, 18.75), new(20, 1, 19), new(20, 0.75, 19.25), new(20, 0.5, 19.5),
        new(22, 2, 20), new(22, 1.5, 20.5), new(22, 1.25, 20.75), new(22, 1, 21), new(22, 0.75, 21.25), new(22, 0.5, 21.5),
        new(24, 2, 22), new(24, 1.5, 22.5), new(24, 1.25, 22.75), new(24, 1, 23), new(24, 0.75, 23.25), new(24, 0.5, 23.5),
        new(27, 2, 25), new(27, 1.5, 25.5), new(27, 1, 26),
        new(30, 3, 27), new(30, 2.5, 27.5), new(30, 2, 28), new(30, 1.5, 28.5), new(30, 1, 29),
        new(33, 3, 30), new(33, 2, 31), new(33, 1.5, 31.5),
        new(36, 3, 33), new(36, 2, 34), new(36, 1.5, 34.5), new(36, 1, 35),
        new(39, 3, 36), new(39, 2, 37), new(39, 1.5, 37.5),
        new(42, 3, 39), new(42, 2, 40), new(42, 1.5, 40.5), new(42, 1, 41),
        new(45, 3, 42), new(45, 2, 43), new(45, 1.5, 43.5), new(45, 1, 44),
        new(48, 3, 45), new(48, 2, 46), new(48, 1.5, 46.5), new(48, 1, 47),
        new(52, 3, 49), new(52, 2, 50), new(52, 1.5, 50.5),
        new(56, 4, 52), new(56, 3, 53), new(56, 2, 54), new(56, 1.5, 54.5), new(56, 1, 55),
        new(60, 4, 56), new(60, 3, 57), new(60, 2, 58), new(60, 1.5, 58.5),
        new(64, 4, 60), new(64, 3, 61), new(64, 2, 62), new(64, 1.5, 62.5),
        new(68, 4, 64), new(68, 3, 65), new(68, 2, 66), new(68, 1.5, 66.5)
    ];
}
