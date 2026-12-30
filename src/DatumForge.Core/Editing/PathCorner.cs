using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

internal static class PathCorner
{
    public static bool Supports(DrawingEntity entity) => entity.Kind == EntityKind.Rectangle ||
        entity.Kind == EntityKind.Polyline && entity.Points.Count >= 3 &&
        (entity.Points.Count > 3 || entity.Points[0] != entity.Points[^1]);

    public static CornerPlan? Plan(DrawingEntity source, CornerCut cut, CadPoint pick, out string error)
    {
        var path = EntityInspection.Path(source);
        var closed = EntitySplitter.Closed(source);
        var segments = path.Count - 1;
        var index = NearestVertex(path, closed, pick, cut.Tolerance);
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
        var join = cut.CreateJoin(source.LayerId, vertex, u, v, previous, next, out error);
        if (join is null) return null;
        if (join.Kind == EntityKind.Line)
            return InsertBevel(source, path, closed, index, incoming, join, cut.Tolerance, out error);

        error = "The arc would intersect another edge. Choose a smaller radius.";
        if (!ObjectSnapper.TryGetCurve(join, out var curve)) return null;
        var bounds = CadSelectionBounds.Around(curve.Center, curve.Radius);
        for (var i = 0; i < segments; i++)
            if (i != incoming && i != index && bounds.Intersects(CadSelectionBounds.FromPoints(path[i], path[i + 1])) &&
                CircularIntersections.WithSegment(curve, path[i], path[i + 1]).Any())
                return null;

        var entry = EntitySplitter.SegmentCut(incoming, previous, vertex, join.Points[0], cut.Tolerance);
        var exit = EntitySplitter.SegmentCut(index, vertex, next, join.Points[2], cut.Tolerance);
        error = "The remaining path cannot be represented accurately.";
        var first = closed ? EntitySplitter.Portion(source, exit, entry, cut.Tolerance)
            : EntitySplitter.Portion(source, EntitySplitter.Start(source), entry, cut.Tolerance);
        if (first is null) return null;
        DrawingEntity? second = null;
        if (!closed)
        {
            second = EntitySplitter.Portion(source, exit, EntitySplitter.End(source), cut.Tolerance);
            if (second is null) return null;
            second.Id = Guid.NewGuid();
        }
        error = "";
        return new(first, second, join);
    }

    private static CornerPlan? InsertBevel(DrawingEntity source, IReadOnlyList<CadPoint> path, bool closed,
        int index, int incoming, DrawingEntity bevel, double tolerance, out string error)
    {
        var edge = new ConstructionLine(bevel.Points[0], bevel.Points[1], true);
        var bounds = CadSelectionBounds.FromPoints(edge.Start, edge.End);
        error = "The bevel would intersect another edge. Choose smaller distances.";
        for (var i = 0; i < path.Count - 1; i++)
            if (i != incoming && i != index && bounds.Intersects(CadSelectionBounds.FromPoints(path[i], path[i + 1])) &&
                edge.IntersectsSegment(new(path[i], path[i + 1], true), tolerance)) return null;

        // Recreate the closing point after replacement so the seam can itself be chamfered.
        var points = new List<CadPoint>(path.Count + 1);
        var count = closed ? path.Count - 1 : path.Count;
        for (var i = 0; i < count; i++)
        {
            if (i == index) points.Add(edge.Start);
            points.Add(i == index ? edge.End : path[i]);
        }
        if (closed) points.Add(points[0]);
        var result = new DrawingEntity
        {
            Id = source.Id,
            LayerId = source.LayerId,
            Kind = EntityKind.Polyline,
            Points = points
        };
        error = EntityInspection.Problem(result) ?? "";
        return error.Length == 0 ? new(result, null, bevel) : null;
    }

    private static int NearestVertex(IReadOnlyList<CadPoint> path, bool closed, CadPoint pick, double tolerance)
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
        return runnerUp - best > tolerance ? nearest : -1;
    }
}
