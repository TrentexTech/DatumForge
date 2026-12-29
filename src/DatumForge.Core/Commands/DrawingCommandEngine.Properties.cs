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
        TextJustification horizontal = default;
        TextVerticalAlignment vertical = default;
        double number = 0;
        if (key == "LAYER")
        {
            destination = editable.FirstOrDefault(l => Is(l.Name.Trim(), value.Trim()));
            if (destination is null) return CommandResult.Failure("Choose a visible, unlocked layer.");
        }
        else if (key == "ALIGNMENT")
        {
            if (selected.Any(e => e.Kind != EntityKind.Text))
                return CommandResult.Failure("Select only text to change alignment.");
            if (value.Split(' ', StringSplitOptions.RemoveEmptyEntries) is not [var row, var column] ||
                !TryAlignment(row, out vertical) || !TryAlignment(column, out horizontal))
                return CommandResult.Failure("Use SET ALIGNMENT bottom|middle|top left|center|right.");
        }
        else if (key == "REFERENCE")
        {
            if (selected.Any(e => e.Kind != EntityKind.Dimension)) return CommandResult.Failure("Select only dimensions.");
            if (!Is(value, "On") && !Is(value, "Off")) return CommandResult.Failure("Choose On or Off.");
        }
        else if (key is "PATTERN" or "ASSOCIATIVE")
        {
            if (selected.Any(e => e.Hatch == null)) return CommandResult.Failure("Select only hatches.");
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
            var original = selected[i];
            var copy = changes[i];
            if (destination is not null) copy.LayerId = destination.Id;
            else if (key == "REFERENCE") copy.IsReference = Is(value, "On");
            else if (key == "PATTERN")
            {
                if (!Enum.TryParse<HatchPattern>(value, true, out var pattern) || !Enum.IsDefined(pattern))
                    return CommandResult.Failure("Choose Parallel, Crosshatch, Steel, Brass or Solid.");
                copy.Hatch = copy.Hatch! with { Pattern = pattern };
                if (HatchGeometry.Problem(copy) is { } error) return CommandResult.Failure(error);
            }
            else if (key == "ASSOCIATIVE")
            {
                if (Is(value, "Off")) copy.Hatch = copy.Hatch! with { Associative = false };
                else if (!Is(value, "On")) return CommandResult.Failure("Choose On or Off.");
                else if (!HatchLinks.Refresh(copy, Drawing.Entities.ToDictionary(e => e.Id)))
                    return CommandResult.Failure("The original boundaries are missing or no longer form a valid hatch.");
            }
            else if (key == "ALIGNMENT")
            {
                var previous = original.TextPlacement;
                if ((previous?.Horizontal ?? TextJustification.Left) == horizontal &&
                    (previous?.Vertical ?? TextVerticalAlignment.Bottom) == vertical) continue;
                copy.TextPlacement = previous is null || MeasureTextInEms is not null
                    ? MeasurePlacement(original.Text!, horizontal, vertical)
                    : previous with { Horizontal = horizontal, Vertical = vertical };
            }
            else if (EntityProperties.Change(copy, key, number, value) is { } problem)
                return CommandResult.Failure(problem);
            if (DrawingEditJournal.SameEntity(original, copy)) continue;
            if (copy.TextPlacement is { } box && key is "ALIGNMENT" or "TEXT" or "HEIGHT" or "ROTATION")
            {
                if (key == "TEXT") copy.TextPlacement = MeasurePlacement(value, box.Horizontal, box.Vertical);
                TextGeometry.SetAnchor(copy, TextGeometry.Anchor(original));
                if (EntityProperties.ValidateEdit(copy) is { } error) return CommandResult.Failure(error);
            }
            changed++;
        }
        preview = changes;
        if (changed == 0) return new(true, true, "Property unchanged.");
        if (!commit) return new(true, true, "Preview");
        Journal.ApplyProperties(Drawing, selected, changes);
        ReturnToSelect();
        return new(true, true, $"Updated {key} on {changed} {(changed == 1 ? "object" : "objects")}", CommandEffect.Properties);
    }
}
