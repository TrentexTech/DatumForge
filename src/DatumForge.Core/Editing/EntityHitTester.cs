using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public static class EntityHitTester
{
    public static DrawingEntity? HitTest(DrawingDocument drawing, CadPoint point, double tolerance,
        DrawingSpatialIndex? index = null, Predicate<DrawingEntity>? filter = null,
        Func<DrawingLayer, double>? strokeRadius = null)
    {
        if (tolerance < 0) throw new ArgumentOutOfRangeException(nameof(tolerance));

        // All distances are in drawing units. Rotated text can use the tolerance
        // on both local axes, while strokes need room for the widest visible pen.
        var queryRadius = tolerance * Math.Sqrt(2);
        var layerTolerances = new Dictionary<Guid, double>(drawing.Layers.Count);
        foreach (var layer in drawing.Layers)
        {
            if (!layer.IsVisible) continue;
            var radius = Math.Max(tolerance, strokeRadius?.Invoke(layer) ?? 0);
            layerTolerances.TryAdd(layer.Id, radius);
            queryRadius = Math.Max(queryRadius, radius);
        }

        var candidates = index?.Query(drawing, CadSelectionBounds.Around(point, queryRadius)) ?? drawing.Entities;
        for (var i = candidates.Count - 1; i >= 0; i--)
        {
            var entity = candidates[i];
            if (!layerTolerances.TryGetValue(entity.LayerId, out var radius)) continue;
            if (IsHit(entity, point, entity.Kind == EntityKind.Text ? tolerance : radius) &&
                (filter is null || filter(entity))) return entity;
        }
        return null;
    }

    private static bool IsHit(DrawingEntity entity, CadPoint point, double tolerance)
    {
        if (entity.Points.Count == 0) return false;

        return entity.Kind switch
        {
            EntityKind.Circle => Math.Abs(Distance(entity.Points[0], point) - entity.Radius) <= tolerance,
            EntityKind.Arc when entity.Points.Count > 2 &&
                                ArcGeometry.TryCreate(entity.Points[0], entity.Points[1], entity.Points[2], out var arc) =>
                ArcGeometry.DistanceTo(arc, point) <= tolerance,
            EntityKind.Rectangle when entity.Points.Count > 1 => RectangleDistance(entity.Points, point) <= tolerance,
            EntityKind.Polyline => PolylineDistance(entity.Points, point) <= tolerance,
            EntityKind.Dimension => PolylineDistance(DimensionGeometry.Path(entity), point) <= tolerance ||
                AngularDimension.TryGetArc(entity, out var angle) && ArcGeometry.DistanceTo(angle, point) <= tolerance,
            EntityKind.Text => TextGeometry.Contains(entity, point, tolerance),
            _ when entity.Points.Count > 1 => SegmentDistance(entity.Points[0], entity.Points[1], point) <= tolerance,
            _ => Distance(entity.Points[0], point) <= tolerance
        };
    }

    private static double PolylineDistance(IReadOnlyList<CadPoint> points, CadPoint point)
    {
        if (points.Count == 1) return Distance(points[0], point);
        var distance = double.MaxValue;
        for (var index = 1; index < points.Count; index++)
            distance = Math.Min(distance, SegmentDistance(points[index - 1], points[index], point));
        return distance;
    }

    private static double RectangleDistance(IReadOnlyList<CadPoint> points, CadPoint point)
    {
        var corners = RectangleGeometry.Corners(points);
        return Enumerable.Range(0, corners.Length)
            .Min(index => SegmentDistance(corners[index], corners[(index + 1) % corners.Length], point));
    }

    private static double SegmentDistance(CadPoint start, CadPoint end, CadPoint point)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        var lengthSquared = dx * dx + dy * dy;
        if (lengthSquared == 0) return Distance(start, point);

        var projection = ((point.X - start.X) * dx + (point.Y - start.Y) * dy) / lengthSquared;
        projection = Math.Clamp(projection, 0, 1);
        return Distance(new CadPoint(start.X + projection * dx, start.Y + projection * dy), point);
    }

    private static double Distance(CadPoint first, CadPoint second) =>
        Math.Sqrt(Math.Pow(first.X - second.X, 2) + Math.Pow(first.Y - second.Y, 2));
}
