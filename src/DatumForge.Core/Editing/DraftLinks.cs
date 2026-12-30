using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

internal static class DraftLinks
{
    internal static void Project(DrawingEntity edge, CadPoint station, bool vertical)
    {
        for (var i = 0; i < edge.Points.Count; i++)
            edge.Points[i] = vertical ? edge.Points[i] with { X = station.X } : edge.Points[i] with { Y = station.Y };
    }

    // Circle features are center, west, east, south and north in drawing coordinates.
    internal static IReadOnlyList<CadPoint> Features(DrawingEntity entity)
    {
        var p = entity.Points;
        if (entity.Kind == EntityKind.Circle && p.Count > 0)
        {
            var (x, y) = p[0];
            var r = entity.Radius;
            return [p[0], new(x - r, y), new(x + r, y), new(x, y - r), new(x, y + r)];
        }
        return entity.Kind switch
        {
            EntityKind.Rectangle => RectangleGeometry.Corners(p),
            EntityKind.Line or EntityKind.Centerline or EntityKind.Polyline or EntityKind.Arc => p,
            _ => []
        };
    }

    // Generated edges attach to original geometry only. Dimensions can also attach to
    // generated edges, so refresh those last and store both steps in the same undo item.
    internal static void Expand(DrawingDocument drawing, ref DrawingEntity[] originals, ref DrawingEntity[] edits)
    {
        if (!drawing.Entities.Any(e => e.Attachment != null)) return;
        var tolerance = GeometryTolerance.Distance(drawing.Units);
        var changed = new Dictionary<Guid, DrawingEntity>();
        for (var i = 0; i < edits.Length; i++)
        {
            var edit = edits[i];
            if (edit.Points.SequenceEqual(originals[i].Points) && edit.Radius == originals[i].Radius) continue;
            changed[edit.Id] = edit;
        }
        if (changed.Count == 0) return;
        // Moving an entire view keeps its links. Moving a reference away from
        // its source detaches it, so a later source edit cannot snap it back.
        foreach (var target in changed.Values)
        {
            if (target.Attachment is not { First: { } first } link) continue;
            if (target.DimensionKind == DimensionKind.Angular)
            {
                target.Attachment = link.Second is { } other && Source(first) is { } a && Source(other) is { } b
                    ? AngularDimension.Link(target, a, b, tolerance) : null;
                continue;
            }
            if (target.Points.Count != 2) continue;
            if (target.Kind == EntityKind.Leader)
            {
                var attached = first.Index == -1
                    ? Source(first) is { Kind: EntityKind.Circle } hole &&
                        Math.Abs(EntityGeometry.Distance(hole.Points[0], target.Points[0]) - hole.Radius) < tolerance &&
                        (target.HoleCount == 0 || Math.Abs(target.Radius - hole.Radius) < tolerance && EqualHoles(link, hole))
                    : Resolve(first, true) is { } tip && EntityGeometry.Distance(tip, target.Points[0]) < tolerance;
                if (!attached) target.Attachment = null;
                continue;
            }
            if (target.Kind == EntityKind.Dimension && target.DimensionKind is DimensionKind.Radius or DimensionKind.Diameter)
            {
                if (Source(first) is not { } curve || !ObjectSnapper.TryGetCurve(curve, out var arc) ||
                    EntityInspection.Distance(arc.Center, target.Points[0]) >= tolerance ||
                    Math.Abs(arc.Radius - target.Radius) >= tolerance)
                    target.Attachment = null;
                continue;
            }
            var source = Resolve(first, includeUnchanged: true);
            var matches = source is { } p && target.Kind switch
            {
                EntityKind.Dimension when target.DimensionKind == DimensionKind.Linear =>
                    link.Second is { } second && Resolve(second, includeUnchanged: true) is { } end &&
                    EntityInspection.Distance(p, target.Points[0]) < tolerance && EntityInspection.Distance(end, target.Points[1]) < tolerance,
                _ => target.Points.All(q => Math.Abs(link.Vertical ? q.X - p.X : q.Y - p.Y) < tolerance)
            };
            if (!matches) target.Attachment = null;
        }
        var direct = edits.Select(e => e.Id).ToHashSet();
        var locked = drawing.Layers.Where(l => l.IsLocked).Select(l => l.Id).ToHashSet();
        List<DrawingEntity> before = [], after = [];
        foreach (var dimensions in new[] { false, true })
        {
            foreach (var target in drawing.Entities)
            {
                if (target.Attachment is not { First: { } first } link || dimensions != (target.Kind is EntityKind.Dimension or EntityKind.Leader)
                    || direct.Contains(target.Id) || locked.Contains(target.LayerId) ||
                    target.Points.Count != (target.DimensionKind == DimensionKind.Angular ? 3 : 2)) continue;
                var a = Resolve(first);
                var b = link.Second is { } second ? Resolve(second) : null;
                if (a is null && b is null && !(target.Kind == EntityKind.Leader && link.Sources().Any(changed.ContainsKey))) continue;
                var copy = target.Clone();
                if (target.Kind == EntityKind.Leader)
                {
                    if (first.Index == -1 && Source(first) is { Kind: EntityKind.Circle } hole &&
                        drawing.Entities.Find(e => e.Id == first.Source) is { } old && EqualHoles(link, hole))
                    {
                        var center = hole.Points[0];
                        var angle = Math.Atan2(target.Points[0].Y - old.Points[0].Y, target.Points[0].X - old.Points[0].X);
                        copy.Points[0] = new(center.X + hole.Radius * Math.Cos(angle), center.Y + hole.Radius * Math.Sin(angle));
                        if (copy.HoleCount > 0) copy.Radius = hole.Radius;
                    }
                    else if (a is { } tip) copy.Points[0] = tip;
                    else copy.Attachment = null;
                    if (!LeaderGeometry.Valid(copy))
                    {
                        copy = target.Clone();
                        copy.Attachment = null;
                    }
                }
                else if (dimensions)
                {
                    if (copy.DimensionKind == DimensionKind.Angular && link.Second is { } other)
                    {
                        if (!AngularDimension.Refresh(copy, Source(first), Source(other))) copy.Attachment = null;
                    }
                    else if (copy.DimensionKind == DimensionKind.Linear)
                    {
                        if (a is { } start) copy.Points[0] = start;
                        if (b is { } end) copy.Points[1] = end;
                        if (!DimensionGeometry.TryCreate(copy, out var line)) continue;
                        copy.Radius = line.Length;
                    }
                    else if (copy.DimensionKind is DimensionKind.Radius or DimensionKind.Diameter &&
                        changed.TryGetValue(first.Source, out var source) && ObjectSnapper.TryGetCurve(source, out var circle))
                    {
                        var center = circle.Center;
                        var old = copy.Points[0];
                        var label = copy.Points[1];
                        copy.Points[1] = new(label.X + (center.X - old.X), label.Y + (center.Y - old.Y));
                        copy.Points[0] = center;
                        copy.Radius = circle.Radius;
                        if (!DimensionGeometry.TryCreate(copy, out _)) continue;
                    }
                }
                else if (a is { } station && target.Kind is EntityKind.Line or EntityKind.Centerline)
                {
                    Project(copy, station, link.Vertical);
                }
                if (DrawingEditJournal.SameEntity(copy, target)) continue;
                before.Add(target);
                after.Add(copy);
                changed[copy.Id] = copy;
            }
        }
        if (before.Count == 0) return;
        originals = [.. originals, .. before];
        edits = [.. edits, .. after];

        bool EqualHoles(DraftAttachment link, DrawingEntity hole) => link.OtherHoles.IsDefaultOrEmpty ||
            link.OtherHoles.All(id => Source(new(id, 0)) is { Kind: EntityKind.Circle } other && Math.Abs(other.Radius - hole.Radius) < tolerance);

        DrawingEntity? Source(FeaturePoint point) => changed.GetValueOrDefault(point.Source) ??
            drawing.Entities.Find(e => e.Id == point.Source);

        CadPoint? Resolve(FeaturePoint point, bool includeUnchanged = false)
        {
            var source = includeUnchanged ? Source(point) : changed.GetValueOrDefault(point.Source);
            if (source == null) return null;
            var features = Features(source);
            return point.Index >= 0 && point.Index < features.Count ? features[point.Index] : null;
        }
    }
}
