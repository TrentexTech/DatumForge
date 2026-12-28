using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>A cubic path stores one start anchor followed by two controls and an end anchor per span.</summary>
public static class BezierGeometry
{
    internal static string? Problem(IReadOnlyList<CadPoint> points)
    {
        if (points.Count < 4 || (points.Count - 1) % 3 != 0)
            return "A Bézier curve needs a start point, two handles and an endpoint for each span.";
        foreach (var span in Spans(points))
        {
            if (span.Start == span.First && span.Start == span.Second && span.Start == span.End)
                return "A Bézier span cannot collapse to a point.";
            if (!double.IsFinite(EntityInspection.Distance(span.Start, span.First) +
                EntityInspection.Distance(span.First, span.Second) + EntityInspection.Distance(span.Second, span.End)))
                return "Bézier controls out of range.";
        }
        return null;
    }

    public static IEnumerable<CubicSpan> Spans(IReadOnlyList<CadPoint> points)
    {
        for (var i = 0; i + 3 < points.Count; i += 3)
            yield return new(points[i], points[i + 1], points[i + 2], points[i + 3]);
    }

    // Moving an anchor preserves both tangent vectors, including across a closed seam.
    internal static IEnumerable<int> AttachedHandles(IReadOnlyList<CadPoint> points, int index)
    {
        if (index % 3 != 0) yield break;
        if (index > 0) yield return index - 1;
        else if (CubicPath.Closed(points)) yield return points.Count - 2;
        if (index + 1 < points.Count) yield return index + 1;
    }

    internal static void MovePoint(List<CadPoint> points, int index, CadPoint target)
    {
        var old = points[index];
        foreach (var handle in AttachedHandles(points, index))
        {
            var p = points[handle];
            points[handle] = new(target.X + (p.X - old.X), target.Y + (p.Y - old.Y));
        }
        if (index == 0 && CubicPath.Closed(points)) points[^1] = target;
        points[index] = target;
    }

    // Positions count whole spans plus the local cubic parameter. Closed paths may wrap.
    internal static List<CadPoint> Slice(IReadOnlyList<CadPoint> points, EntitySplitter.Cut from, EntitySplitter.Cut to)
    {
        var count = (points.Count - 1) / 3;
        var end = to.Position < from.Position ? to.Position + count : to.Position;
        var result = new List<CadPoint> { from.Point };
        for (var i = (int)from.Position; i < end; i++)
        {
            var j = 3 * (i % count);
            var span = new CubicSpan(points[j], points[j + 1], points[j + 2], points[j + 3]);
            var low = Math.Max(0, from.Position - i);
            var high = Math.Min(1, end - i);
            if (high < 1) span = span.Split(high).Left;
            if (low > 0) span = span.Split(low / high).Right;
            result.Add(span.First);
            result.Add(span.Second);
            result.Add(span.End);
        }
        result[^1] = to.Point;
        return result;
    }
}
