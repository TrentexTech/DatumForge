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
                changes.Add(new(i, Clone(source), parts));
        }
        var edit = new ReplacePathsEdit(action, changes);
        edit.Redo(drawing);
        Push(drawing, edit);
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
