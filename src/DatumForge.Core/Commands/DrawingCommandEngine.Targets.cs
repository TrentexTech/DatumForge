using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    public bool IsSelectingTargets { get; private set; }
    private bool SingleTarget => DrawingCommands.IsPathTool(Tool);
    public bool IsSelectingSingleTarget => IsSelectingTargets && SingleTarget;

    public string TargetPrompt => Tool switch
    {
        DrawingCommand.Fillet => _selection.Count == 0 ? "Pick the first line" : "Pick the second line",
        DrawingCommand.Extend => "Pick a line, arc or open polyline",
        _ when SingleTarget => "Pick one editable line, arc, polyline, circle or rectangle",
        _ => $"Select objects · {_selection.Count} selected · Enter or right-click to {(Tool == DrawingCommand.Erase ? "erase" : "continue")}"
    };

    // Both hover and selection use this filter, including for overlapping objects.
    public bool CanPickTarget(DrawingEntity entity) => CanPickTarget(entity, Tool);

    private bool CanPickTarget(DrawingEntity entity, DrawingCommand command) =>
        Drawing?.Layers.Any(l => l.Id == entity.LayerId && l.IsVisible && !l.IsLocked) == true &&
        (command != DrawingCommand.Fillet || entity.Kind == EntityKind.Line && EntityInspection.Problem(entity) is null) &&
        (!DrawingCommands.IsPathTool(command) || PathProblem(entity, command) is null);

    private CommandResult StartTool(DrawingCommand command, bool pickPivot = false)
    {
        var oneLine = command == DrawingCommand.Fillet && _selection.Count == 1;
        if (oneLine && (SelectedPath is not { } line || !CanPickTarget(line, command)))
            return CommandResult.Failure(FilletLinesPrompt);
        if (Drawing is not null && (oneLine || _selection.Count == 0 &&
            (DrawingCommands.IsModify(command) || command == DrawingCommand.Erase)))
        {
            ReturnToSelect();
            Tool = command;
            UsesPickedPivot = pickPivot;
            IsSelectingTargets = true;
            return new(true, false, TargetPrompt, CommandEffect.Tool);
        }
        return command == DrawingCommand.Erase ? Edit(command) : Activate(command, pickPivot);
    }

    public CommandResult PickTargets(IEnumerable<Guid> ids, bool toggle = false) =>
        Publish(UpdateTargets(ids, toggle, replace: false));

    private CommandResult UpdateTargets(IEnumerable<Guid> ids, bool toggle, bool replace)
    {
        if (!IsSelectingTargets || Drawing is null) return CommandResult.Failure("Choose a modify tool first.");
        var matches = ids.ToHashSet();
        var eligible = Drawing.Entities.Where(e => matches.Contains(e.Id) && CanPickTarget(e)).Select(e => e.Id).ToArray();
        if (matches.Count > 0 && eligible.Length == 0)
            return CommandResult.Failure($"Choose an editable object for {Tool}. {TargetPrompt}");
        if (Tool == DrawingCommand.Fillet) return PickFilletLines(eligible, toggle, replace);
        if (SingleTarget && eligible.Length > 1) return CommandResult.Failure(TargetPrompt);

        if (replace || SingleTarget) SetSelection(eligible);
        else if (toggle) _selection.SymmetricExceptWith(eligible);
        else _selection.UnionWith(eligible);
        if (SingleTarget && _selection.Count == 1)
            return Activate(Tool) with { Effect = CommandEffect.Selection };
        return new(true, false, TargetPrompt, CommandEffect.Selection);
    }

    private CommandResult ConfirmTargets()
    {
        if (_selection.Count == 0 || Drawing is null) return CommandResult.Failure(TargetPrompt);
        if (Drawing.Entities.Count(e => _selection.Contains(e.Id) && CanPickTarget(e)) != _selection.Count)
            return CommandResult.Failure("Selection changed. Cancel and select editable objects again.");
        return Tool == DrawingCommand.Erase ? Edit(Tool) : Activate(Tool, UsesPickedPivot);
    }

    public CommandResult CancelTargetSelection()
    {
        if (!IsSelectingTargets) return CommandResult.Failure("No target selection in progress.");
        var previous = Tool;
        ReturnToSelect();
        _selection.Clear();
        return Publish(new(true, true, $"Cancelled {previous}", CommandEffect.Selection));
    }
}
