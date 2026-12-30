using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>Read-only geometry shared by measurement, checks and drawing searches.</summary>
internal static class EntityInspection
{
    public const double DefaultTolerance = GeometryTolerance.DistanceMm;

    public static double Distance(CadPoint a, CadPoint b) => EntityGeometry.Distance(a, b);

    public static string? Problem(DrawingEntity entity)
    {
        if (!double.IsFinite(entity.MeasurementScale) || entity.MeasurementScale <= 0)
            return "Invalid measurement scale";
        var p = entity.Points;
        if (p.Any(point => !double.IsFinite(point.X) || !double.IsFinite(point.Y))) return "Nonfinite coordinate";
        switch (entity.Kind)
        {
            case EntityKind.Hatch:
                return HatchGeometry.Problem(entity);
            case EntityKind.EllipticalArc:
                return CadEllipse.TryCreate(entity, out _) ? null : "Invalid elliptical arc axes, start or sweep";
            case EntityKind.Ellipse:
                return CadEllipse.TryCreate(entity, out _) ? null : "Invalid ellipse center or radii";
            case EntityKind.Circle:
                return p.Count is 1 or 2 && double.IsFinite(entity.Radius) && entity.Radius > 0
                    ? null : "Invalid circle center or radius";
            case EntityKind.Arc:
                return p.Count == 3 && ArcGeometry.TryCreate(p[0], p[1], p[2], out _) ? null : "Invalid three-point arc";
            case EntityKind.Leader:
                return LeaderGeometry.Valid(entity) ? null : "Invalid leader or hole callout";
            case EntityKind.Text:
                return p.Count == 1 && !string.IsNullOrWhiteSpace(entity.Text) &&
                    double.IsFinite(entity.TextHeight) && entity.TextHeight >= 0 && double.IsFinite(entity.TextRotationDegrees) &&
                    (entity.TextPlacement is not { } box || Enum.IsDefined(box.Horizontal) && Enum.IsDefined(box.Vertical) &&
                        box.WidthInEms > 0 && box.HeightInEms > 0 && double.IsFinite(TextGeometry.Width(entity)) &&
                        double.IsFinite(TextGeometry.LineHeight(entity)))
                    ? null : "Invalid text or placement";
            case EntityKind.Dimension:
                if (!DimensionGeometry.TryCreate(entity, out _))
                    return "Invalid dimension";
                break;
            case EntityKind.CenterMark:
                if (p.Count != 2 || CenterGeometry.Tips(p[0], p[1]).Any(t => !double.IsFinite(t.X) || !double.IsFinite(t.Y)))
                    return "Invalid center mark";
                break;
            case EntityKind.Centerline:
            case EntityKind.Line:
                if (p.Count != 2) return "A line needs two endpoints";
                break;
            case EntityKind.Bezier:
                return BezierGeometry.Problem(p);
            case EntityKind.Spline:
                return SplineGeometry.Problem(p);
            case EntityKind.Polyline:
                if (p.Count < 2) return "A polyline needs at least two vertices";
                break;
            case EntityKind.Rectangle:
                if (p.Count is not (2 or 4)) return "Invalid rectangle corners";
                var corners = RectangleGeometry.Corners(p);
                for (var i = 0; i < 4; i++)
                {
                    var a = new ConstructionLine(corners[i], corners[(i + 1) % 4]).Direction();
                    var b = new ConstructionLine(corners[i], corners[(i + 3) % 4]).Direction();
                    if (a is null || b is null || Math.Abs(a.Value.X * b.Value.X + a.Value.Y * b.Value.Y) > DefaultTolerance)
                        return "Invalid rectangle edges";
                }
                return null;
            default:
                return "Unknown entity kind";
        }
        for (var i = 1; i < p.Count; i++)
            if (p[i - 1] == p[i] || !double.IsFinite(Distance(p[i - 1], p[i])))
                return $"Invalid segment {i}";
        return null;
    }

    // Include the closing edge exactly once, including for legacy two-corner rectangles.
    public static IReadOnlyList<CadPoint> Path(DrawingEntity entity)
    {
        if (entity.Kind == EntityKind.Hatch) return [];
        if (entity.Kind == EntityKind.EllipticalArc && CadEllipse.TryCreate(entity, out var arc))
            return [arc.Start, arc.End];
        if (entity.Kind != EntityKind.Rectangle) return entity.Points;
        var corners = RectangleGeometry.Corners(entity.Points);
        return [.. corners, corners[0]];
    }

    public static bool Closed(DrawingEntity entity, double? tolerance = null) =>
        entity.Kind is EntityKind.Rectangle or EntityKind.Circle or EntityKind.Ellipse ||
        entity.Kind is EntityKind.Spline or EntityKind.Bezier && CubicPath.Closed(entity.Points) ||
        entity.Kind == EntityKind.Polyline && entity.Points.Count >= 4 &&
        (tolerance is { } limit ? Distance(entity.Points[0], entity.Points[^1]) <= limit
            : GeometryTolerance.ClosedPolyline(entity.Points));

    public static IEnumerable<double> Lengths(IReadOnlyList<CadPoint> path)
    {
        for (var i = 1; i < path.Count; i++) yield return Distance(path[i - 1], path[i]);
    }

    public static double? Length(DrawingEntity entity)
    {
        if (entity.Kind == EntityKind.CenterMark) return 4 * Distance(entity.Points[0], entity.Points[1]);
        if (entity.Kind is EntityKind.Text or EntityKind.Hatch) return null;
        if (CadEllipse.TryCreate(entity, out var ellipse)) return ellipse.Length;
        if (entity.Kind == EntityKind.Dimension) return DimensionGeometry.TryCreate(entity, out var dim) ? dim.Length : null;
        if (ObjectSnapper.TryGetCurve(entity, out var arc)) return arc.Radius * Math.Abs(arc.SweepAngle);
        if (entity.Kind is EntityKind.Spline or EntityKind.Bezier) return CubicPath.Spans(entity).Sum(span => span.Length);
        return Lengths(Path(entity)).Sum();
    }

    public static double? Area(DrawingEntity entity)
    {
        if (CadEllipse.TryCreate(entity, out var ellipse)) return ellipse.IsArc ? null : ellipse.Area;
        if (entity.Kind == EntityKind.Circle) return Math.PI * entity.Radius * entity.Radius;
        if (entity.Kind is EntityKind.Spline or EntityKind.Bezier)
            return CubicPath.Closed(entity.Points)
                ? Math.Abs(CubicPath.Spans(entity).Sum(span => span.SignedArea(entity.Points[0]))) : null;
        return Closed(entity) ? Math.Abs(SignedArea(Path(entity))) : null;
    }

    internal static double SignedArea(IReadOnlyList<CadPoint> path)
    {
        // Use the first vertex as the origin to keep small polygons accurate far from zero.
        var origin = path[0];
        var sum = 0d;
        for (var i = 2; i < path.Count - 1; i++)
            sum += (path[i - 1].X - origin.X) * (path[i].Y - origin.Y)
                 - (path[i - 1].Y - origin.Y) * (path[i].X - origin.X);
        return sum / 2;
    }

    public static IEnumerable<double> InteriorAngles(IReadOnlyList<CadPoint> path)
    {
        var area = SignedArea(path);
        if (!double.IsFinite(area) || area == 0) yield break;
        var count = path.Count - 1;
        for (var i = 0; i < count; i++)
        {
            var a = path[(i + count - 1) % count];
            var b = path[i];
            var c = path[(i + 1) % count];
            var turn = double.Atan2Pi(c.Y - b.Y, c.X - b.X) - double.Atan2Pi(b.Y - a.Y, b.X - a.X);
            yield return 180 * (1 - Math.Sign(area) * Math.IEEERemainder(turn, 2));
        }
    }
}
