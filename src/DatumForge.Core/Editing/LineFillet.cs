using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>A closed path leaves one continuous portion. Open paths and pairs of lines leave two.</summary>
public sealed record FilletPreview(DrawingEntity First, DrawingEntity? Second, DrawingEntity Arc);

internal readonly record struct LineFillet(DrawingEntity First, DrawingEntity Second, CadPoint Vertex,
    CadPoint FirstDirection, CadPoint SecondDirection)
{
    private const double Tolerance = EntityInspection.DefaultTolerance;

    public static LineFillet? FromLines(DrawingEntity first, DrawingEntity second)
    {
        var a = new ConstructionLine(first.Points[0], first.Points[1]);
        var b = new ConstructionLine(second.Points[0], second.Points[1]);
        return a.Direction() is { } u && b.Direction() is { } v &&
            Math.Abs(Cross(u, v)) > 1e-10 && a.TryIntersect(b, out var vertex)
            ? new(first, second, vertex, u, v) : null;
    }

    public FilletPreview? Plan(double radius, CadPoint pick, out string error)
    {
        error = "Pick inside the corner, away from both lines.";
        var u = FirstDirection;
        var v = SecondDirection;
        var delta = new CadPoint(pick.X - Vertex.X, pick.Y - Vertex.Y);
        var a = Cross(delta, v);
        var b = Cross(u, delta);
        if (!double.IsFinite(a) || !double.IsFinite(b) || Math.Min(Math.Abs(a), Math.Abs(b)) <= Tolerance)
            return null;

        // The signs of the pick's coefficients in the two-line basis choose the retained rays.
        var orientation = Math.Sign(Cross(u, v));
        var keepFirstEnd = Math.Sign(a) == orientation;
        var keepSecondEnd = Math.Sign(b) == orientation;
        if (!keepFirstEnd) u = new(-u.X, -u.Y);
        if (!keepSecondEnd) v = new(-v.X, -v.Y);

        var arc = TangentArc(First.LayerId, Vertex, u, v, First.Points[keepFirstEnd ? 1 : 0],
            Second.Points[keepSecondEnd ? 1 : 0], radius, out error);
        if (arc is null) return null;
        var left = Retain(First, keepFirstEnd, arc.Points[0]);
        var right = Retain(Second, keepSecondEnd, arc.Points[2]);
        if (left is null || right is null)
        {
            error = "The trimmed lines cannot be represented accurately.";
            return null;
        }
        return new(left, right, arc);
    }

    // Both rays point away from the corner toward the endpoints that will stay fixed.
    internal static DrawingEntity? TangentArc(Guid layerId, CadPoint vertex, CadPoint u, CadPoint v,
        CadPoint firstEnd, CadPoint secondEnd, double radius, out string error)
    {
        double Reach(CadPoint end, CadPoint ray) => (end.X - vertex.X) * ray.X + (end.Y - vertex.Y) * ray.Y;

        // The setback is r * cot(theta / 2). Use the stable half-angle identity on each side of 90°.
        var cross = Cross(u, v);
        var sine = Math.Abs(cross);
        error = "Choose a corner where the path changes direction.";
        if (sine <= 1e-10) return null;
        var cosine = u.X * v.X + u.Y * v.Y;
        var setback = radius * (cosine >= 0 ? (1 + cosine) / sine : sine / (1 - cosine));
        error = "Radius does not fit this corner. Choose a smaller radius or another corner.";
        if (!double.IsFinite(setback) || setback <= Tolerance ||
            Reach(firstEnd, u) - setback <= Tolerance || Reach(secondEnd, v) - setback <= Tolerance) return null;

        var start = new CadPoint(vertex.X + setback * u.X, vertex.Y + setback * u.Y);
        var end = new CadPoint(vertex.X + setback * v.X, vertex.Y + setback * v.Y);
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

    private static double Cross(CadPoint a, CadPoint b) => a.X * b.Y - a.Y * b.X;

    private static DrawingEntity? Retain(DrawingEntity source, bool keepEnd, CadPoint tangent)
    {
        var fixedPoint = source.Points[keepEnd ? 1 : 0];
        var copy = source.Clone();
        copy.Points[keepEnd ? 0 : 1] = tangent;
        copy.Radius = EntityInspection.Distance(fixedPoint, tangent);
        return EntityInspection.Problem(copy) is null ? copy : null;
    }
}
