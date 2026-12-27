using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public enum SelectionAction { All, Editable, Last, None, Invert, Previous, SameType, SameLayer, Similar }

public sealed partial class DrawingCommandEngine
{
    private HashSet<Guid> _previousSelection = [];
    public bool HasPreviousSelection => _previousSelection.Count > 0;

    // Retain IDs only. A later recall checks visibility and tool eligibility against the live drawing.
    private bool ReplaceSelection(HashSet<Guid> next)
    {
        if (_selection.SetEquals(next)) return false;
        if (_selection.Count > 0) _previousSelection = _selection;
        _selection = next;
        return true;
    }

    private CommandResult SelectEntities(string[] args, CommandExpressions expressions)
    {
        // Preserve existing scripts that named objects after a new selection option.
        if (args.Length == 1 && expressions.IsEntity(args[0]))
        {
            var entity = expressions.Entity(args[0]);
            if (!Drawing!.Layers.Any(layer => layer.Id == entity.LayerId && layer.IsVisible))
                return CommandResult.Failure("The named entity is hidden.");
            return ApplySelection([entity.Id]);
        }

        SelectionAction? action = string.Join(' ', args).ToUpperInvariant() switch
        {
            "ALL" => SelectionAction.All,
            "EDITABLE" => SelectionAction.Editable,
            "LAST" => SelectionAction.Last,
            "NONE" => SelectionAction.None,
            "INVERT" => SelectionAction.Invert,
            "PREVIOUS" => SelectionAction.Previous,
            "SAME TYPE" => SelectionAction.SameType,
            "SAME LAYER" => SelectionAction.SameLayer,
            "SIMILAR" => SelectionAction.Similar,
            _ => null
        };
        return action.HasValue ? SelectGroup(action.Value) : CommandResult.Failure(
            "Use SELECT ALL, EDITABLE, LAST, NONE, INVERT, PREVIOUS, SAME TYPE, SAME LAYER, SIMILAR, a name or #001.");
    }

    public CommandResult SelectObjects(SelectionAction action) => Publish(SelectGroup(action));

    private CommandResult SelectGroup(SelectionAction action)
    {
        if (Drawing is null) return CommandResult.Failure("Open a drawing first.");
        if (action == SelectionAction.None) return ApplySelection([]);

        var layers = Drawing.Layers.Where(l => l.IsVisible && (action != SelectionAction.Editable || !l.IsLocked))
            .Select(l => l.Id).ToHashSet();
        var candidates = Drawing.Entities.Where(e => layers.Contains(e.LayerId) && (!IsSelectingTargets || CanPickTarget(e)));
        switch (action)
        {
            case SelectionAction.All:
            case SelectionAction.Editable:
                break;
            case SelectionAction.Last:
                candidates = candidates.TakeLast(1);
                break;
            case SelectionAction.Invert:
                candidates = candidates.Where(e => !_selection.Contains(e.Id));
                break;
            case SelectionAction.Previous:
                var previous = candidates.Where(e => _previousSelection.Contains(e.Id)).Select(e => e.Id).ToArray();
                return previous.Length > 0 ? ApplySelection(previous)
                    : CommandResult.Failure("No previous objects are available for this selection.");
            case SelectionAction.SameType:
            case SelectionAction.SameLayer:
            case SelectionAction.Similar:
                var matches = candidates.Where(e => _selection.Contains(e.Id)).Select(MatchKey).ToHashSet();
                if (matches.Count == 0) return CommandResult.Failure("Select an example object first.");
                candidates = candidates.Where(e => matches.Contains(MatchKey(e)));
                break;
            default:
                return CommandResult.Failure("Unknown selection action.");
        }
        return ApplySelection(candidates.Select(e => e.Id));

        // Keep each example's type and layer together when matching a mixed selection.
        (Guid? Layer, EntityKind? Kind, DimensionKind? Dimension) MatchKey(DrawingEntity entity) =>
            (action == SelectionAction.SameType ? null : entity.LayerId,
             action == SelectionAction.SameLayer ? null : entity.Kind,
             action != SelectionAction.SameLayer && entity.Kind == EntityKind.Dimension ? entity.DimensionKind : null);
    }

    private CommandResult ApplySelection(IEnumerable<Guid> selected)
    {
        if (IsSelectingTargets) return UpdateTargets(selected, toggle: false, replace: true);
        SetSelection(selected);
        ReturnToSelect();
        return new(true, true, Selection.Count == 0 ? "No selection" : $"{Selection.Count} selected", CommandEffect.Selection);
    }
}
