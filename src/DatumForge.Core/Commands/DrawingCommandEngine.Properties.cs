using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private const string PropertyUsage = "Select objects, then use SET property value, for example SET RADIUS 25.";

    public CommandResult PreviewProperty(string key, string value, out IReadOnlyList<DrawingEntity> preview) =>
        ChangeProperty(key, value, Expressions, false, out preview);

    public CommandResult SetProperty(string key, string value) =>
        Publish(ChangeProperty(key, value, Expressions, true, out _));

    private CommandResult ChangeProperty(string key, string value, CommandExpressions expressions, bool commit,
        out IReadOnlyList<DrawingEntity> preview)
    {
        preview = [];
        if (Drawing is null || Selection.Count == 0) return CommandResult.Failure(PropertyUsage);
        if (Anchor is not null) return CommandResult.Failure("Finish or cancel the current operation first.");
        var selected = Drawing.Entities.Where(e => Selection.Contains(e.Id)).ToArray();
        if (selected.Length != Selection.Count) return CommandResult.Failure("Select objects in this drawing.");
        var editable = Drawing.Layers.Where(l => l.IsVisible && !l.IsLocked).ToArray();
        var layerIds = editable.Select(l => l.Id).ToHashSet();
        if (selected.Any(e => !layerIds.Contains(e.LayerId)))
            return CommandResult.Failure("The selection includes a locked or hidden layer.");

        key = key.ToUpperInvariant();
        DrawingLayer? destination = null;
        double number = 0;
        if (key == "LAYER")
        {
            destination = editable.FirstOrDefault(l => Is(l.Name.Trim(), value.Trim()));
            if (destination is null) return CommandResult.Failure("Choose a visible, unlocked layer.");
        }
        else if (key != "TEXT")
        {
            try { number = expressions.Evaluate(value); }
            catch (ExpressionError error) { return CommandResult.Failure(error.Message); }
        }

        // A bad value on even one object must leave the entire selection and redo history intact.
        var changes = selected.Select(e => e.Clone()).ToArray();
        var changed = 0;
        for (var i = 0; i < changes.Length; i++)
        {
            if (destination is not null) changes[i].LayerId = destination.Id;
            else if (EntityProperties.Change(changes[i], key, number, value) is { } problem)
                return CommandResult.Failure(problem);
            if (selected[i].TextPlacement is { } box && key is "TEXT" or "HEIGHT" or "ROTATION" &&
                !DrawingEditJournal.SameEntity(selected[i], changes[i]))
            {
                if (key == "TEXT")
                    changes[i].TextPlacement = MeasurePlacement(value, box.Horizontal, box.Vertical);
                TextGeometry.SetAnchor(changes[i], TextGeometry.Anchor(selected[i]));
                if (EntityProperties.ValidateEdit(changes[i]) is { } error) return CommandResult.Failure(error);
            }
            if (!DrawingEditJournal.SameEntity(selected[i], changes[i])) changed++;
        }
        preview = changes;
        if (changed == 0) return new(true, true, "Property unchanged.");
        if (!commit) return new(true, true, "Preview");
        Journal.ApplyProperties(Drawing, selected, changes);
        ReturnToSelect();
        return new(true, true, $"Updated {key} on {changed} {(changed == 1 ? "object" : "objects")}", CommandEffect.Properties);
    }
}
