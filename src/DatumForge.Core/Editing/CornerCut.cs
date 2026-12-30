using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>A fillet derives equal setbacks from its radius. A chamfer specifies both directly.</summary>
internal readonly struct CornerCut
{
    public double Tolerance { get; }
    private readonly double? _radius;
    private readonly ChamferDistances _distances;

    public CornerCut(double radius, double tolerance) => (_radius, Tolerance) = (radius, tolerance);
    public CornerCut(ChamferDistances distances, double tolerance) => (_distances, Tolerance) = (distances, tolerance);

    // Both rays point away from the corner toward the endpoints that will stay fixed.
    public DrawingEntity? CreateJoin(Guid layerId, CadPoint vertex, CadPoint u, CadPoint v,
        CadPoint firstEnd, CadPoint secondEnd, out string error)
    {
        double Reach(CadPoint end, CadPoint ray) => (end.X - vertex.X) * ray.X + (end.Y - vertex.Y) * ray.Y;

        var cross = u.X * v.Y - u.Y * v.X;
        var sine = Math.Abs(cross);
        error = "Choose a corner where the path changes direction.";
        if (sine <= GeometryTolerance.CornerSine) return null;
        var cosine = u.X * v.X + u.Y * v.Y;
        var distances = _distances;
        if (_radius is { } r)
        {
            // r * cot(theta / 2), using the stable half-angle identity on each side of 90°.
            var setback = r * (cosine >= 0 ? (1 + cosine) / sine : sine / (1 - cosine));
            distances = new(setback, setback);
        }
        error = _radius.HasValue ? "Radius does not fit this corner. Choose a smaller radius or another corner."
            : "Chamfer does not fit this corner. Choose smaller distances or another corner.";
        if (!distances.Valid || Math.Min(distances.First, distances.Second) <= Tolerance ||
            Reach(firstEnd, u) - distances.First <= Tolerance || Reach(secondEnd, v) - distances.Second <= Tolerance)
            return null;

        var start = new CadPoint(vertex.X + distances.First * u.X, vertex.Y + distances.First * u.Y);
        var end = new CadPoint(vertex.X + distances.Second * v.X, vertex.Y + distances.Second * v.Y);
        if (_radius is not { } radius)
        {
            error = "The bevel cannot be represented accurately.";
            var length = EntityInspection.Distance(start, end);
            if (!double.IsFinite(length) || length <= Tolerance || GeometryTolerance.Near(start, vertex, Tolerance) ||
                GeometryTolerance.Near(end, vertex, Tolerance)) return null;
            error = "";
            return new() { Kind = EntityKind.Line, LayerId = layerId, Points = [start, end], Radius = length };
        }

        var normal = Math.CopySign(radius, cross);
        var center = new CadPoint(start.X - normal * u.Y, start.Y + normal * u.X);
        var angle = Math.Atan2(start.Y - center.Y, start.X - center.X);
        var sweep = -Math.Atan2(cross, -cosine);
        var arc = new DrawingEntity { LayerId = layerId };
        error = "The tangent arc cannot be represented accurately.";
        if (!EntitySplitter.SetArc(arc, new(center, radius, angle, sweep), start, end, angle, sweep) ||
            !ArcGeometry.TryCreate(start, arc.Points[1], end, out var actual) ||
            EntityInspection.Distance(actual.Center, center) > radius * 1e-7) return null;
        error = "";
        return arc;
    }
}
