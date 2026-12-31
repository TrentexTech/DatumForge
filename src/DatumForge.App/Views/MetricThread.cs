namespace DatumForge.App.Views;

// ISO metric coarse pitches and suggested cutting-tap drills in millimeters.
// Thürmer Tools' thread table, with the 10.2 mm M12 drill from Rapid Manufacturing.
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
}
