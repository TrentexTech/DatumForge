using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public sealed partial class DrawingEditJournal
{
    // Atomic scripts already capture their layer changes in the outer batch.
    private bool StagingScript { get; init; }

    internal void ActivateLayer(DrawingDocument drawing, DrawingLayer layer, bool create)
    {
        var previous = drawing.ActiveLayerId;
        if (create) drawing.Layers.Add(layer);
        drawing.ActiveLayerId = layer.Id;
        if (StagingScript || previous == layer.Id) return;
        Push(drawing, new BatchEdit($"{(create ? "Create" : "Activate")} layer {layer.Name}",
            [], create ? [layer] : [], previous, layer.Id, null));
    }

    internal void RecordLayerChange(DrawingDocument drawing, DrawingLayer before, DrawingLayer after)
    {
        var previous = drawing.ActiveLayerId;
        drawing.ActiveLayerId = drawing.GetActiveLayer()?.Id;
        Push(drawing, new LayerSettingsEdit(before.Clone(), after.Clone(), previous, drawing.ActiveLayerId));
    }

    private sealed record LayerSettingsEdit(DrawingLayer Before, DrawingLayer After,
        Guid? Previous, Guid? Current) : IDrawingEdit
    {
        public string Description => $"Edit layer {After.Name}";
        public void Undo(DrawingDocument drawing) => Apply(drawing, Before, Previous);
        public void Redo(DrawingDocument drawing) => Apply(drawing, After, Current);

        private static void Apply(DrawingDocument drawing, DrawingLayer snapshot, Guid? active)
        {
            // Earlier delete and import entries retain the original layer instance.
            var layer = drawing.Layers.Single(l => l.Id == snapshot.Id);
            layer.Name = snapshot.Name;
            layer.Color = snapshot.Color;
            layer.LineType = snapshot.LineType;
            layer.LineWeightMm = snapshot.LineWeightMm;
            layer.IsVisible = snapshot.IsVisible;
            layer.IsLocked = snapshot.IsLocked;
            drawing.ActiveLayerId = active;
        }
    }
}
