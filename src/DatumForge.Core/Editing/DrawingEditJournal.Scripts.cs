using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public sealed partial class DrawingEditJournal
{
    // Commands write only to this private drawing. The live journal is untouched
    // until the last line succeeds, including its redo stack and spatial revision.
    internal sealed class ScriptBatch(DrawingDocument drawing, LayoutDefinition? layout)
    {
        public DrawingEditJournal Journal { get; } = new() { StagingScript = true };
        public DrawingDocument Drawing { get; } = new()
        {
            Id = drawing.Id,
            Units = drawing.Units,
            DimensionStyle = drawing.DimensionStyle,
            LetteringFont = drawing.LetteringFont,
            ActiveLayerId = drawing.ActiveLayerId,
            Layers = drawing.Layers.Select(layer => layer.Clone()).ToList(),
            Entities = drawing.Entities.Select(entity => entity.Clone()).ToList()
        };

        public LayoutDefinition? Layout { get; } = layout is null ? null : new()
        {
            ShowGrid = layout.ShowGrid,
            SnapToGrid = layout.SnapToGrid,
            SnapToObjects = layout.SnapToObjects,
            OrthographicTracking = layout.OrthographicTracking,
            PolarTracking = layout.PolarTracking
        };

        public bool CommitTo(DrawingEditJournal destination, int commandCount)
        {
            var edits = Journal.StateFor(Drawing.Id).Undo;
            // The script language can append layers and change the current layer.
            // Moves between layers are already in the geometry journal.
            var added = Drawing.Layers.Skip(drawing.Layers.Count).ToArray();
            var aids = layout is not null && Layout is not null
                ? new AidChange(layout, Aids.Read(layout), Aids.Read(Layout)) : null;
            if (aids is not null && aids.Before == aids.After) aids = null;
            if (added.Length == 0 && drawing.ActiveLayerId == Drawing.ActiveLayerId && aids is null &&
                (edits.Count == 0 || SameEntities(drawing.Entities, Drawing.Entities)))
                return false;

            var description = commandCount == 1 ? "Script (1 command)" : $"Script ({commandCount} commands)";
            var edit = new BatchEdit(description, edits.ToArray(), added, drawing.ActiveLayerId, Drawing.ActiveLayerId, aids);
            edit.Redo(drawing);
            destination.Push(drawing, edit);
            return true;
        }

        // A temporary construction can be erased again, or transforms can cancel.
        // Identity and draw order matter as well as coordinates.
        private static bool SameEntities(List<DrawingEntity> before, List<DrawingEntity> after)
        {
            if (before.Count != after.Count) return false;
            for (var i = 0; i < before.Count; i++)
            {
                if (!SameEntity(before[i], after[i])) return false;
            }
            return true;
        }
    }

    internal void Import(DrawingDocument drawing, DrawingLayer[] layers, DrawingEntity[] entities, string action = "Import")
    {
        var edit = new BatchEdit($"{action} {entities.Length} entities", [new AddEntitiesEdit(action, entities)],
            layers, drawing.ActiveLayerId, drawing.ActiveLayerId, null);
        edit.Redo(drawing);
        Push(drawing, edit, entities.Length);
    }

    private sealed record BatchEdit(string Description, IDrawingEdit[] NewestFirst, DrawingLayer[] Added,
        Guid? PreviousLayer, Guid? CurrentLayer, AidChange? Aids) : IDrawingEdit
    {
        public void Undo(DrawingDocument drawing)
        {
            foreach (var edit in NewestFirst) edit.Undo(drawing);
            foreach (var layer in Added) drawing.Layers.Remove(layer);
            if (PreviousLayer != CurrentLayer || Added.Any(layer => layer.Id == drawing.ActiveLayerId))
                SetLayer(drawing, PreviousLayer);
            Aids?.Apply(undo: true);
        }

        public void Redo(DrawingDocument drawing)
        {
            foreach (var layer in Added) RestoreLayer(drawing, layer, drawing.Layers.Count);
            for (var i = NewestFirst.Length - 1; i >= 0; i--) NewestFirst[i].Redo(drawing);
            if (PreviousLayer != CurrentLayer) SetLayer(drawing, CurrentLayer);
            Aids?.Apply(undo: false);
        }

        private static void SetLayer(DrawingDocument drawing, Guid? id)
        {
            drawing.ActiveLayerId = id;
            if (id is not null) drawing.ActiveLayerId = drawing.GetActiveLayer()?.Id;
        }
    }

    private readonly record struct Aids(bool Grid, bool Snap, bool ObjectSnap, bool Ortho, bool Polar)
    {
        public static Aids Read(LayoutDefinition layout) => new(layout.ShowGrid, layout.SnapToGrid,
            layout.SnapToObjects, layout.OrthographicTracking, layout.PolarTracking);
    }

    private sealed record AidChange(LayoutDefinition Layout, Aids Before, Aids After)
    {
        // Only restore settings this script changed, on the layout where it ran.
        // Ortho and Polar form one mutually exclusive choice.
        public void Apply(bool undo)
        {
            var target = undo ? Before : After;
            if (Before.Grid != After.Grid) Layout.ShowGrid = target.Grid;
            if (Before.Snap != After.Snap) Layout.SnapToGrid = target.Snap;
            if (Before.ObjectSnap != After.ObjectSnap) Layout.SnapToObjects = target.ObjectSnap;
            if (Before.Ortho == After.Ortho && Before.Polar == After.Polar) return;
            Layout.OrthographicTracking = target.Ortho;
            Layout.PolarTracking = target.Polar;
        }
    }
}
