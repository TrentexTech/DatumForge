using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>Curve queries shared by interpolated splines and explicit Bézier controls.</summary>
public static class CubicPath
{
    public static bool Closed(IReadOnlyList<CadPoint> points) => points.Count >= 4 && points[0] == points[^1];

    public static IEnumerable<CubicSpan> Spans(DrawingEntity entity) => entity.Kind switch
    {
        EntityKind.Bezier => BezierGeometry.Spans(entity.Points),
        EntityKind.Spline => SplineGeometry.Spans(entity.Points),
        _ => throw new ArgumentException("Expected a spline or Bézier curve.", nameof(entity))
    };

    internal static EntitySplitter.Cut Nearest(DrawingEntity entity, CadPoint pick) =>
        Nearest(entity.Points[0], Spans(entity), pick);

    internal static EntitySplitter.Cut Nearest(CadPoint start, IEnumerable<CubicSpan> spans, CadPoint pick)
    {
        var nearest = new EntitySplitter.Cut(start, 0);
        var best = EntityInspection.Distance(start, pick);
        foreach (var (index, span) in spans.Index())
        {
            if (!span.ControlBounds.Contains(pick, best)) continue;
            Consider(span.End, index + 1);
            foreach (var t in span.ContactParameters(pick, tangent: false))
                Consider(span.PointAt(t), index + t);
        }
        return nearest;

        void Consider(CadPoint candidate, double position)
        {
            var distance = EntityInspection.Distance(candidate, pick);
            if (distance >= best) return;
            best = distance;
            nearest = new(candidate, position);
        }
    }

    internal static List<CadPoint> Flatten(DrawingEntity entity)
    {
        var result = new List<CadPoint> { entity.Points[0] };
        foreach (var span in Spans(entity))
        {
            var size = Math.Max(EntityInspection.Distance(span.Start, span.End),
                Math.Max(EntityInspection.Distance(span.Start, span.First), EntityInspection.Distance(span.Start, span.Second)));
            span.AppendFlattened(result, size * 1e-4);
        }
        return result;
    }
}
