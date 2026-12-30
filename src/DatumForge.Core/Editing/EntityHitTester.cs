using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public static class EntityHitTester
{
    public static DrawingEntity? HitTest(DrawingDocument drawing, CadPoint point, double tolerance,
        DrawingSpatialIndex? index = null, Predicate<DrawingEntity>? filter = null,
        Func<DrawingLayer, double>? strokeRadius = null)
    {
        if (tolerance < 0) throw new ArgumentOutOfRangeException(nameof(tolerance));

        // The index stores geometry bounds without the visible stroke width.
        var queryRadius = tolerance;
        var strokeRadii = new Dictionary<Guid, double>(drawing.Layers.Count);
        foreach (var layer in drawing.Layers)
        {
            if (!layer.IsVisible) continue;
            var radius = strokeRadius?.Invoke(layer) ?? 0;
            strokeRadii.TryAdd(layer.Id, radius);
            queryRadius = Math.Max(queryRadius, radius);
        }

        var candidates = index?.Query(drawing, CadSelectionBounds.Around(point, queryRadius)) ?? drawing.Entities;
        DrawingEntity? nearest = null;
        DrawingEntity? hatch = null;
        var hatchGap = double.PositiveInfinity;
        var bestGap = double.PositiveInfinity;
        // Reverse paint order breaks ties. A direct hit cannot be beaten.
        for (var i = candidates.Count - 1; i >= 0; i--)
        {
            var entity = candidates[i];
            if (!entity.IsViewVisible || entity.Points.Count == 0 || !strokeRadii.TryGetValue(entity.LayerId, out var radius)) continue;
            if (entity.Kind == EntityKind.Text) radius = 0;
            var distance = LeaderPath.TryCreate(entity, drawing.Units, out var leader)
                ? LeaderDistance(leader, point, drawing.DimensionStyle.FilledArrows)
                : DistanceToGeometry(entity, point);
            // Tolerance is a minimum radius, not extra padding around a wide stroke.
            if (distance > Math.Max(tolerance, radius)) continue;
            var gap = Math.Max(0, distance - radius);
            if (!double.IsFinite(gap) || gap >= bestGap || filter is not null && !filter(entity)) continue;
            // Dense hatching must not hide a selectable source edge.
            if (entity.Kind == EntityKind.Hatch)
            {
                if (gap < hatchGap) (hatch, hatchGap) = (entity, gap);
                continue;
            }
            if (gap == 0) return entity;
            nearest = entity;
            bestGap = gap;
        }
        return nearest ?? hatch;
    }

    internal static double DistanceToGeometry(DrawingEntity entity, CadPoint point)
    {
        return entity.Kind switch
        {
            EntityKind.Hatch when entity.Hatch?.Pattern == HatchPattern.Solid =>
                HatchGeometry.Contains(entity, point) ? 0 : double.PositiveInfinity,
            EntityKind.Hatch => HatchGeometry.Strokes(entity).Select(s => SegmentDistance(s.Start, s.End, point))
                .DefaultIfEmpty(double.PositiveInfinity).Min(),
            EntityKind.Ellipse or EntityKind.EllipticalArc when CadEllipse.TryCreate(entity, out var ellipse) => Distance(ellipse.Nearest(point), point),
            EntityKind.Circle => Math.Abs(Distance(entity.Points[0], point) - entity.Radius),
            EntityKind.Arc when entity.Points.Count > 2 &&
                                ArcGeometry.TryCreate(entity.Points[0], entity.Points[1], entity.Points[2], out var arc) =>
                ArcGeometry.DistanceTo(arc, point),
            EntityKind.Rectangle when entity.Points.Count > 1 => RectangleDistance(entity.Points, point),
            EntityKind.Spline or EntityKind.Bezier => Distance(CubicPath.Nearest(entity, point).Point, point),
            EntityKind.Polyline => PolylineDistance(entity.Points, point),
            EntityKind.CenterMark when entity.Points.Count == 2 =>
                CenterGeometry.Tips(entity.Points[0], entity.Points[1]).Min(tip => SegmentDistance(entity.Points[0], tip, point)),
            EntityKind.Dimension => DimensionDistance(entity, point),
            EntityKind.Text => TextGeometry.DistanceTo(entity, point),
            _ when entity.Points.Count > 1 => SegmentDistance(entity.Points[0], entity.Points[1], point),
            _ => Distance(entity.Points[0], point)
        };
    }

    private static double LeaderDistance(LeaderPath leader, CadPoint point, bool filled)
    {
        if (filled && leader.ContainsFill(point)) return 0;
        var distance = double.PositiveInfinity;
        foreach (var (start, end) in leader.Segments(filled))
            distance = Math.Min(distance, SegmentDistance(start, end, point));
        return distance;
    }

    private static double DimensionDistance(DrawingEntity entity, CadPoint point)
    {
        var distance = PolylineDistance(DimensionGeometry.Path(entity), point);
        return AngularDimension.TryGetArc(entity, out var angle)
            ? Math.Min(distance, ArcGeometry.DistanceTo(angle, point))
            : distance;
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
