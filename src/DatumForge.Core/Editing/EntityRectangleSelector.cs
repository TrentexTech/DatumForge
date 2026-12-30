using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public readonly record struct CadSelectionBounds(double Left, double Bottom, double Right, double Top)
{
    public static CadSelectionBounds FromPoints(CadPoint first, CadPoint second) => new(
        Math.Min(first.X, second.X),
        Math.Min(first.Y, second.Y),
        Math.Max(first.X, second.X),
        Math.Max(first.Y, second.Y));

    public bool Contains(CadPoint point, double tolerance = 1e-9) =>
        point.X >= Left - tolerance && point.X <= Right + tolerance &&
        point.Y >= Bottom - tolerance && point.Y <= Top + tolerance;

    public CadSelectionBounds Inflate(double distance) =>
        new(Left - distance, Bottom - distance, Right + distance, Top + distance);

    public static CadSelectionBounds Around(CadPoint point, double radius) =>
        new(point.X - radius, point.Y - radius, point.X + radius, point.Y + radius);

    public CadSelectionBounds Include(CadPoint point) => new(
        Math.Min(Left, point.X), Math.Min(Bottom, point.Y),
        Math.Max(Right, point.X), Math.Max(Top, point.Y));

    public CadSelectionBounds Union(CadSelectionBounds other) => new(
        Math.Min(Left, other.Left), Math.Min(Bottom, other.Bottom),
        Math.Max(Right, other.Right), Math.Max(Top, other.Top));

    public bool Intersects(CadSelectionBounds other) =>
        Left <= other.Right && Right >= other.Left && Bottom <= other.Top && Top >= other.Bottom;

    // Segment intersections tolerate parameters just past either endpoint.
    internal double SegmentMargin => Math.Max(Right - Left, Top - Bottom) * EntityRectangleSelector.SegmentTolerance;

    public CadPoint[] Corners() =>
    [
        new(Left, Bottom),
        new(Right, Bottom),
        new(Right, Top),
        new(Left, Top)
    ];
}

public static class EntityRectangleSelector
{
    internal const double SegmentTolerance = 1e-9;

    public static IReadOnlyList<Guid> Select(
        DrawingDocument drawing,
        CadPoint first,
        CadPoint second,
        bool crossing,
        DrawingSpatialIndex? index = null,
        Predicate<DrawingEntity>? filter = null,
        Func<DrawingEntity, TextPlacement>? measureText = null,
        Func<DrawingEntity, AnnotationPath, CadSelectionBounds?>? labelBounds = null,
        double worldUnitsPerPixel = 0)
    {
        var bounds = CadSelectionBounds.FromPoints(first, second);
        var visibleLayerIds = drawing.Layers
            .Where(layer => layer.IsDrawable())
            .Select(layer => layer.Id)
            .ToHashSet();

        // The circle test uses a squared-distance tolerance and segment intersections
        // allow a small extension of each edge.
        var margin = Math.Sqrt(1e-9) + bounds.SegmentMargin;
        // A crossing can reach only the lettering outside the path's indexed bounds.
        var candidates = index?.Query(drawing, bounds.Inflate(margin), worldUnitsPerPixel: worldUnitsPerPixel) ?? drawing.Entities;
        return candidates
            .Where(entity => entity.IsViewVisible && visibleLayerIds.Contains(entity.LayerId))
            .Where(Matches)
            .Where(entity => filter is null || filter(entity))
            .Select(entity => entity.Id)
            .ToArray();

        bool Matches(DrawingEntity entity)
        {
            if (entity.Kind == EntityKind.Text && entity.Points.Count > 0)
            {
                var metrics = measureText?.Invoke(entity);
                var corners = TextGeometry.Corners(entity, metrics);
                if (!crossing) return corners.All(p => bounds.Contains(p));
                return TextGeometry.Contains(entity, new(bounds.Left, bounds.Bottom), 0, metrics) ||
                    corners.Any(p => bounds.Contains(p)) || Segments(entity, corners).Any(s => SegmentIntersects(bounds, s.Start, s.End));
            }
            if (entity.Kind is not (EntityKind.Leader or EntityKind.Dimension))
                return crossing ? Intersects(entity, bounds) : IsContained(entity, bounds);
            if (AnnotationPath.Create(entity, drawing.Units) is not { } annotation) return false;
            if (labelBounds?.Invoke(entity, annotation) is { } label)
            {
                if (crossing && bounds.Intersects(label)) return true;
                if (!crossing && (!bounds.Contains(new(label.Left, label.Bottom)) || !bounds.Contains(new(label.Right, label.Top)))) return false;
            }
            if (annotation.Arc is { } arc)
            {
                if (crossing && ArcIntersects(bounds, arc)) return true;
                if (!crossing && !ArcGeometry.BoundsPoints(arc).All(point => bounds.Contains(point))) return false;
            }
            var filled = drawing.DimensionStyle.FilledArrows;
            if (crossing && filled && annotation.ContainsFill(new(bounds.Left, bounds.Bottom))) return true;
            foreach (var (start, end) in annotation.Segments(filled))
            {
                if (crossing && SegmentIntersects(bounds, start, end)) return true;
                if (!crossing && (!bounds.Contains(start) || !bounds.Contains(end))) return false;
            }
            return !crossing;
        }
    }

    private static bool IsContained(DrawingEntity entity, CadSelectionBounds bounds)
    {
        if (entity.Kind == EntityKind.Hatch) return EntityGeometry.BoundsPoints(entity).All(p => bounds.Contains(p));
        if (entity.Kind is EntityKind.Spline or EntityKind.Bezier)
            return entity.Points.Count >= 3 && EntityGeometry.BoundsPoints(entity).All(p => bounds.Contains(p));
        if (CadEllipse.TryCreate(entity, out var ellipse))
            return ellipse.Bounds.Corners().All(p => bounds.Contains(p));
        if (entity.Points.Count == 0) return false;
        if (entity.Kind == EntityKind.Circle)
        {
            var center = entity.Points[0];
            var radius = Math.Abs(entity.Radius);
            return bounds.Contains(new CadPoint(center.X - radius, center.Y - radius)) &&
                   bounds.Contains(new CadPoint(center.X + radius, center.Y + radius));
        }

        if (TryGetArc(entity, out var arc))
            return ArcGeometry.BoundsPoints(arc).All(point => bounds.Contains(point));

        return GeometryPoints(entity).All(point => bounds.Contains(point));
    }

    private static bool Intersects(DrawingEntity entity, CadSelectionBounds bounds)
    {
        if (entity.Kind == EntityKind.Hatch)
            return entity.Hatch?.Pattern == HatchPattern.Solid
                ? HatchGeometry.Contains(entity, new(bounds.Left, bounds.Bottom)) || HatchGeometry.Contours(entity).Any(e => Intersects(e, bounds))
                : HatchGeometry.Strokes(entity).Any(s => bounds.Contains(s.Start) || SegmentIntersects(bounds, s.Start, s.End));
        if (entity.Kind is EntityKind.Spline or EntityKind.Bezier)
        {
            if (entity.Points.Count > 0 && bounds.Contains(entity.Points[0])) return true;
            var corners = bounds.Corners();
            foreach (var span in CubicPath.Spans(entity))
            {
                if (bounds.Contains(span.End)) return true;
                if (!span.ControlBounds.Intersects(bounds)) continue;
                for (var i = 0; i < 4; i++)
                    if (span.Intersections(corners[i], corners[(i + 1) % 4]).Any()) return true;
            }
            return false;
        }
        if (CadEllipse.TryCreate(entity, out var ellipse))
        {
            if (!ellipse.Bounds.Intersects(bounds)) return false;
            if (bounds.Contains(ellipse.Start)) return true;
            var corners = bounds.Corners();
            for (var i = 0; i < 4; i++)
                if (ellipse.Intersections(corners[i], corners[(i + 1) % 4]).Any()) return true;
            return false;
        }
        if (entity.Points.Count == 0) return false;
        if (entity.Kind == EntityKind.Circle) return CircleIntersects(bounds, entity.Points[0], Math.Abs(entity.Radius));
        if (TryGetArc(entity, out var arc)) return ArcIntersects(bounds, arc);

        var points = GeometryPoints(entity);
        if (points.Any(point => bounds.Contains(point))) return true;
        return Segments(entity, points).Any(segment => SegmentIntersects(bounds, segment.Start, segment.End));
    }

    private static CadPoint[] GeometryPoints(DrawingEntity entity) =>
        entity.Kind switch
        {
            EntityKind.CenterMark when entity.Points.Count == 2 => CenterGeometry.Tips(entity.Points[0], entity.Points[1]),
            EntityKind.Rectangle => RectangleGeometry.Corners(entity.Points),
            _ => [.. entity.Points]
        };

    private static IEnumerable<Segment> Segments(DrawingEntity entity, IReadOnlyList<CadPoint> points)
    {
        if (entity.Kind == EntityKind.CenterMark && points.Count == 4)
        {
            yield return new Segment(points[0], points[1]);
            yield return new Segment(points[2], points[3]);
            yield break;
        }
        for (var index = 1; index < points.Count; index++)
            yield return new Segment(points[index - 1], points[index]);
        if (entity.Kind is (EntityKind.Rectangle or EntityKind.Text) && points.Count > 2)
            yield return new Segment(points[^1], points[0]);
    }

    private static bool CircleIntersects(CadSelectionBounds bounds, CadPoint center, double radius)
    {
        var closestX = Math.Clamp(center.X, bounds.Left, bounds.Right);
        var closestY = Math.Clamp(center.Y, bounds.Bottom, bounds.Top);
        var minimumSquared = DistanceSquared(center, new CadPoint(closestX, closestY));
        var maximumSquared = bounds.Corners().Max(corner => DistanceSquared(center, corner));
        var radiusSquared = radius * radius;
        const double tolerance = 1e-9;
        return minimumSquared <= radiusSquared + tolerance && maximumSquared >= radiusSquared - tolerance;
    }

    private static bool ArcIntersects(CadSelectionBounds bounds, CadArc arc)
    {
        if (ArcGeometry.BoundsPoints(arc).Any(point => bounds.Contains(point))) return true;

        var corners = bounds.Corners();
        for (var index = 0; index < corners.Length; index++)
        {
            if (CircularIntersections.WithSegment(arc, corners[index], corners[(index + 1) % corners.Length]).Any())
                return true;
        }

        return false;
    }

    private static bool SegmentIntersects(CadSelectionBounds bounds, CadPoint start, CadPoint end)
    {
        if (bounds.Contains(start) || bounds.Contains(end)) return true;
        var corners = bounds.Corners();
        for (var index = 0; index < corners.Length; index++)
            if (SegmentsIntersect(start, end, corners[index], corners[(index + 1) % corners.Length])) return true;
        return false;
    }

    private static bool SegmentsIntersect(CadPoint firstStart, CadPoint firstEnd, CadPoint secondStart, CadPoint secondEnd)
    {
        var firstDx = firstEnd.X - firstStart.X;
        var firstDy = firstEnd.Y - firstStart.Y;
        var secondDx = secondEnd.X - secondStart.X;
        var secondDy = secondEnd.Y - secondStart.Y;
        var denominator = firstDx * secondDy - firstDy * secondDx;
        if (Math.Abs(denominator) < 1e-12)
        {
            var offsetX = secondStart.X - firstStart.X;
            var offsetY = secondStart.Y - firstStart.Y;
            if (Math.Abs(offsetX * firstDy - offsetY * firstDx) > 1e-9) return false;
            return Math.Max(Math.Min(firstStart.X, firstEnd.X), Math.Min(secondStart.X, secondEnd.X)) <=
                   Math.Min(Math.Max(firstStart.X, firstEnd.X), Math.Max(secondStart.X, secondEnd.X)) + 1e-9 &&
                   Math.Max(Math.Min(firstStart.Y, firstEnd.Y), Math.Min(secondStart.Y, secondEnd.Y)) <=
                   Math.Min(Math.Max(firstStart.Y, firstEnd.Y), Math.Max(secondStart.Y, secondEnd.Y)) + 1e-9;
        }

        var deltaX = secondStart.X - firstStart.X;
        var deltaY = secondStart.Y - firstStart.Y;
        var firstPosition = (deltaX * secondDy - deltaY * secondDx) / denominator;
        var secondPosition = (deltaX * firstDy - deltaY * firstDx) / denominator;
        return firstPosition is >= -SegmentTolerance and <= 1 + SegmentTolerance &&
               secondPosition is >= -SegmentTolerance and <= 1 + SegmentTolerance;
    }

    private static bool TryGetArc(DrawingEntity entity, out CadArc arc)
    {
        arc = default;
        return entity.Kind == EntityKind.Arc && entity.Points.Count > 2 &&
               ArcGeometry.TryCreate(entity.Points[0], entity.Points[1], entity.Points[2], out arc);
    }

    private static double DistanceSquared(CadPoint first, CadPoint second)
    {
        var dx = first.X - second.X;
        var dy = first.Y - second.Y;
        return dx * dx + dy * dy;
    }

    private readonly record struct Segment(CadPoint Start, CadPoint End);
}
