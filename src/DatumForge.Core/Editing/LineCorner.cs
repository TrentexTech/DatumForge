using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>A closed path leaves one continuous portion. Open paths and pairs of lines leave two.</summary>
public sealed record FilletPreview(DrawingEntity First, DrawingEntity? Second, DrawingEntity Arc);

/// <summary>On a path the bevel is an edge of First. For two lines it is a separate entity.</summary>
public sealed record ChamferPreview(DrawingEntity First, DrawingEntity? Second, DrawingEntity Bevel);
public readonly record struct ChamferDistances(double First, double Second)
{
    public bool Valid => First > 0 && Second > 0 && double.IsFinite(First) && double.IsFinite(Second);
}

internal sealed record CornerPlan(DrawingEntity First, DrawingEntity? Second, DrawingEntity Join);

internal readonly record struct LineCorner(DrawingEntity First, DrawingEntity Second, CadPoint Vertex,
    CadPoint FirstDirection, CadPoint SecondDirection)
{
    private const double Tolerance = EntityInspection.DefaultTolerance;

    public static LineCorner? FromLines(DrawingEntity first, DrawingEntity second)
    {
        var a = new ConstructionLine(first.Points[0], first.Points[1]);
        var b = new ConstructionLine(second.Points[0], second.Points[1]);
        return a.Direction() is { } u && b.Direction() is { } v &&
            Math.Abs(Cross(u, v)) > 1e-10 && a.TryIntersect(b, out var vertex)
            ? new(first, second, vertex, u, v) : null;
    }

    public CornerPlan? Plan(CornerCut cut, CadPoint pick, out string error)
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

        var join = cut.CreateJoin(First.LayerId, Vertex, u, v, First.Points[keepFirstEnd ? 1 : 0],
            Second.Points[keepSecondEnd ? 1 : 0], out error);
        if (join is null) return null;
        var left = Retain(First, keepFirstEnd, join.Points[0]);
        var right = Retain(Second, keepSecondEnd, join.Points[^1]);
        if (left is null || right is null)
        {
            error = "The trimmed lines cannot be represented accurately.";
            return null;
        }
        return new(left, right, join);
    }

    private static double Cross(CadPoint a, CadPoint b) => a.X * b.Y - a.Y * b.X;

    private static DrawingEntity? Retain(DrawingEntity source, bool keepEnd, CadPoint endpoint)
    {
        var fixedPoint = source.Points[keepEnd ? 1 : 0];
        var copy = source.Clone();
        copy.Points[keepEnd ? 0 : 1] = endpoint;
        if (copy.Kind == EntityKind.Line) copy.Radius = EntityInspection.Distance(fixedPoint, endpoint);
        return EntityInspection.Problem(copy) is null ? copy : null;
    }
}
