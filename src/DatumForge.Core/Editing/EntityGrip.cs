using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>Circle and ellipse grips start at the center, followed by quadrants or elliptical arc endpoints.</summary>
public readonly record struct EntityGrip(Guid EntityId, int Index, CadPoint Position)
{
    public static IEnumerable<EntityGrip> Handles(DrawingEntity entity)
    {
        var points = entity.Points;
        if (points.Count == 0) yield break;
        if (entity.Kind == EntityKind.Hatch)
        {
            yield return new(entity.Id, 0, points[0]);
            yield break;
        }
        if (entity.Kind == EntityKind.Text)
        {
            yield return new(entity.Id, 0, TextGeometry.Anchor(entity));
            yield break;
        }
        if (CadEllipse.TryCreate(entity, out var ellipse))
        {
            yield return new(entity.Id, 0, ellipse.Center);
            if (ellipse.IsArc)
            {
                yield return new(entity.Id, 1, ellipse.Start);
                yield return new(entity.Id, 2, ellipse.End);
            }
            else
            {
                for (var i = 0; i < 4; i++) yield return new(entity.Id, i + 1, ellipse.Quadrant(i));
            }
            yield break;
        }
        if (entity.Kind == EntityKind.Circle)
        {
            var c = points[0];
            var r = entity.Radius;
            yield return new(entity.Id, 0, c);
            yield return new(entity.Id, 1, new(c.X + r, c.Y));
            yield return new(entity.Id, 2, new(c.X, c.Y + r));
            yield return new(entity.Id, 3, new(c.X - r, c.Y));
            yield return new(entity.Id, 4, new(c.X, c.Y - r));
            yield break;
        }
        if (entity.Kind == EntityKind.Rectangle) points = [.. RectangleGeometry.Corners(points)];
        var count = entity.Kind is EntityKind.Polyline or EntityKind.Spline or EntityKind.Bezier ? EntityProperties.VertexCount(entity) : points.Count;
        for (var i = 0; i < count; i++) yield return new(entity.Id, i, points[i]);
    }
}

/// <summary>Immutable starting geometry for a sequence of previews and a single commit.</summary>
public sealed class GripEdit
{
    private readonly DrawingEntity _source;
    private readonly double _tolerance;
    public EntityGrip Grip { get; }
    public bool IsRadius => _source.Kind is EntityKind.Circle or EntityKind.Ellipse && Grip.Index != 0;
    public string Measurement => IsRadius ? "Radius" : _source.Kind == EntityKind.Line ? "Length" : "Distance";
    public CadPoint Reference => IsRadius ? _source.Points[0] :
        _source.Kind == EntityKind.Line ? _source.Points[1 - Grip.Index] : Grip.Position;

    internal GripEdit(DrawingEntity source, EntityGrip grip, double tolerance)
    {
        _source = source.Clone();
        Grip = grip;
        _tolerance = tolerance;
    }

    internal bool Matches(DrawingEntity entity) => DrawingEditJournal.SameEntity(_source, entity);

    public DrawingEntity? Preview(CadPoint target, out string? error, double? exactRadius = null)
    {
        error = null;
        if (target == Grip.Position && exactRadius is null) return null;
        var copy = _source.Clone();
        var i = Grip.Index;
        var p = copy.Points;
        switch (copy.Kind)
        {
            case EntityKind.Text:
                TextGeometry.SetAnchor(copy, target);
                break;
            case EntityKind.Ellipse when IsRadius && CadEllipse.TryCreate(copy, out var ellipse):
                var radius = exactRadius ?? EntityInspection.Distance(p[0], target);
                if (i is 1 or 3) p[1] = ellipse.World(radius, 0);
                else copy.Radius = radius;
                break;
            case EntityKind.CenterMark when i == 0:
                p[1] = new(target.X + (p[1].X - p[0].X), target.Y + (p[1].Y - p[0].Y));
                p[0] = target;
                break;
            case EntityKind.Circle when IsRadius:
                copy.Radius = exactRadius ?? EntityInspection.Distance(p[0], target);
                if (copy.Radius == _source.Radius) return null;
                if (p.Count == 2) p[1] = target;
                break;
            case EntityKind.EllipticalArc when i != 0 && CadEllipse.TryCreate(copy, out var arc):
                var position = arc.Parameter(arc.Full.Nearest(target));
                var start = i == 1 ? position : arc.StartAngle;
                var end = i == 2 ? position : arc.StartAngle + arc.SweepAngle;
                var sign = Math.Sign(arc.SweepAngle);
                copy.EllipseStart = start;
                copy.EllipseSweep = sign * ArcGeometry.NormalizePositive(sign * (end - start));
                if (GeometryTolerance.Near(arc.PointAt(start), arc.PointAt(end), _tolerance))
                {
                    error = "Choose distinct elliptical arc endpoints.";
                    return null;
                }
                break;
            case EntityKind.Circle or EntityKind.Ellipse or EntityKind.EllipticalArc:
                if (p.Count == 2) p[1] = new(target.X + (p[1].X - p[0].X), target.Y + (p[1].Y - p[0].Y));
                p[0] = target;
                break;
            case EntityKind.Bezier:
                BezierGeometry.MovePoint(p, i, target);
                break;
            case EntityKind.Rectangle:
                RectangleGeometry.Normalize(copy);
                ResizeCorner(copy.Points, i, target);
                break;
            default:
                if (copy.Kind is EntityKind.Polyline or EntityKind.Spline && i == 0 && EntityProperties.VertexCount(copy) < p.Count)
                    p[^1] = target;
                p[i] = target;
                break;
        }
        error = EntityProperties.ValidateEdit(copy);
        return error is null ? copy : null;
    }

    // Project the new diagonal onto the original edge, even for rotated and mirrored rectangles.
    private static void ResizeCorner(List<CadPoint> p, int i, CadPoint target)
    {
        var fixedPoint = p[(i + 2) % 4];
        var adjacent = (i + 1) % 4;
        var length = EntityInspection.Distance(fixedPoint, p[adjacent]);
        var ux = (p[adjacent].X - fixedPoint.X) / length;
        var uy = (p[adjacent].Y - fixedPoint.Y) / length;
        var projection = (target.X - fixedPoint.X) * ux + (target.Y - fixedPoint.Y) * uy;
        p[i] = target;
        p[adjacent] = new(fixedPoint.X + projection * ux, fixedPoint.Y + projection * uy);
        p[(i + 3) % 4] = new(target.X - projection * ux, target.Y - projection * uy);
    }
}
