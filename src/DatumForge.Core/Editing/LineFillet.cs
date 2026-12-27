using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>Two retained portions in their original drawing order, joined by a tangent arc.</summary>
public sealed record FilletPreview(DrawingEntity First, DrawingEntity Second, DrawingEntity Arc);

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

        // The setback is r * cot(theta / 2). Use the stable half-angle identity on each side of 90°.
        var cross = Cross(u, v);
        var sine = Math.Abs(cross);
        var cosine = u.X * v.X + u.Y * v.Y;
        var setback = radius * (cosine >= 0 ? (1 + cosine) / sine : sine / (1 - cosine));
        error = "Radius does not fit this corner. Choose a smaller radius or another corner.";
        if (!double.IsFinite(setback) || setback <= Tolerance ||
            Retain(First, keepFirstEnd, u, Vertex, setback) is not { } left ||
            Retain(Second, keepSecondEnd, v, Vertex, setback) is not { } right) return null;

        var start = left.Points[keepFirstEnd ? 0 : 1];
        var end = right.Points[keepSecondEnd ? 0 : 1];
        var normal = Math.CopySign(radius, cross);
        var center = new CadPoint(start.X - normal * u.Y, start.Y + normal * u.X);
        var angle = Math.Atan2(start.Y - center.Y, start.X - center.X);
        var sweep = -Math.Atan2(cross, -cosine);
        var arc = new DrawingEntity { LayerId = First.LayerId };
        error = "The tangent arc cannot be represented accurately.";
        if (!EntitySplitter.SetArc(arc, new(center, radius, angle, sweep), start, end, angle, sweep) ||
            !ArcGeometry.TryCreate(start, arc.Points[1], end, out var actual) ||
            EntityInspection.Distance(actual.Center, center) > radius * 1e-7) return null;
        error = "";
        return new(left, right, arc);
    }

    private static double Cross(CadPoint a, CadPoint b) => a.X * b.Y - a.Y * b.X;

    private static DrawingEntity? Retain(DrawingEntity source, bool keepEnd, CadPoint ray, CadPoint vertex, double setback)
    {
        var fixedPoint = source.Points[keepEnd ? 1 : 0];
        var reach = (fixedPoint.X - vertex.X) * ray.X + (fixedPoint.Y - vertex.Y) * ray.Y;
        if (reach - setback <= Tolerance) return null;
        var tangent = new CadPoint(vertex.X + setback * ray.X, vertex.Y + setback * ray.Y);
        var copy = source.Clone();
        copy.Points[keepEnd ? 0 : 1] = tangent;
        copy.Radius = EntityInspection.Distance(fixedPoint, tangent);
        return EntityInspection.Problem(copy) is null ? copy : null;
    }
}
