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
        if (args.Length == 1 && Is(args[0], "Marker") && !expressions.IsEntity(args[0]))
        {
            var markers = Drawing!.Entities.Where(e => Selection.Contains(e.Id) && e.Marker != null)
                .Select(e => e.Marker!.Id).ToHashSet();
            if (markers.Count == 0) return CommandResult.Failure("Select a cut, detail boundary, letter or linked caption.");
            var visibleLayers = Drawing.Layers.Where(l => l.IsVisible).Select(l => l.Id).ToHashSet();
            return ApplySelection(Drawing.Entities.Where(e => e.Marker != null && markers.Contains(e.Marker.Id) &&
                e.ViewCaption == ViewCaptionKind.None && e.IsViewVisible && visibleLayers.Contains(e.LayerId) &&
                (!IsSelectingTargets || CanPickTarget(e))).Select(e => e.Id));
        }
        if (args.Length > 0 && args.All(expressions.IsEntity))
        {
            var visible = Drawing!.Layers.Where(layer => layer.IsVisible).Select(layer => layer.Id).ToHashSet();
            HashSet<Guid> ids = [];
            foreach (var argument in args)
            {
                var entity = expressions.Entity(argument);
                if (!entity.IsViewVisible || !visible.Contains(entity.LayerId)) return CommandResult.Failure("The named entity is hidden.");
                ids.Add(entity.Id);
            }
            return ApplySelection(ids);
        }

        if (args.Length is 1 or 2 && Is(args[0], "View"))
        {
            var members = ViewMembers(args.Length == 2 ? args[1] : null);
            var layers = Drawing!.Layers.Where(l => l.IsVisible).Select(l => l.Id).ToHashSet();
            return ApplySelection(members.Where(e => e.IsViewVisible && layers.Contains(e.LayerId) && (!IsSelectingTargets || CanPickTarget(e)))
                .Select(e => e.Id));
        }
        if (args.Length is 2 or 4 && (Is(args[0], "Type") || Is(args[0], "Layer")))
        {
            string? type = null, layer = null;
            for (var i = 0; i < args.Length; i += 2)
            {
                if (Is(args[i], "Type") && type == null) type = args[i + 1];
                else if (Is(args[i], "Layer") && layer == null) layer = args[i + 1];
                else return CommandResult.Failure("Use SELECT TYPE Circle LAYER \"Cut edges\".");
            }
            return FilterObjects(type, layer);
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
            "Use SELECT ALL, EDITABLE, LAST, NONE, INVERT, PREVIOUS, SAME TYPE, SAME LAYER, SIMILAR or a list of names and IDs such as SELECT #001 #002.");
    }

    private CommandResult FilterObjects(string? type, string? layer)
    {
        if (type != null && !Enum.GetNames<EntityKind>().Any(k => Is(k, type)))
            return CommandResult.Failure($"Unknown object type '{type}'.");
        var visible = Drawing!.Layers.Where(l => l.IsVisible && (layer == null || Is(l.Name, layer)))
            .Select(l => l.Id).ToHashSet();
        var ids = Drawing.Entities.Where(e => e.IsViewVisible && visible.Contains(e.LayerId) && (type == null || Is(e.Kind.ToString(), type))
            && (!IsSelectingTargets || CanPickTarget(e))).Select(e => e.Id).ToArray();
        return ids.Length == 0 ? CommandResult.Failure("No matching visible objects.") : ApplySelection(ids);
    }

    public CommandResult SelectVisible(IEnumerable<Guid> ids)
    {
        if (Drawing is null) return Publish(CommandResult.Failure("Open a drawing first."));
        var requested = ids.ToHashSet();
        var layers = Drawing.Layers.Where(l => l.IsVisible).Select(l => l.Id).ToHashSet();
        return Publish(ApplySelection(Drawing.Entities.Where(e => requested.Contains(e.Id) && e.IsViewVisible &&
            layers.Contains(e.LayerId) && (!IsSelectingTargets || CanPickTarget(e))).Select(e => e.Id)));
    }

    public CommandResult SelectView(Guid id)
    {
        if (Drawing is null) return Publish(CommandResult.Failure("Open a drawing first."));
        var layers = Drawing.Layers.Where(l => l.IsVisible).Select(l => l.Id).ToHashSet();
        return Publish(ApplySelection(Drawing.Entities.Where(e => e.IsViewVisible && e.View?.Id == id && layers.Contains(e.LayerId) &&
            (!IsSelectingTargets || CanPickTarget(e))).Select(e => e.Id)));
    }

    public CommandResult SelectObjects(SelectionAction action) => Publish(SelectGroup(action));

    private CommandResult SelectGroup(SelectionAction action)
    {
        if (Drawing is null) return CommandResult.Failure("Open a drawing first.");
        if (action == SelectionAction.None) return ApplySelection([]);

        var layers = Drawing.Layers.Where(l => l.IsVisible && (action != SelectionAction.Editable || !l.IsLocked))
            .Select(l => l.Id).ToHashSet();
        var candidates = Drawing.Entities.Where(e => e.IsViewVisible && layers.Contains(e.LayerId) && (!IsSelectingTargets || CanPickTarget(e)));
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
