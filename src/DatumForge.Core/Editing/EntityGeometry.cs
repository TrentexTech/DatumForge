using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public enum EntityTransformKind { Move, Copy, Rotate, Scale, Mirror }

public static class EntityGeometry
{
    public static string? ValidationProblem(DrawingEntity entity) => EntityInspection.Problem(entity);

    public static CadSelectionBounds? VisibleBounds(DrawingDocument drawing, IReadOnlySet<Guid>? selection = null,
        Func<DrawingEntity, TextPlacement>? measureText = null)
    {
        var visible = drawing.Layers.Where(layer => layer.IsDrawable()).Select(layer => layer.Id).ToHashSet();
        return SelectionBounds(drawing.Entities.Where(entity => entity.IsViewVisible && visible.Contains(entity.LayerId) &&
            (selection is null || selection.Contains(entity.Id))), measureText);
    }

    public static CadSelectionBounds? VisibleBoundsForText(DrawingEntity text)
    {
        if (text.Kind != EntityKind.Text || text.Points.Count == 0) return null;
        var corners = TextGeometry.Corners(text);
        var bounds = CadSelectionBounds.Around(corners[0], 0);
        foreach (var corner in corners) bounds = bounds.Include(corner);
        return bounds;
    }

    internal static CadSelectionBounds? SelectionBounds(IEnumerable<DrawingEntity> entities,
        Func<DrawingEntity, TextPlacement>? measureText = null)
    {
        CadSelectionBounds? bounds = null;
        foreach (var entity in entities)
            foreach (var point in BoundsPoints(entity, measureText))
                bounds = bounds?.Include(point) ?? CadSelectionBounds.Around(point, 0);
        return bounds;
    }

    public static CadPoint? SelectionCenter(DrawingDocument drawing, IEnumerable<Guid> entityIds)
    {
        var ids = entityIds.ToHashSet();
        return SelectionCenter(drawing.Entities.Where(entity => ids.Contains(entity.Id)));
    }

    internal static CadPoint? SelectionCenter(IEnumerable<DrawingEntity> entities)
    {
        if (SelectionBounds(entities) is not { } bounds) return null;
        return new CadPoint(bounds.Left / 2 + bounds.Right / 2, bounds.Bottom / 2 + bounds.Top / 2);
    }

    internal static CadPoint RotatePoint(CadPoint point, CadPoint center, double sin, double cos)
    {
        var x = point.X - center.X;
        var y = point.Y - center.Y;
        // Finish the local rotation before adding a potentially much larger drawing origin.
        return new(center.X + Math.FusedMultiplyAdd(x, cos, -y * sin),
            center.Y + Math.FusedMultiplyAdd(y, cos, x * sin));
    }

    internal static double RotationDegrees(CadPoint center, CadPoint reference, CadPoint target)
    {
        if (new ConstructionLine(center, reference).Direction() is not { } a ||
            new ConstructionLine(center, target).Direction() is not { } b) return double.NaN;
        return double.Atan2Pi(a.X * b.Y - a.Y * b.X, a.X * b.X + a.Y * b.Y) * 180;
    }

    public static double AngleBetween(CadPoint center, CadPoint reference, CadPoint target)
    {
        if (Distance(center, reference) < 1e-9 || Distance(center, target) < 1e-9) return double.NaN;
        return Math.Atan2(target.Y - center.Y, target.X - center.X) -
            Math.Atan2(reference.Y - center.Y, reference.X - center.X);
    }

    public static double ScaleBetween(CadPoint center, CadPoint reference, CadPoint target)
    {
        var referenceDistance = Distance(center, reference);
        if (referenceDistance < 1e-9) return double.NaN;
        return Distance(center, target) / referenceDistance;
    }

    internal static CadPoint ScalePoint(CadPoint pivot, CadPoint point, double factor) =>
        new(Math.FusedMultiplyAdd(point.X - pivot.X, factor, pivot.X),
            Math.FusedMultiplyAdd(point.Y - pivot.Y, factor, pivot.Y));

    public static CadPoint ReflectAcrossLine(CadPoint point, CadPoint axisStart, CadPoint axisEnd)
    {
        var axisX = axisEnd.X - axisStart.X;
        var axisY = axisEnd.Y - axisStart.Y;
        var lengthSquared = axisX * axisX + axisY * axisY;
        if (lengthSquared < 1e-18) return point;

        var relativeX = point.X - axisStart.X;
        var relativeY = point.Y - axisStart.Y;
        var position = (relativeX * axisX + relativeY * axisY) / lengthSquared;
        var projectedX = axisStart.X + position * axisX;
        var projectedY = axisStart.Y + position * axisY;
        return new CadPoint(2 * projectedX - point.X, 2 * projectedY - point.Y);
    }

    internal static IEnumerable<CadPoint> BoundsPoints(DrawingEntity entity, Func<DrawingEntity, TextPlacement>? measureText = null)
    {
        if (entity.Kind == EntityKind.Hatch)
        {
            foreach (var loop in HatchGeometry.Contours(entity))
                foreach (var point in BoundsPoints(loop)) yield return point;
            yield break;
        }
        if (entity.Kind == EntityKind.CenterMark && entity.Points.Count == 2)
        {
            foreach (var tip in CenterGeometry.Tips(entity.Points[0], entity.Points[1])) yield return tip;
            yield break;
        }
        if (entity.Kind is EntityKind.Spline or EntityKind.Bezier)
        {
            foreach (var span in CubicPath.Spans(entity))
                foreach (var corner in span.Bounds.Corners()) yield return corner;
            yield break;
        }
        if (CadEllipse.TryCreate(entity, out var ellipse))
        {
            var box = ellipse.Bounds;
            yield return new(box.Left, box.Bottom);
            yield return new(box.Right, box.Top);
            yield break;
        }
        if (entity.Kind == EntityKind.Circle && entity.Points.Count > 0)
        {
            var center = entity.Points[0];
            yield return new CadPoint(center.X - entity.Radius, center.Y - entity.Radius);
            yield return new CadPoint(center.X + entity.Radius, center.Y + entity.Radius);
            yield break;
        }

        if (entity.Kind == EntityKind.Arc && entity.Points.Count > 2 &&
            ArcGeometry.TryCreate(entity.Points[0], entity.Points[1], entity.Points[2], out var arc))
        {
            foreach (var point in ArcGeometry.BoundsPoints(arc)) yield return point;
            yield break;
        }

        if (entity.Kind == EntityKind.Text)
        {
            foreach (var point in TextGeometry.Corners(entity, measureText?.Invoke(entity))) yield return point;
            yield break;
        }

        if (DimensionGeometry.TryCreate(entity, out var dimension))
        {
            if (dimension.AngleArc is { } angle)
                foreach (var point in ArcGeometry.Quadrants(angle)) yield return point;
            yield return dimension.Start;
            yield return dimension.End;
        }
        foreach (var point in entity.Points) yield return point;
    }

    public static double Distance(CadPoint first, CadPoint second) =>
        double.Hypot(first.X - second.X, first.Y - second.Y);
}
