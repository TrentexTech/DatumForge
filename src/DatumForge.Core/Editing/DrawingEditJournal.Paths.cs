using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public sealed partial class DrawingEditJournal
{
    internal void ReplacePaths(DrawingDocument drawing, string action, Dictionary<Guid, DrawingEntity[]> replacements)
    {
        var changes = new List<PathChange>();
        for (var i = 0; i < drawing.Entities.Count; i++)
        {
            var source = drawing.Entities[i];
            if (replacements.TryGetValue(source.Id, out var parts))
            {
                foreach (var part in parts) part.View = source.View;
                changes.Add(new(i, Clone(source), parts));
            }
        }
        var edit = new ReplacePathsEdit(action, changes);
        CommitPathEdit(drawing, edit, replacements.Keys, replacements.Values.SelectMany(parts => parts));
    }

    private void CommitPathEdit(DrawingDocument drawing, IDrawingEdit edit, IEnumerable<Guid> sources, IEnumerable<DrawingEntity> parts)
    {
        // Splitting, joining or trimming can reuse an ID for a different vertex list.
        // Freeze dependent geometry in the same journal entry as the path change.
        var ids = sources.ToHashSet();
        foreach (var part in parts) part.Attachment = null;
        edit = WithHatchChanges(drawing, edit, ids, parts);
        edit.Redo(drawing);
        Push(drawing, edit);
    }

    private static IDrawingEdit DetachReferences(DrawingDocument drawing, IDrawingEdit edit, HashSet<Guid> ids)
    {
        var targets = drawing.Entities.Where(e => !ids.Contains(e.Id) && e.Attachment is { First: { } first } link &&
            (ids.Contains(first.Source) || link.Second is { } second && ids.Contains(second.Source))).Select(Clone).ToArray();
        if (targets.Length > 0)
        {
            var frozen = targets.Select(Clone).ToArray();
            foreach (var target in frozen) target.Attachment = null;
            var detach = new TransformEntitiesEdit("Detach", targets, frozen);
            edit = new BatchEdit(edit.Description, [edit, detach], [], drawing.ActiveLayerId, drawing.ActiveLayerId, null);
        }
        return edit;
    }

    private static IDrawingEdit WithHatchChanges(DrawingDocument drawing, IDrawingEdit edit,
        HashSet<Guid> ids, IEnumerable<DrawingEntity>? parts = null)
    {
        edit = DetachReferences(drawing, edit, ids);
        var targets = drawing.Entities.Where(e => e.Hatch is { Associative: true } h && !ids.Contains(e.Id)
            && h.Loops.Any(l => ids.Contains(l.SourceId)) && !drawing.Layers.Any(l => l.Id == e.LayerId && l.IsLocked))
            .Select(Clone).ToArray();
        if (targets.Length == 0) return edit;
        var byId = drawing.Entities.Where(e => !ids.Contains(e.Id)).ToDictionary(e => e.Id);
        if (parts != null)
            foreach (var part in parts) byId[part.Id] = part;
        var changes = targets.Select(Clone).ToArray();
        foreach (var copy in changes)
            if (!HatchLinks.Refresh(copy, byId)) copy.Hatch = copy.Hatch! with { Associative = false };
        var update = new TransformEntitiesEdit("Update hatch", targets, changes);
        return new BatchEdit(edit.Description, [edit, update], [], drawing.ActiveLayerId, drawing.ActiveLayerId, null);
    }

    private sealed record PathChange(int Index, DrawingEntity Original, DrawingEntity[] Parts);

    private sealed record ReplacePathsEdit(string Description, List<PathChange> Changes) : IDrawingEdit
    {
        public void Undo(DrawingDocument drawing) => Apply(drawing, undo: true);
        public void Redo(DrawingDocument drawing) => Apply(drawing, undo: false);

        private void Apply(DrawingDocument drawing, bool undo)
        {
            // Indices refer to the original drawing. Copy intervening objects in one pass,
            // even when a source disappeared in Join or expanded to many lines in Explode.
            var result = new List<DrawingEntity>(drawing.Entities.Count);
            var cursor = 0;
            foreach (var change in Changes)
            {
                while ((undo ? result.Count : cursor) < change.Index)
                    result.Add(drawing.Entities[cursor++]);

                if (change.Parts.Length == 0)
                {
                    if (undo) result.Add(Clone(change.Original));
                    else cursor++;
                    continue;
                }

                var retained = drawing.Entities[cursor];
                ApplySnapshot(retained, undo ? change.Original : change.Parts[0]);
                result.Add(retained);
                if (!undo)
                    for (var i = 1; i < change.Parts.Length; i++) result.Add(Clone(change.Parts[i]));
                cursor += undo ? change.Parts.Length : 1;
            }
            while (cursor < drawing.Entities.Count) result.Add(drawing.Entities[cursor++]);
            drawing.Entities.Clear();
            drawing.Entities.AddRange(result);
        }
    }
}
