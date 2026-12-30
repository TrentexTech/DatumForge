using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public readonly record struct CadDimension(
    CadPoint Start,
    CadPoint End,
    CadPoint Midpoint,
    double Length,
    double Offset = 0,
    DimensionKind Kind = DimensionKind.Linear,
    CadArc? AngleArc = null);

public static class DimensionGeometry
{
    public const double ExtensionOvershootMm = 1.5;

    // Work in drawing units so zoom cannot switch a short mark to a full extension line.
    public static (CadPoint Start, CadPoint End) ExtensionLine(
        CadDimension dimension, CadPoint reference, CadPoint point, DrawingUnits units)
    {
        var mm = 1 / units.MillimetersPerUnit();
        var nx = (dimension.End.Y - dimension.Start.Y) / dimension.Length;
        var ny = (dimension.Start.X - dimension.End.X) / dimension.Length;
        var gap = (point.X - reference.X) * nx + (point.Y - reference.Y) * ny;
        var direction = gap < 0 ? -1 : 1;
        var overshoot = direction * ExtensionOvershootMm * mm;
        CadPoint Offset(CadPoint p, double distance) => new(p.X + nx * distance, p.Y + ny * distance);
        var start = Math.Abs(gap) > 2 * mm ? Offset(reference, direction * mm) : Offset(point, -overshoot);
        return (start, Offset(point, overshoot));
    }

    public static bool TryCreate(CadPoint start, CadPoint end, out CadDimension dimension) =>
        TryPlace(start, end, null, null, 0, out dimension);

    public static bool TryCreate(DrawingEntity entity, out CadDimension dimension)
    {
        dimension = default;
        if (entity.Kind != EntityKind.Dimension) return false;
        if (entity.DimensionKind == DimensionKind.Angular)
            return entity.Points.Count == 3 && entity.DimensionAxisDegrees is null && entity.DimensionOffset == 0 &&
                AngularDimension.TryCreate(entity.Points[0], entity.Points[1], entity.Points[2], entity.Radius, out dimension);
        if (entity.Points.Count != 2) return false;
        var (start, end) = (entity.Points[0], entity.Points[1]);
        if (entity.DimensionKind == DimensionKind.Linear)
            return TryPlace(start, end, entity.DimensionAxisDegrees, null, entity.DimensionOffset, out dimension);
        return entity.DimensionAxisDegrees is null && entity.DimensionOffset == 0 &&
            TryRadial(start, end, entity.Radius, entity.DimensionKind, out dimension);
    }

    // The label sets the direction and leader length. Moving it never resizes the measured circle.
    internal static bool TryRadial(CadPoint center, CadPoint label, double radius, DimensionKind kind, out CadDimension line)
    {
        line = default;
        if (kind is not (DimensionKind.Radius or DimensionKind.Diameter) || radius <= 0) return false;
        var distance = EntityInspection.Distance(center, label);
        if (!double.IsFinite(distance) || distance < 1e-9) return false;
        var dx = (label.X - center.X) / distance * radius;
        var dy = (label.Y - center.Y) / distance * radius;
        var diameter = kind == DimensionKind.Diameter;
        var first = diameter ? new CadPoint(center.X - dx, center.Y - dy) : center;
        var second = new CadPoint(center.X + dx, center.Y + dy);
        var length = diameter ? 2 * radius : radius;
        if (!double.IsFinite(length) || !double.IsFinite(first.X) || !double.IsFinite(first.Y) ||
            !double.IsFinite(second.X) || !double.IsFinite(second.Y) || second == center || first == second) return false;
        line = new(first, second, diameter ? center : new(center.X + dx / 2, center.Y + dy / 2), length, Kind: kind);
        return true;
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

    public static string Mode(DrawingEntity entity) => entity.DimensionKind == DimensionKind.Linear
        ? Mode(entity.DimensionAxisDegrees) : entity.DimensionKind.ToString();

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
        if (line.AngleArc is { } angle)
            return [line.Start, angle.Center, line.End];
        if (line.Kind != DimensionKind.Linear)
            return EntityInspection.Distance(entity.Points[0], entity.Points[1]) > entity.Radius
                ? [line.Start, line.End, entity.Points[1]] : [line.Start, line.End];
        return [entity.Points[0], line.Start, line.End, entity.Points[1]];
    }

    public static bool TryCreate(IReadOnlyList<CadPoint> points, out CadDimension dimension)
    {
        if (points.Count > 1) return TryCreate(points[0], points[1], out dimension);
        dimension = default;
        return false;
    }

    public static string DisplayLabel(CadDimension dimension, DrawingUnits units, DimensionStyle? style, string? text,
        double measurementScale = 1)
    {
        var value = Label(dimension with { Length = dimension.Length / measurementScale }, units, style);
        if (string.IsNullOrWhiteSpace(text)) return value;
        if (!text.Contains("<>", StringComparison.Ordinal)) return text;
        var suffix = dimension.AngleArc is null && style?.HideUnits != true ? " " + UnitSymbol(units) : "";
        return text.Replace("<>", value[..(value.Length - suffix.Length)]) + suffix;
    }

    public static string Label(CadDimension dimension, DrawingUnits units, DimensionStyle? style = null)
    {
        var format = style?.Precision is >= 0 and <= 6 and var places ? $"F{places}" : "0.###";
        string Number(double value) => value.ToString(format, System.Globalization.CultureInfo.InvariantCulture);
        if (dimension.AngleArc is { } arc) return Number(arc.SweepAngle * 180 / Math.PI) + "°";
        var prefix = dimension.Kind switch
        {
            DimensionKind.Radius => "R",
            DimensionKind.Diameter => "Ø",
            _ => ""
        };
        return prefix + Number(dimension.Length) + (style?.HideUnits == true ? "" : " " + UnitSymbol(units));
    }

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
