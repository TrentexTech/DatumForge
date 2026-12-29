using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    public ArrayPattern Pattern { get; private set; } = new(ArrayMode.Linear, 4);

    public void ConfigureArray(ArrayPattern pattern)
    {
        if (Tool == DrawingCommand.Array && Pattern.Mode != pattern.Mode) Cancel();
        Pattern = pattern;
    }

    public string ArrayPrompt => Pattern.Problem(Selection.Count) ?? (Pattern.Mode switch
    {
        ArrayMode.Circular => "Pick the center of rotation",
        _ when Anchor is null => "Pick the array base point",
        ArrayMode.Rectangular => "Pick the opposite corner of one grid cell or enter @dx,dy",
        _ => "Pick the next item or enter @dx,dy"
    });

    private string? ArraySelectionProblem()
    {
        if (Drawing is null || Selection.Count == 0) return "Select one or more objects to array.";
        var valid = Drawing.Entities.Count(e => Selection.Contains(e.Id) && CanPickTarget(e, DrawingCommand.Array));
        return valid == Selection.Count ? null : "Choose valid objects on visible, unlocked layers.";
    }

    private CadPoint ArrayPlacement(CadPoint point) => Anchor is { } origin
        ? new(point.X - origin.X, point.Y - origin.Y) : point;

    public IReadOnlyList<DrawingEntity>? PreviewArray(CadPoint point, out string? error)
    {
        error = null;
        if (Tool != DrawingCommand.Array || IsSelectingTargets) return null;
        error = Pattern.Problem(Selection.Count);
        if (error is not null) return [];
        if (Anchor is null && Pattern.Mode != ArrayMode.Circular) return null;
        return Pattern.Copies(_transformSources, ArrayPlacement(point), out error);
    }

    private CommandResult ArrayPoint(CadPoint point)
    {
        if (Pattern.Problem(Selection.Count) is { } problem) return CommandResult.Failure(problem);
        if (Pattern.Mode != ArrayMode.Circular && Anchor is null)
        {
            Anchor = point;
            return CommandResult.Pending(ArrayPrompt);
        }
        return ApplyArray(Pattern, ArrayPlacement(point));
    }

    private CommandResult ApplyArray(ArrayPattern pattern, CadPoint placement)
    {
        if (ArraySelectionProblem() is { } problem) return CommandResult.Failure(problem);
        var sources = Drawing!.Entities.Where(e => Selection.Contains(e.Id)).ToArray();
        var copies = pattern.Copies(sources, placement, out var error);
        if (error is not null) return CommandResult.Failure(error);
        var count = Journal.AppendCopies(Drawing, $"{pattern.Mode} array", copies, sources.Length);
        ReturnToSelect();
        return CommandResult.Edited($"{pattern.Mode} array added {count} {(count == 1 ? "object" : "objects")}.");
    }

    private CommandResult ArrayArguments(string[] args)
    {
        const string usage = "Use ARRAY LINEAR count @dx,dy, ARRAY RECTANGULAR columns rows dx dy or ARRAY CIRCULAR count center [sweep].";
        if (args.Length < 3) return CommandResult.Failure(usage);
        int Count(string text)
        {
            var value = Expressions.Evaluate(text);
            return value is >= 1 and <= int.MaxValue && double.IsInteger(value) ? (int)value : 0;
        }

        if (Is(args[0], "CIRCULAR") && args.Length is 3 or 4)
        {
            if (!CoordinateParser.TryResolve(Expressions.ResolveInput(args[2]), null, out var center, out var error))
                return CommandResult.Failure(error);
            var sweep = args.Length == 4 ? Expressions.Evaluate(args[3].TrimEnd('°')) : 360;
            return ApplyArray(new(ArrayMode.Circular, Count(args[1]), SweepDegrees: sweep), center);
        }

        var grid = Is(args[0], "RECTANGULAR") || Is(args[0], "RECT");
        var firstStep = grid ? 3 : 2;
        if ((!grid && !Is(args[0], "LINEAR")) || args.Length - firstStep is not (1 or 2))
            return CommandResult.Failure(usage);
        var pattern = grid ? new ArrayPattern(ArrayMode.Rectangular, Count(args[1]), Count(args[2]))
            : new ArrayPattern(ArrayMode.Linear, Count(args[1]));
        CadPoint step;
        if (args.Length == firstStep + 2)
            step = new(Expressions.Evaluate(args[firstStep]), Expressions.Evaluate(args[firstStep + 1]));
        else if (!CoordinateParser.TryResolve(Expressions.ResolveInput(args[firstStep]), new CadPoint(), out step, out var error))
            return CommandResult.Failure(error);
        return ApplyArray(pattern, step);
    }
}
