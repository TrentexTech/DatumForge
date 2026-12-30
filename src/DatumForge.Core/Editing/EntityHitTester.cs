using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public static class EntityHitTester
{
    public static DrawingEntity? HitTest(DrawingDocument drawing, CadPoint point, double tolerance,
        DrawingSpatialIndex? index = null, Predicate<DrawingEntity>? filter = null,
        Func<DrawingLayer, double>? strokeRadius = null, Func<DrawingEntity, TextPlacement>? measureText = null,
        Func<DrawingEntity, AnnotationPath, CadSelectionBounds?>? labelBounds = null, double worldUnitsPerPixel = 0)
    {
        if (tolerance < 0) throw new ArgumentOutOfRangeException(nameof(tolerance));

        // The index stores geometry bounds without the visible stroke width.
        var queryRadius = tolerance;
        var strokeRadii = new Dictionary<Guid, double>(drawing.Layers.Count);
        foreach (var layer in drawing.Layers)
        {
            if (!layer.IsDrawable()) continue;
            var radius = strokeRadius?.Invoke(layer) ?? 0;
            strokeRadii.TryAdd(layer.Id, radius);
            queryRadius = Math.Max(queryRadius, radius);
        }

        var candidates = index?.Query(drawing, CadSelectionBounds.Around(point, queryRadius),
            worldUnitsPerPixel: worldUnitsPerPixel) ?? drawing.Entities;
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
            var gap = DistanceToGeometry(entity, point, drawing.Units, drawing.DimensionStyle.FilledArrows,
                radius, tolerance, measureText, labelBounds);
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

    internal static double DistanceToGeometry(DrawingEntity entity, CadPoint point,
        DrawingUnits units = DrawingUnits.Millimeters, bool filledArrows = false,
        double radius = 0, double tolerance = double.PositiveInfinity, Func<DrawingEntity, TextPlacement>? measureText = null,
        Func<DrawingEntity, AnnotationPath, CadSelectionBounds?>? labelBounds = null)
    {
        // Tolerance is a minimum pick radius, not extra padding around a wide stroke.
        double Gap(double distance) => distance <= Math.Max(tolerance, radius)
            ? Math.Max(0, distance - radius) : double.PositiveInfinity;

        double SegmentGap(CadPoint start, CadPoint end)
        {
            var dx = end.X - start.X;
            var dy = end.Y - start.Y;
            var lengthSquared = dx * dx + dy * dy;
            var along = (point.X - start.X) * dx + (point.Y - start.Y) * dy;
            if (lengthSquared > 0 && along >= 0 && along <= lengthSquared)
                return Gap(Math.Abs((point.X - start.X) * dy - (point.Y - start.Y) * dx) / Math.Sqrt(lengthSquared));

            // Flat caps stop at the endpoint. Keep a proximity pick for thin strokes
            // without treating the space past the cap as a direct hit.
            var distance = Distance(along <= 0 ? start : end, point);
            return radius < tolerance && distance <= tolerance ? distance : double.PositiveInfinity;
        }

        return entity.Kind switch
        {
            EntityKind.Hatch when entity.Hatch?.Pattern == HatchPattern.Solid =>
                HatchGeometry.Contains(entity, point) ? 0 : double.PositiveInfinity,
            EntityKind.Hatch => HatchGeometry.Strokes(entity).Select(s => SegmentGap(s.Start, s.End))
                .DefaultIfEmpty(double.PositiveInfinity).Min(),
            EntityKind.Ellipse or EntityKind.EllipticalArc when CadEllipse.TryCreate(entity, out var ellipse) => Gap(Distance(ellipse.Nearest(point), point)),
            EntityKind.Circle => Gap(Math.Abs(Distance(entity.Points[0], point) - entity.Radius)),
            EntityKind.Arc when entity.Points.Count > 2 &&
                                ArcGeometry.TryCreate(entity.Points[0], entity.Points[1], entity.Points[2], out var arc) =>
                Gap(ArcGeometry.DistanceTo(arc, point)),
            EntityKind.Rectangle when entity.Points.Count > 1 => PathGap(RectangleGeometry.Corners(entity.Points), closed: true),
            EntityKind.Spline or EntityKind.Bezier => Gap(Distance(CubicPath.Nearest(entity, point).Point, point)),
            EntityKind.Polyline => PathGap(entity.Points, closed: false),
            EntityKind.CenterMark when entity.Points.Count == 2 =>
                CenterGeometry.Tips(entity.Points[0], entity.Points[1]).Min(tip => SegmentGap(entity.Points[0], tip)),
            EntityKind.Leader or EntityKind.Dimension => AnnotationPath.Create(entity, units) is { } annotation
                ? AnnotationGap(annotation) : double.PositiveInfinity,
            EntityKind.Text => Gap(TextGeometry.DistanceTo(entity, point, measureText?.Invoke(entity))),
            _ when entity.Points.Count > 1 => SegmentGap(entity.Points[0], entity.Points[1]),
            _ => Gap(Distance(entity.Points[0], point))
        };

        double AnnotationGap(AnnotationPath annotation)
        {
            // Navigation refreshes pointer feedback before the next frame is painted.
            if (labelBounds?.Invoke(entity, annotation) is { } label && label.Contains(point, 0)) return 0;
            if (filledArrows && annotation.ContainsFill(point)) return 0;
            var gap = annotation.Arc is { } arc ? Gap(ArcGeometry.DistanceTo(arc, point)) : double.PositiveInfinity;
            foreach (var (start, end) in annotation.Segments(filledArrows))
                gap = Math.Min(gap, SegmentGap(start, end));
            return gap;
        }

        double PathGap(IReadOnlyList<CadPoint> points, bool closed)
        {
            if (points.Count == 1) return Gap(Distance(points[0], point));
            var gap = closed ? SegmentGap(points[^1], points[0]) : double.PositiveInfinity;
            for (var index = 1; index < points.Count; index++)
                gap = Math.Min(gap, SegmentGap(points[index - 1], points[index]));
            return gap;
        }
    }

    private static double Distance(CadPoint first, CadPoint second) =>
        Math.Sqrt(Math.Pow(first.X - second.X, 2) + Math.Pow(first.Y - second.Y, 2));
}
