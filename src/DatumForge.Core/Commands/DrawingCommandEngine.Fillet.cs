using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private const string FilletRadiusPrompt = "Enter a positive fillet radius.";
    private const string FilletLinesPrompt = "Choose two distinct lines on visible, unlocked layers.";
    public double? FilletRadius { get; private set; }
    public string FilletPrompt => FilletRadius is { } radius
        ? $"Radius {CommandExpressions.Format(radius)} · Pick inside the corner to keep."
        : FilletRadiusPrompt;

    // Check the live entries on every preview without searching the entire drawing on pointer moves.
    private (int First, int Second) _filletIndices = (-1, -1);

    private LineFillet? FilletLines(IReadOnlySet<Guid> selection, out string error)
    {
        error = FilletLinesPrompt;
        if (Drawing is null || selection.Count != 2) return null;
        var entities = Drawing.Entities;
        var (i, j) = _filletIndices;
        if (i < 0 || j >= entities.Count || !selection.Contains(entities[i].Id) || !selection.Contains(entities[j].Id))
        {
            i = entities.FindIndex(e => selection.Contains(e.Id));
            if (i < 0) return null;
            j = entities.FindIndex(i + 1, e => selection.Contains(e.Id));
            if (j < 0) return null;
            _filletIndices = (i, j);
        }
        var first = entities[i];
        var second = entities[j];
        if (first.Id == second.Id || !CanPickTarget(first, DrawingCommand.Fillet) ||
            !CanPickTarget(second, DrawingCommand.Fillet)) return null;
        error = "Choose two non-parallel lines.";
        if (LineFillet.FromLines(first, second) is not { } corner) return null;
        error = "";
        return corner;
    }

    private CommandResult PickFilletLines(Guid[] eligible, bool toggle, bool replace)
    {
        var next = replace ? new HashSet<Guid>() : new HashSet<Guid>(Selection);
        if (toggle) next.SymmetricExceptWith(eligible);
        else next.UnionWith(eligible);
        if (next.Count > 2) return CommandResult.Failure(FilletLinesPrompt);
        if (next.Count == 2 && FilletLines(next, out var error) is null) return CommandResult.Failure(error);
        SetSelection(next);
        IsSelectingTargets = next.Count < 2;
        return new(true, !IsSelectingTargets, IsSelectingTargets ? TargetPrompt : FilletPrompt, CommandEffect.Selection);
    }

    public FilletPreview? PreviewFillet(CadPoint point, out string error, double? radius = null)
    {
        radius ??= FilletRadius;
        error = FilletRadiusPrompt;
        if (Tool != DrawingCommand.Fillet || radius is not > 0 || !double.IsFinite(radius.Value)) return null;
        return FilletLines(Selection, out error)?.Plan(radius.Value, point, out error);
    }

    private CommandResult FilletArguments(string[] args)
    {
        if (args.Length != 2) return CommandResult.Failure("Use FILLET [firstLine secondLine] radius cornerPoint.");
        var radius = Expressions.Evaluate(args[0]);
        return CoordinateParser.TryResolve(Expressions.ResolveInput(args[1]), null, out var point, out var error)
            ? FilletAt(point, radius) : CommandResult.Failure(error);
    }

    private CommandResult FilletAt(CadPoint point, double? radius)
    {
        if (PreviewFillet(point, out var error, radius) is not { } plan) return CommandResult.Failure(error);
        var arc = Journal.Fillet(Drawing!, plan);
        ReturnToSelect();
        return CommandResult.Edited($"Filleted two lines with radius {CommandExpressions.Format(radius!.Value)}.", arc);
    }
}
