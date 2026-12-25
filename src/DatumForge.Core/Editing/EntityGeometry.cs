using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public enum EntityTransformKind { Move, Copy, Rotate, Scale, Mirror }

public static class EntityGeometry
{
    public static CadSelectionBounds? VisibleBounds(DrawingDocument drawing)
    {
        var visible = drawing.Layers.Where(layer => layer.IsVisible).Select(layer => layer.Id).ToHashSet();
        CadSelectionBounds? bounds = null;
        foreach (var entity in drawing.Entities)
        {
            if (!visible.Contains(entity.LayerId)) continue;
            foreach (var point in BoundsPoints(entity))
                bounds = bounds?.Include(point) ?? CadSelectionBounds.Around(point, 0);
        }
        return bounds;
    }

    public static CadPoint? SelectionCenter(DrawingDocument drawing, IEnumerable<Guid> entityIds)
    {
        var ids = entityIds.ToHashSet();
        return SelectionCenter(drawing.Entities.Where(entity => ids.Contains(entity.Id)));
    }

    internal static CadPoint? SelectionCenter(IEnumerable<DrawingEntity> entities)
    {
        var bounds = entities.SelectMany(BoundsPoints).ToArray();

        if (bounds.Length == 0) return null;
        return new CadPoint(
            (bounds.Min(point => point.X) + bounds.Max(point => point.X)) / 2,
            (bounds.Min(point => point.Y) + bounds.Max(point => point.Y)) / 2);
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
        new(pivot.X + (point.X - pivot.X) * factor, pivot.Y + (point.Y - pivot.Y) * factor);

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

    internal static IEnumerable<CadPoint> BoundsPoints(DrawingEntity entity)
    {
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
            foreach (var point in TextGeometry.Corners(entity)) yield return point;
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
        Math.Sqrt(Math.Pow(first.X - second.X, 2) + Math.Pow(first.Y - second.Y, 2));
}
