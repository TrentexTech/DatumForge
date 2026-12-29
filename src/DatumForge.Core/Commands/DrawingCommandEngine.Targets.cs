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
        DrawingCommand.Fillet or DrawingCommand.Chamfer => _selection.Count == 0
            ? "Pick a polyline, rectangle or the first line segment" : "Pick the second line segment",
        DrawingCommand.Extend => "Pick a line, arc or open polyline",
        DrawingCommand.Stretch => $"Box or pick vertices · {_stretchGrips.Count} selected · Enter or right-click to continue",
        DrawingCommand.Join => $"Select connected lines, arcs, open polylines, splines or Bézier curves · {_selection.Count} selected · Enter or right-click to join",
        DrawingCommand.Explode => $"Select polylines, splines, Bézier curves, rectangles, circles, arcs or ellipses · {_selection.Count} selected · Enter or right-click to explode",
        DrawingCommand.Split or DrawingCommand.Trim => "Pick one editable line, arc, polyline, circle, ellipse, rectangle or Bézier curve",
        _ when SingleTarget => "Pick one editable line, arc, polyline, circle, ellipse or rectangle",
        _ => $"Select objects · {_selection.Count} selected · Enter or right-click to {(Tool == DrawingCommand.Erase ? "erase" : "continue")}"
    };

    // Both hover and selection use this filter, including for overlapping objects.
    public bool CanPickTarget(DrawingEntity entity) =>
        (!DrawingCommands.IsCornerTool(Tool) || !IsSelectingTargets || _selection.Count == 0 || IsSingleSegment(entity)) &&
        CanPickTarget(entity, Tool);

    private bool OnEditableLayer(DrawingEntity entity) =>
        entity.IsViewVisible && Drawing?.Layers.Any(l => l.Id == entity.LayerId && l.IsVisible && !l.IsLocked) == true;

    private bool CanPickTarget(DrawingEntity entity, DrawingCommand command) =>
        OnEditableLayer(entity) &&
        (command is not (DrawingCommand.Array or DrawingCommand.Stretch) || EntityInspection.Problem(entity) is null) &&
        (command != DrawingCommand.Join || PathAssembly.CanJoin(entity)) &&
        (command != DrawingCommand.Explode || PathAssembly.CanExplode(entity)) &&
        (!DrawingCommands.IsCornerTool(command) || SupportsCorner(entity)) &&
        (!DrawingCommands.IsPathTool(command) || PathProblem(entity, command) is null);

    private (DrawingCommand Command, bool PickPivot)? _lastTool;
    public DrawingCommand? LastTool => _lastTool?.Command;

    public CommandResult RepeatLastTool() =>
        Drawing is not null && Tool == DrawingCommand.Select && _lastTool is { } last
            ? Publish(StartTool(last.Command, last.PickPivot))
            : Publish(CommandResult.Failure("Return to Select after using a tool to repeat it."));

    private CommandResult StartTool(DrawingCommand command, bool pickPivot = false)
    {
        var result = StartToolCore(command, pickPivot);
        if (result.Success && command != DrawingCommand.Select && !DrawingCommands.UsesSelectionOnly(command))
            _lastTool = (command, pickPivot);
        return result;
    }

    private CommandResult StartToolCore(DrawingCommand command, bool pickPivot)
    {
        var cornerLine = DrawingCommands.IsCornerTool(command) && SelectedPath is { } line && IsSingleSegment(line) ? line : null;
        if (cornerLine is not null && !CanPickTarget(cornerLine, command))
            return CommandResult.Failure(CornerTargetsPrompt);
        var firstJoinPath = command == DrawingCommand.Join && SelectedPath is { } path && CanPickTarget(path, command);
        if (Drawing is not null && (cornerLine is not null || firstJoinPath || _selection.Count == 0 &&
            (DrawingCommands.IsModify(command) || command == DrawingCommand.Erase)))
        {
            ReturnToSelect();
            Tool = command;
            UsesPickedPivot = pickPivot;
            IsSelectingTargets = true;
            return new(true, false, TargetPrompt, CommandEffect.Tool);
        }
        return DrawingCommands.UsesSelectionOnly(command) ? Edit(command) : Activate(command, pickPivot);
    }

    public CommandResult PickTargets(IEnumerable<Guid> ids, bool toggle = false) =>
        Publish(UpdateTargets(ids, toggle, replace: false));

    private CommandResult UpdateTargets(IEnumerable<Guid> ids, bool toggle, bool replace)
    {
        if (!IsSelectingTargets || Drawing is null) return CommandResult.Failure("Choose a modify tool first.");
        var matches = ids.ToHashSet();
        if (Tool == DrawingCommand.Stretch)
        {
            var sources = StretchSources(matches);
            if (matches.Count > 0 && sources.Length == 0) return CommandResult.Failure(TargetPrompt);
            return UpdateStretchPoints(sources.SelectMany(StretchPlan.Handles), toggle, replace);
        }
        var eligible = Drawing.Entities.Where(e => matches.Contains(e.Id) && CanPickTarget(e)).Select(e => e.Id).ToArray();
        if (matches.Count > 0 && eligible.Length == 0)
            return CommandResult.Failure($"Choose an editable object for {Tool}. {TargetPrompt}");
        if (DrawingCommands.IsCornerTool(Tool)) return PickCornerTargets(eligible, toggle, replace);
        if (SingleTarget && eligible.Length > 1) return CommandResult.Failure(TargetPrompt);

        if (replace || SingleTarget) SetSelection(eligible);
        else
        {
            var next = new HashSet<Guid>(_selection);
            if (toggle) next.SymmetricExceptWith(eligible);
            else next.UnionWith(eligible);
            ReplaceSelection(next);
        }
        if (SingleTarget && _selection.Count == 1)
            return Activate(Tool) with { Effect = CommandEffect.Selection };
        return new(true, false, TargetPrompt, CommandEffect.Selection);
    }

    private CommandResult ConfirmTargets()
    {
        if (_selection.Count == 0 || Drawing is null) return CommandResult.Failure(TargetPrompt);
        if (Drawing.Entities.Count(e => _selection.Contains(e.Id) && CanPickTarget(e)) != _selection.Count)
            return CommandResult.Failure("Selection changed. Cancel and select editable objects again.");
        return DrawingCommands.UsesSelectionOnly(Tool) ? Edit(Tool) : Activate(Tool, UsesPickedPivot);
    }

    public CommandResult CancelTargetSelection()
    {
        if (!IsSelectingTargets) return CommandResult.Failure("No target selection in progress.");
        var previous = Tool;
        ReturnToSelect();
        ReplaceSelection([]);
        return Publish(new(true, true, $"Cancelled {previous}", CommandEffect.Selection));
    }
}
