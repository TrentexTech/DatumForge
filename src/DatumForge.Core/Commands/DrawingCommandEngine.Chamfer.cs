using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private const string ChamferDistancePrompt = "Enter a positive chamfer distance or a pair such as 5x3.";
    // A window or preselection has no pick order, so it uses drawing order.
    private Guid? _firstChamferLine;
    public ChamferDistances? ChamferSize { get; private set; }
    public string ChamferPrompt => ChamferSize is { } size
        ? $"Chamfer {CommandExpressions.Format(size.First)} × {CommandExpressions.Format(size.Second)} · " +
            (Selection.Count == 1 ? "Pick the vertex to bevel." : "Pick inside the corner to keep.")
        : ChamferDistancePrompt;

    public static ChamferDistances? ParseChamferDistances(string text)
    {
        var separator = text.AsSpan().IndexOfAny('x', 'X', '×');
        if (separator < 0) return TryNumber(text, out var both) && both > 0 ? new(both, both) : null;
        return TryNumber(text[..separator], out var first) && first > 0 &&
            TryNumber(text[(separator + 1)..], out var second) && second > 0 ? new(first, second) : null;
    }

    public ChamferPreview? PreviewChamfer(CadPoint point, out string error, ChamferDistances? distances = null)
    {
        distances ??= ChamferSize;
        error = ChamferDistancePrompt;
        if (Tool != DrawingCommand.Chamfer || distances is not { Valid: true } size) return null;
        return PreviewCorner(point, new(size, DistanceTolerance), out error) is { } plan
            ? new(plan.First, plan.Second, plan.Join) : null;
    }

    private CommandResult ChamferArguments(string[] args)
    {
        if (args.Length != 2)
            return CommandResult.Failure("Use CHAMFER [path | firstLine secondLine] distance[×distance] cornerPoint.");
        var size = ParseChamferDistances(Expressions.ResolveInput(args[0], true));
        if (size is null) return CommandResult.Failure(ChamferDistancePrompt);
        return CoordinateParser.TryResolve(Expressions.ResolveInput(args[1]), null, out var point, out var error)
            ? ChamferAt(point, size) : CommandResult.Failure(error);
    }

    private CommandResult ChamferAt(CadPoint point, ChamferDistances? size)
    {
        if (PreviewChamfer(point, out var error, size) is not { } plan) return CommandResult.Failure(error);
        DrawingEntity? bevel = null;
        if (plan.Second is null)
            Journal.ReplacePath(Drawing!, "Chamfer", SelectedPath!, plan.First, null);
        else
            bevel = Journal.ApplyCorner(Drawing!, "Chamfer", plan.First, plan.Second, plan.Bevel);
        ReturnToSelect();
        return CommandResult.Edited(bevel is null ? "Chamfered corner." : "Chamfered two lines.", bevel);
    }
}
