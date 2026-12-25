using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public readonly record struct CadDimension(
    CadPoint Start,
    CadPoint End,
    CadPoint Midpoint,
    double Length,
    double Offset = 0);

public static class DimensionGeometry
{
    public static bool TryCreate(CadPoint start, CadPoint end, out CadDimension dimension) =>
        TryPlace(start, end, null, null, 0, out dimension);

    public static bool TryCreate(DrawingEntity entity, out CadDimension dimension)
    {
        dimension = default;
        return entity.Kind == EntityKind.Dimension && entity.Points.Count == 2 &&
            TryPlace(entity.Points[0], entity.Points[1], entity.DimensionAxisDegrees, null, entity.DimensionOffset, out dimension);
    }

    // Measure along the axis. The pick controls only the perpendicular distance
    // from the first reference point, so sliding it along the line has no effect.
    internal static bool TryPlace(CadPoint start, CadPoint end, double? axis, CadPoint? pick, double offset,
        out CadDimension dimension)
    {
        dimension = default;
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        var length = double.Hypot(dx, dy);
        if (!double.IsFinite(length) || length < 1e-9) return false;
        var ux = dx / length;
        var uy = dy / length;
        var rise = 0d;
        if (axis is { } degrees)
        {
            (uy, ux) = double.SinCosPi(degrees / 180);
            length = Math.Abs(dx * ux + dy * uy);
            rise = dy * ux - dx * uy;
            if (!double.IsFinite(length) || length < 1e-9) return false;
        }
        if (pick is { } point) offset = (point.Y - start.Y) * ux - (point.X - start.X) * uy;
        var first = new CadPoint(start.X - uy * offset, start.Y + ux * offset);
        // Reuse the shared coordinate exactly. Subtracting a long extension
        // from the second reference point can otherwise erase a small offset.
        var second = axis switch
        {
            0 => new CadPoint(end.X, first.Y),
            -90 => new CadPoint(first.X, end.Y),
            _ => new CadPoint(end.X - uy * (offset - rise), end.Y + ux * (offset - rise))
        };
        if (!double.IsFinite(first.X) || !double.IsFinite(first.Y) ||
            !double.IsFinite(second.X) || !double.IsFinite(second.Y) || first == second) return false;
        dimension = new(first, second, new(first.X / 2 + second.X / 2, first.Y / 2 + second.Y / 2), length, offset);
        return true;
    }

    public static string Mode(double? axis) => axis switch
    {
        null => "Aligned",
        0 => "Horizontal",
        -90 => "Vertical",
        _ => "Rotated"
    };

    internal static void SetAxis(DrawingEntity entity, double degrees)
    {
        // Keep vertical offsets positive to the right and horizontal offsets positive upwards.
        var angle = TextGeometry.NormalizeDegrees(degrees);
        if (angle >= 270) angle -= 360;
        if (angle >= 90)
        {
            angle -= 180;
            entity.DimensionOffset = -entity.DimensionOffset;
        }
        entity.DimensionAxisDegrees = angle;
    }

    internal static CadPoint[] Path(DrawingEntity entity)
    {
        if (!TryCreate(entity, out var line)) return [];
        return [entity.Points[0], line.Start, line.End, entity.Points[1]];
    }

    public static bool TryCreate(IReadOnlyList<CadPoint> points, out CadDimension dimension)
    {
        if (points.Count > 1) return TryCreate(points[0], points[1], out dimension);
        dimension = default;
        return false;
    }

    public static string Label(CadDimension dimension, DrawingUnits units) =>
        FormatLength(dimension.Length, units);

    public static string FormatLength(double length, DrawingUnits units) =>
        FormattableString.Invariant($"{length:0.###;-0.###;0} {UnitSymbol(units)}");

    public static string UnitSymbol(DrawingUnits units) => units switch
    {
        DrawingUnits.Millimeters => "mm",
        DrawingUnits.Centimeters => "cm",
        DrawingUnits.Meters => "m",
        DrawingUnits.Inches => "in",
        DrawingUnits.Feet => "ft",
        _ => string.Empty
    };
}
