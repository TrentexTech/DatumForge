using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private CadSelectionBounds? _crossingWindow;
    private readonly HashSet<EntityGrip> _stretchGrips = [];
    private StretchPlan? _stretchPlan;

    public IReadOnlySet<EntityGrip> StretchGrips => _stretchGrips;

    // A crossing selection normally retains only entity IDs. Stretch also needs its vertex boundary.
    public void SetViewportSelection(IEnumerable<Guid> ids, CadSelectionBounds? crossingWindow)
    {
        SetSelection(ids);
        _crossingWindow = crossingWindow;
    }

    public EntityGrip[] StretchPointsIn(CadSelectionBounds bounds, DrawingSpatialIndex? index = null)
    {
        if (Drawing is null) return [];
        var candidates = index?.Query(Drawing, bounds.Inflate(1e-9)) ?? Drawing.Entities;
        return candidates.Where(e => CanPickTarget(e, DrawingCommand.Stretch))
            .SelectMany(StretchPlan.Handles).Where(g => bounds.Contains(g.Position)).ToArray();
    }

    public CommandResult PickStretchPoints(IEnumerable<EntityGrip> points, bool toggle = false) =>
        Publish(UpdateStretchPoints(points, toggle, replace: false));

    private CommandResult UpdateStretchPoints(IEnumerable<EntityGrip> points, bool toggle, bool replace)
    {
        if (!IsSelectingTargets || Tool != DrawingCommand.Stretch)
            return CommandResult.Failure("Choose Stretch first.");
        if (replace) _stretchGrips.Clear();
        if (toggle) _stretchGrips.SymmetricExceptWith(points);
        else _stretchGrips.UnionWith(points);
        ReplaceSelection(_stretchGrips.Select(g => g.EntityId).ToHashSet());
        return new(true, false, TargetPrompt, CommandEffect.Selection);
    }

    private DrawingEntity[] StretchSources(IReadOnlySet<Guid> ids) => Drawing!.Entities
        .Where(e => ids.Contains(e.Id) && CanPickTarget(e, DrawingCommand.Stretch)).ToArray();

    private CommandResult BeginStretch()
    {
        if (Drawing is null) return CommandResult.Failure("Open a drawing first.");
        var sources = StretchSources(Selection);
        var handles = sources.SelectMany(StretchPlan.Handles);
        if (Tool == DrawingCommand.Stretch)
            handles = handles.Where(_stretchGrips.Contains);
        else if (_crossingWindow is { } bounds)
            handles = handles.Where(g => bounds.Contains(g.Position));

        var grips = handles.ToArray();
        if (grips.Length == 0) return CommandResult.Failure("Select editable vertices inside the stretch window.");
        if (Tool == DrawingCommand.Stretch && grips.Length != _stretchGrips.Count)
            return CommandResult.Failure("Selected vertices changed. Cancel and select them again.");

        ReturnToSelect();
        Tool = DrawingCommand.Stretch;
        _stretchGrips.UnionWith(grips);
        ReplaceSelection(grips.Select(g => g.EntityId).ToHashSet());
        _stretchPlan = new(sources.Where(e => Selection.Contains(e.Id)).ToArray(), grips);
        return new(true, true, "Stretch · Pick a base point, then a target point.", CommandEffect.Selection);
    }

    public IReadOnlyList<DrawingEntity>? PreviewStretch(CadPoint target, out string? error)
    {
        error = null;
        return Tool == DrawingCommand.Stretch && Anchor is { } start && _stretchPlan is { } plan
            ? plan.Preview(start, target, out error) : null;
    }

    private CommandResult StretchPoint(CadPoint point)
    {
        if (_stretchPlan is null) return CommandResult.Failure("Select vertices to stretch.");
        if (Anchor is not { } start)
        {
            Anchor = point;
            return CommandResult.Pending("Pick a target or enter a displacement.");
        }
        var sources = StretchSources(Selection);
        if (!_stretchPlan.Matches(sources))
            return CommandResult.Failure("Geometry or layers changed. Cancel and select the vertices again.");
        return CommitStretch(_stretchPlan, sources, start, point);
    }

    private CommandResult CommitStretch(StretchPlan plan, DrawingEntity[] sources, CadPoint start, CadPoint end)
    {
        var changes = plan.Preview(start, end, out var error);
        if (error is not null) return CommandResult.Failure(error);
        Journal.Stretch(Drawing!, sources, changes);
        ReturnToSelect();
        return CommandResult.Edited($"Stretched {sources.Length} {(sources.Length == 1 ? "object" : "objects")}.");
    }

    private CommandResult StretchArguments(string[] args, CommandExpressions expressions)
    {
        if (args.Length is not (3 or 4))
            return CommandResult.Failure("Use STRETCH corner1 corner2 @dx,dy or STRETCH corner1 corner2 base target.");
        var start = new CadPoint();
        if (!CoordinateParser.TryResolve(expressions.ResolveInput(args[0]), null, out var first, out var error) ||
            !CoordinateParser.TryResolve(expressions.ResolveInput(args[1]), first, out var second, out error) ||
            (args.Length == 4 && !CoordinateParser.TryResolve(expressions.ResolveInput(args[2]), null, out start, out error)) ||
            !CoordinateParser.TryResolve(expressions.ResolveInput(args[^1]), start, out var end, out error))
            return CommandResult.Failure(error);
        if (!IsFinite(first) || !IsFinite(second) || !IsFinite(start) || !IsFinite(end))
            return CommandResult.Failure("Point out of range.");
        var bounds = CadSelectionBounds.FromPoints(first, second);
        var sources = Drawing!.Entities.Where(e => (Selection.Count == 0 || Selection.Contains(e.Id)) &&
            CanPickTarget(e, DrawingCommand.Stretch)).ToArray();
        var grips = sources.SelectMany(StretchPlan.Handles).Where(g => bounds.Contains(g.Position)).ToArray();
        if (grips.Length == 0) return CommandResult.Failure("No editable vertices in the stretch window.");
        var ids = grips.Select(g => g.EntityId).ToHashSet();
        var affected = sources.Where(e => ids.Contains(e.Id)).ToArray();
        return CommitStretch(new(affected, grips), affected, start, end);
    }
}
