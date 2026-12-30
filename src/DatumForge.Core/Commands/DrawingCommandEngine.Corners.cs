using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private const string FilletRadiusPrompt = "Enter a positive fillet radius.";
    private const string CornerTargetsPrompt = "Choose a polyline corner, a rectangle or two straight segments.";
    public double? FilletRadius { get; private set; }
    public string FilletPrompt => FilletRadius is { } radius
        ? $"Radius {CommandExpressions.Format(radius)} · " + (Selection.Count == 1
            ? "Pick the vertex to round." : "Pick inside the corner to keep.")
        : FilletRadiusPrompt;

    private static bool IsSingleSegment(DrawingEntity entity) =>
        entity.Kind is EntityKind.Line or EntityKind.Polyline && entity.Points.Count == 2;

    private static bool SupportsCorner(DrawingEntity entity) =>
        (IsSingleSegment(entity) || PathCorner.Supports(entity)) && EntityInspection.Problem(entity) is null;

    private DrawingEntity? CornerPath(out string error)
    {
        error = CornerTargetsPrompt;
        return SelectedPath is { } source && !IsSingleSegment(source) &&
            OnEditableLayer(source) && SupportsCorner(source) ? source : null;
    }

    private bool CornerTargetsValid(out string error) => Selection.Count == 1
        ? CornerPath(out error) is not null : CornerLines(Selection, out error) is not null;

    // Check the live entries on every preview without searching the entire drawing on pointer moves.
    private (int First, int Second) _cornerIndices = (-1, -1);

    private LineCorner? CornerLines(IReadOnlySet<Guid> selection, out string error)
    {
        error = CornerTargetsPrompt;
        if (Drawing is null || selection.Count != 2) return null;
        var entities = Drawing.Entities;
        var (i, j) = _cornerIndices;
        if (i < 0 || j >= entities.Count || !selection.Contains(entities[i].Id) || !selection.Contains(entities[j].Id))
        {
            i = entities.FindIndex(e => selection.Contains(e.Id));
            if (i < 0) return null;
            j = entities.FindIndex(i + 1, e => selection.Contains(e.Id));
            if (j < 0) return null;
            _cornerIndices = (i, j);
        }
        var first = entities[i];
        var second = entities[j];
        if (first.Id == second.Id || !IsSingleSegment(first) || !IsSingleSegment(second) ||
            !OnEditableLayer(first) || !SupportsCorner(first) ||
            !OnEditableLayer(second) || !SupportsCorner(second)) return null;
        if (Tool == DrawingCommand.Chamfer && second.Id == _firstChamferLine) (first, second) = (second, first);
        error = "Choose two non-parallel lines.";
        if (LineCorner.FromLines(first, second) is not { } corner) return null;
        error = "";
        return corner;
    }

    private CommandResult PickCornerTargets(Guid[] eligible, bool toggle, bool replace)
    {
        var next = replace ? new HashSet<Guid>() : new HashSet<Guid>(Selection);
        if (toggle) next.SymmetricExceptWith(eligible);
        else next.UnionWith(eligible);
        if (next.Count > 2) return CommandResult.Failure(CornerTargetsPrompt);
        if (next.Count == 2 && CornerLines(next, out var error) is null) return CommandResult.Failure(error);
        var firstLine = Tool == DrawingCommand.Chamfer && next.Count == 2 &&
            SelectedPath is { } first && IsSingleSegment(first) && next.Contains(first.Id) ? first.Id : (Guid?)null;
        SetSelection(next);
        _firstChamferLine = firstLine;
        IsSelectingTargets = next.Count == 0 || SelectedPath is { } segment && IsSingleSegment(segment);
        var prompt = IsSelectingTargets ? TargetPrompt : Tool == DrawingCommand.Chamfer ? ChamferPrompt : FilletPrompt;
        return new(true, !IsSelectingTargets, prompt, CommandEffect.Selection);
    }

    private CornerPlan? PreviewCorner(CadPoint point, CornerCut cut, out string error)
    {
        if (Selection.Count == 1)
            return CornerPath(out error) is { } path ? PathCorner.Plan(path, cut, point, out error) : null;
        return CornerLines(Selection, out error)?.Plan(cut, point, out error);
    }

    public FilletPreview? PreviewFillet(CadPoint point, out string error, double? radius = null)
    {
        radius ??= FilletRadius;
        error = FilletRadiusPrompt;
        if (Tool != DrawingCommand.Fillet || radius is not > 0 || !double.IsFinite(radius.Value)) return null;
        return PreviewCorner(point, new(radius.Value, DistanceTolerance), out error) is { } plan
            ? new(plan.First, plan.Second, plan.Join) : null;
    }

    private CommandResult FilletArguments(string[] args)
    {
        if (args.Length != 2) return CommandResult.Failure("Use FILLET [path | firstLine secondLine] radius cornerPoint.");
        var radius = Expressions.Evaluate(args[0]);
        return CoordinateParser.TryResolve(Expressions.ResolveInput(args[1]), null, out var point, out var error)
            ? FilletAt(point, radius) : CommandResult.Failure(error);
    }

    private CommandResult FilletAt(CadPoint point, double? radius)
    {
        if (PreviewFillet(point, out var error, radius) is not { } plan) return CommandResult.Failure(error);
        var arc = Journal.ApplyCorner(Drawing!, "Fillet", plan.First, plan.Second, plan.Arc);
        ReturnToSelect();
        var target = plan.First.Kind == EntityKind.Line ? "two lines" : "corner";
        return CommandResult.Edited($"Filleted {target} with radius {CommandExpressions.Format(radius!.Value)}.", arc);
    }
}
