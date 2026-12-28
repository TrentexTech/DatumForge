using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>Capture the source geometry and vertex indices once for a sequence of previews.</summary>
internal sealed class StretchPlan
{
    private readonly DrawingEntity[] _originals;
    private readonly int[][] _indices;

    public StretchPlan(DrawingEntity[] sources, IEnumerable<EntityGrip> grips)
    {
        var grouped = grips.ToLookup(g => g.EntityId, g => g.Index);
        _originals = sources.Select(e => e.Clone()).ToArray();
        _indices = sources.Select(e => grouped[e.Id].ToArray()).ToArray();
    }

    public static IEnumerable<EntityGrip> Handles(DrawingEntity entity) =>
        entity.Kind is EntityKind.CenterMark or EntityKind.Circle or EntityKind.Ellipse or EntityKind.EllipticalArc ? EntityGrip.Handles(entity).Take(1) : EntityGrip.Handles(entity);

    public bool Matches(DrawingEntity[] sources) => sources.Length == _originals.Length &&
        sources.Zip(_originals).All(pair => DrawingEditJournal.SameEntity(pair.First, pair.Second));

    public DrawingEntity[] Preview(CadPoint origin, CadPoint target, out string? error)
    {
        var dx = target.X - origin.X;
        var dy = target.Y - origin.Y;
        error = "Choose a target away from the base point.";
        if (Math.Abs(dx) < 1e-9 && Math.Abs(dy) < 1e-9) return [];
        CadPoint Move(CadPoint point) => new(point.X + dx, point.Y + dy);

        var changes = new DrawingEntity[_originals.Length];
        for (var i = 0; i < changes.Length; i++)
        {
            var copy = _originals[i].Clone();
            RectangleGeometry.Normalize(copy);
            var points = copy.Points;
            var closed = copy.Kind is EntityKind.Polyline or EntityKind.Spline or EntityKind.Bezier && EntityProperties.VertexCount(copy) < points.Count;
            IEnumerable<int> indices = _indices[i];
            if (copy.Kind == EntityKind.Bezier)
                indices = indices.Concat(_indices[i].SelectMany(index => BezierGeometry.AttachedHandles(points, index))).Distinct().ToArray();
            foreach (var index in indices) points[index] = Move(points[index]);
            if (closed) points[^1] = points[0];
            if (copy.Kind is EntityKind.CenterMark or EntityKind.Circle or EntityKind.Ellipse or EntityKind.EllipticalArc && points.Count == 2) points[1] = Move(points[1]);

            // A skewed rectangle must keep its four actual corners, including the stationary ones.
            if (copy.Kind == EntityKind.Rectangle && EntityInspection.Problem(copy) is not null)
            {
                if (points[0] == points[2] || points[1] == points[3])
                {
                    error = "Stretch would collapse opposite corners of the rectangle.";
                    return [];
                }
                copy.Kind = EntityKind.Polyline;
                copy.Radius = 0;
                points.Add(points[0]);
            }
            if (EntityProperties.ValidateEdit(copy) is { } problem)
            {
                error = $"Cannot stretch {copy.Kind} · {problem}";
                return [];
            }
            changes[i] = copy;
        }
        error = null;
        return changes;
    }
}
