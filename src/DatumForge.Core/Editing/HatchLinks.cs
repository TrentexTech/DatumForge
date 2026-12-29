using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

internal static class HatchLinks
{
    // Each array position is a separate copy of the complete source selection.
    public static void AssignCopyIds(DrawingEntity[] copies, int groupSize)
    {
        if (copies.Length == 0) return;
        var ids = new Dictionary<Guid, Guid>();
        for (var start = 0; start < copies.Length; start += groupSize)
        {
            ids.Clear();
            var views = new Dictionary<Guid, DrawingView>();
            var markers = new Dictionary<Guid, DrawingMarker>();
            var group = copies.AsSpan(start, groupSize);
            foreach (var copy in group)
            {
                if (copy.Marker is { } marker)
                {
                    if (!markers.TryGetValue(marker.Id, out var clone))
                        markers.Add(marker.Id, clone = marker with { Id = Guid.NewGuid() });
                    copy.Marker = clone;
                }
                if (copy.View is { } view)
                {
                    if (!views.TryGetValue(view.Id, out var clone))
                        views.Add(view.Id, clone = view with { Id = Guid.NewGuid(), MemberIds = [], Origin = null });
                    copy.View = clone;
                }
                var old = copy.Id;
                copy.Id = Guid.NewGuid();
                ids[old] = copy.Id;
            }
            foreach (var copy in group)
            {
                if (copy.Attachment is { } link)
                    copy.Attachment = link.Sources().All(ids.ContainsKey)
                        ? link with
                        {
                            First = link.First with { Source = ids[link.First.Source] },
                            Second = link.Second is { } second ? second with { Source = ids[second.Source] } : null,
                            OtherHoles = link.OtherHoles.IsDefaultOrEmpty ? default : [.. link.OtherHoles.Select(id => ids[id])]
                        }
                        : null;
                if (copy.Hatch is { } h)
                    copy.Hatch = h with
                    {
                        Associative = h.Associative && h.Loops.All(l => ids.ContainsKey(l.SourceId)),
                        Loops = [.. h.Loops.Select(l => l with { SourceId = ids.GetValueOrDefault(l.SourceId) })]
                    };
            }
        }
    }

    public static bool Refresh(DrawingEntity hatch, IReadOnlyDictionary<Guid, DrawingEntity> byId)
    {
        var h = hatch.Hatch!;
        List<DrawingEntity> sources = [];
        foreach (var loop in h.Loops)
        {
            if (!byId.TryGetValue(loop.SourceId, out var source)) return false;
            sources.Add(source);
        }
        var result = HatchGeometry.Create(sources, h.Pattern, h.Spacing, h.Angle, hatch.Points[0]);
        if (result == null || HatchGeometry.Problem(result) != null) return false;
        hatch.Points = result.Points;
        hatch.Hatch = h.Loops.SequenceEqual(result.Hatch!.Loops) ? h with { Associative = true } : result.Hatch;
        return true;
    }

    public static void Expand(DrawingDocument drawing, ref DrawingEntity[] originals, ref DrawingEntity[] changes)
    {
        if (!drawing.Entities.Any(e => e.Hatch is { Associative: true })) return;
        var edited = new HashSet<Guid>();
        var byId = drawing.Entities.ToDictionary(e => e.Id);
        for (var i = 0; i < changes.Length; i++)
        {
            var change = changes[i];
            byId[change.Id] = change;
            if (change.Radius != originals[i].Radius || !change.Points.SequenceEqual(originals[i].Points))
                edited.Add(change.Id);
        }
        if (edited.Count == 0) return;
        var locked = drawing.Layers.Where(l => l.IsLocked).Select(l => l.Id).ToHashSet();
        List<DrawingEntity> before = [], after = [];
        foreach (var original in drawing.Entities)
        {
            if (original.Hatch is not { Associative: true } h || locked.Contains(original.LayerId)) continue;
            var target = byId[original.Id];
            if (target.Hatch is not { Associative: true }) continue;
            if (edited.Contains(original.Id) && !target.Points.Skip(1).SequenceEqual(original.Points.Skip(1)) &&
                !h.Loops.All(l => edited.Contains(l.SourceId)))
            {
                target.Hatch = target.Hatch with { Associative = false };
                continue;
            }
            if (!h.Loops.Any(l => edited.Contains(l.SourceId))) continue;
            var direct = !ReferenceEquals(target, original);
            var copy = direct ? target : original.Clone();
            if (!Refresh(copy, byId)) copy.Hatch = h with { Associative = false };
            if (direct || DrawingEditJournal.SameEntity(copy, original)) continue;
            before.Add(original);
            after.Add(copy);
        }
        if (before.Count == 0) return;
        originals = [.. originals, .. before];
        changes = [.. changes, .. after];
    }
}
