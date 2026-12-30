using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

internal static class GeometryTolerance
{
    public const double DistanceMm = 1e-8;
    public const double Orthogonality = 1e-8;
    public const double CornerSine = 1e-10;
    public const double AngleDegrees = 1e-8;
    public const double AngleRadians = 1e-9;
    public const double RelativeIntersection = 1e-14;
    public const double RelativeDegeneracy = 1e-12;

    public static double Distance(DrawingUnits units) => DistanceMm / units.MillimetersPerUnit();

    public static bool Near(CadPoint a, CadPoint b, double tolerance) => EntityGeometry.Distance(a, b) <= tolerance;

    // Project the uncertainty in each endpoint onto the segment. An unrelated large
    // coordinate must not relax a comparison (e.g. a horizontal line at Y = 1e12).
    public static double LengthNoise(CadPoint a, CadPoint b)
    {
        var length = EntityGeometry.Distance(a, b);
        if (length == 0 || !double.IsFinite(length)) return 0;
        var x = Math.Abs((b.X - a.X) / length) * (Resolution(a.X) + Resolution(b.X));
        var y = Math.Abs((b.Y - a.Y) / length) * (Resolution(a.Y) + Resolution(b.Y));
        return Math.Min(x + y, length * 1e-4);
    }

    // Use the spacing on the finite side even at double.MaxValue.
    public static double Resolution(double value)
    {
        var magnitude = Math.Abs(value);
        return magnitude - Math.BitDecrement(magnitude);
    }

    // Closure is a property of the path, independent of the drawing unit and pick aperture.
    // Bound the allowance by the shorter incident edge so a small feature survives a large offset.
    public static bool ClosedPolyline(IReadOnlyList<CadPoint> points)
    {
        if (points.Count < 4) return false;
        var a = points[0];
        var b = points[^1];
        if (a == b) return true;
        var edge = Math.Min(EntityGeometry.Distance(a, points[1]), EntityGeometry.Distance(b, points[^2]));
        if (!double.IsFinite(edge) || edge <= 0) return false;
        return Matches(a.X, b.X) && Matches(a.Y, b.Y);

        bool Matches(double x, double y)
        {
            var noise = 4 * Math.Max(Resolution(x), Resolution(y));
            return Math.Abs(x - y) <= Math.Clamp(noise, edge * RelativeDegeneracy, edge * 1e-5);
        }
    }
}
