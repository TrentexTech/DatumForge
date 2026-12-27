using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

internal static class PathFillet
{
    public static bool Supports(DrawingEntity entity) => entity.Kind == EntityKind.Rectangle ||
        entity.Kind == EntityKind.Polyline && entity.Points.Count >= 3 &&
        (entity.Points.Count > 3 || entity.Points[0] != entity.Points[^1]);

    public static FilletPreview? Plan(DrawingEntity source, double radius, CadPoint pick, out string error)
    {
        var path = EntityInspection.Path(source);
        var closed = EntitySplitter.Closed(source);
        var segments = path.Count - 1;
        var index = NearestVertex(path, closed, pick);
        error = "Pick closer to a single corner.";
        if (index < 0) return null;
        if (!closed && (index == 0 || index == segments))
        {
            error = "Choose an interior vertex of the open polyline.";
            return null;
        }

        // At the closing seam the incoming edge is the last stored segment.
        var incoming = index == 0 ? segments - 1 : index - 1;
        var vertex = path[index];
        var previous = path[incoming];
        var next = path[index + 1];
        if (new ConstructionLine(vertex, previous).Direction() is not { } u ||
            new ConstructionLine(vertex, next).Direction() is not { } v) return null;
        var arc = LineFillet.TangentArc(source.LayerId, vertex, u, v, previous, next, radius, out error);
        if (arc is null) return null;

        error = "The arc would intersect another edge. Choose a smaller radius.";
        if (!ObjectSnapper.TryGetCurve(arc, out var curve)) return null;
        var bounds = CadSelectionBounds.Around(curve.Center, curve.Radius);
        for (var i = 0; i < segments; i++)
            if (i != incoming && i != index && bounds.Intersects(CadSelectionBounds.FromPoints(path[i], path[i + 1])) &&
                CircularIntersections.WithSegment(curve, path[i], path[i + 1]).Any())
                return null;

        var entry = EntitySplitter.SegmentCut(incoming, previous, vertex, arc.Points[0]);
        var exit = EntitySplitter.SegmentCut(index, vertex, next, arc.Points[2]);
        error = "The remaining path cannot be represented accurately.";
        var first = closed ? EntitySplitter.Portion(source, exit, entry)
            : EntitySplitter.Portion(source, EntitySplitter.Start(source), entry);
        if (first is null) return null;
        DrawingEntity? second = null;
        if (!closed)
        {
            second = EntitySplitter.Portion(source, exit, EntitySplitter.End(source));
            if (second is null) return null;
            second.Id = Guid.NewGuid();
        }
        error = "";
        return new(first, second, arc);
    }

    private static int NearestVertex(IReadOnlyList<CadPoint> path, bool closed, CadPoint pick)
    {
        var nearest = -1;
        var best = double.PositiveInfinity;
        var runnerUp = double.PositiveInfinity;
        var count = closed ? path.Count - 1 : path.Count;
        for (var i = 0; i < count; i++)
        {
            var distance = EntityInspection.Distance(pick, path[i]);
            if (distance < best)
            {
                runnerUp = best;
                best = distance;
                nearest = i;
            }
            else if (distance < runnerUp) runnerUp = distance;
        }
        return runnerUp - best > EntityInspection.DefaultTolerance ? nearest : -1;
    }
}
