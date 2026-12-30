using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private const string OffsetDistancePrompt = "Enter a positive offset distance.";
    public double? OffsetDistance { get; private set; }
    public string OffsetPrompt => OffsetDistance is { } distance
        ? $"Offset {CommandExpressions.Format(distance)} · Pick the side for the copy."
        : OffsetDistancePrompt;

    private sealed record OffsetCache(DrawingEntity Source, int Revision, double Distance, DrawingEntity? Copy, string Error);
    private OffsetCache? _offsetCache;

    public DrawingEntity? PreviewOffset(CadPoint point, out string error, double? distance = null) =>
        PlanOffset(point, distance ?? OffsetDistance, true, out error);

    private DrawingEntity? PlanOffset(CadPoint point, double? distance, bool preview, out string error)
    {
        error = OffsetDistancePrompt;
        if (Tool != DrawingCommand.Offset || distance is not > 0 || !double.IsFinite(distance.Value)) return null;
        var source = SelectedPath;
        if (PathProblem(source, DrawingCommand.Offset) is { } problem)
        {
            error = problem;
            return null;
        }
        error = "Pick a point clearly to one side of the object.";
        if (!IsFinite(point)) return null;
        var offset = new EntityOffset(DistanceTolerance);
        var side = offset.Side(source!, point);
        if (side == 0) return null;
        var signed = distance.Value * side;
        // Only the side changes as the pointer moves. Always recompute on commit.
        if (preview && _offsetCache is { } cache && cache.Source == source &&
            cache.Revision == Drawing!.GeometryRevision && cache.Distance == signed)
        {
            error = cache.Error;
            return cache.Copy;
        }
        var copy = offset.Create(source!, signed, out error);
        if (copy != null) copy.View = source!.View;
        if (preview) _offsetCache = new(source!, Drawing!.GeometryRevision, signed, copy, error);
        return copy;
    }

    private CommandResult OffsetArguments(string[] args)
    {
        if (args.Length != 2) return CommandResult.Failure("Use OFFSET distance sidePoint.");
        var distance = Expressions.Evaluate(args[0]);
        return CoordinateParser.TryResolve(Expressions.ResolveInput(args[1]), null, out var point, out var error)
            ? OffsetAt(point, distance) : CommandResult.Failure(error);
    }

    private CommandResult OffsetAt(CadPoint point, double? distance)
    {
        var copy = PlanOffset(point, distance, false, out var error);
        if (copy is null) return CommandResult.Failure(error);
        Drawing!.Entities.Add(copy);
        Journal.RecordEntityAdded(Drawing, copy, "Offset");
        ReturnToSelect();
        return CommandResult.Edited($"Offset {copy.Kind} by {CommandExpressions.Format(distance!.Value)}.", copy);
    }
}
