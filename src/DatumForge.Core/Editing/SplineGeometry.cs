using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>Centripetal Catmull–Rom interpolation through the stored fit points.</summary>
public static class SplineGeometry
{
    public static bool Closed(IReadOnlyList<CadPoint> points) => points.Count >= 4 && points[0] == points[^1];

    internal static string? Problem(IReadOnlyList<CadPoint> points)
    {
        if (points.Count < 3 || points.Distinct().Take(3).Count() < 3)
            return "A spline needs at least three distinct fit points.";
        for (var i = 1; i < points.Count; i++)
        {
            var distance = EntityInspection.Distance(points[i - 1], points[i]);
            if (distance == 0 || !double.IsFinite(distance)) return $"Invalid spline span {i}.";
        }
        foreach (var span in Spans(points))
            if (!Finite(span.First) || !Finite(span.Second)) return "Spline controls out of range.";
        return null;

        static bool Finite(CadPoint p) => double.IsFinite(p.X) && double.IsFinite(p.Y);
    }

    // Repeating the first point supplies the closing span. Use the same neighbors at both
    // ends of the seam. Open ends have one-sided tangents along their first and last chords.
    public static IEnumerable<CubicSpan> Spans(IReadOnlyList<CadPoint> points)
    {
        var closed = Closed(points);
        for (var i = 0; i + 1 < points.Count; i++)
        {
            var a = points[i];
            var b = points[i + 1];
            if (a == b) continue;
            var before = i > 0 ? points[i - 1] : closed ? points[^2] : a;
            var after = i + 2 < points.Count ? points[i + 2] : closed ? points[1] : b;
            yield return new(a, Control(before, a, b), Control(after, b, a), b);
        }
    }

    private static CadPoint Control(CadPoint previous, CadPoint current, CadPoint next)
    {
        var dx = next.X - current.X;
        var dy = next.Y - current.Y;
        if (previous == current) return new(current.X + dx / 3, current.Y + dy / 3);
        // Knot intervals are the square roots of the chord lengths. Express the
        // shared tangent as a scaled sum of unit directions to handle uneven spacing.
        var left = EntityInspection.Distance(previous, current);
        var right = double.Hypot(dx, dy);
        var a = Math.Sqrt(left);
        var b = Math.Sqrt(right);
        var factor = right / 3 * (a / (a + b));
        return new(current.X + factor * ((current.X - previous.X) / left + dx / right),
            current.Y + factor * ((current.Y - previous.Y) / left + dy / right));
    }

    public static CadPoint Nearest(IReadOnlyList<CadPoint> points, CadPoint pick)
    {
        var nearest = points[0];
        var best = EntityInspection.Distance(nearest, pick);
        foreach (var span in Spans(points))
        {
            if (!span.ControlBounds.Contains(pick, best)) continue;
            Consider(span.End);
            foreach (var foot in span.ContactPoints(pick, tangent: false)) Consider(foot);
        }
        return nearest;

        void Consider(CadPoint candidate)
        {
            var distance = EntityInspection.Distance(candidate, pick);
            if (distance >= best) return;
            best = distance;
            nearest = candidate;
        }
    }

    internal static List<CadPoint> Flatten(IReadOnlyList<CadPoint> points)
    {
        var result = new List<CadPoint> { points[0] };
        foreach (var span in Spans(points))
            span.AppendFlattened(result, EntityInspection.Distance(span.Start, span.End) * 1e-4);
        return result;
    }
}
