using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private sealed record ExtendCache(DrawingEntity Source, bool AtStart, int Revision, int Count,
        HashSet<Guid> Visible, ExtendPreview? Preview, string Error);
    private ExtendCache? _extendCache;

    public CadPoint? ProjectExtendPoint(CadPoint point, double tolerance)
    {
        if (Tool != DrawingCommand.Extend || SelectedPath is not { } source ||
            ObjectSnapper.NearestPoint(source, point) is not { } pick) return null;
        return EntityInspection.Distance(point, pick) <= tolerance ? pick : null;
    }

    public ExtendPreview? PreviewExtend(CadPoint point, out string error)
    {
        error = "Pick near the end to extend.";
        if (Tool != DrawingCommand.Extend || Drawing is null || SelectedPath is not { } source) return null;
        if (PathProblem(source, DrawingCommand.Extend) is { } problem)
        {
            error = problem;
            return null;
        }
        if (EntityExtender.PickStart(source, point, DistanceTolerance) is not { } atStart) return null;

        // Moving along the same half of the path doesn't change the first boundary ahead.
        var visible = Drawing.Layers.Where(l => l.IsVisible).Select(l => l.Id);
        if (_extendCache is not { } cache || cache.Source != source || cache.AtStart != atStart ||
            cache.Revision != Drawing.GeometryRevision || cache.Count != Drawing.Entities.Count || !cache.Visible.SetEquals(visible))
        {
            var layers = visible.ToHashSet();
            var preview = EntityExtender.Plan(source, atStart, Drawing.Entities.Where(e => e.IsViewVisible && layers.Contains(e.LayerId)),
                DistanceTolerance, out _, out error);
            _extendCache = cache = new(source, atStart, Drawing.GeometryRevision, Drawing.Entities.Count, layers, preview, error);
        }
        error = cache.Error;
        return cache.Preview;
    }

    private static bool? ParseExtendEnd(string? input) => input?.Trim().ToUpperInvariant() switch
    {
        "START" => true,
        "END" => false,
        _ => null
    };

    private CommandResult ExtendArguments(string[] args)
    {
        if (args.Length != 1 && (args.Length < 3 || !(Is(args[1], "TO") || Is(args[1], "BY"))))
            return CommandResult.Failure("Use EXTEND point|START|END [TO boundary ...].");
        var specified = args.Length == 1 ? null : args.Skip(2).Select(Expressions.Entity).Distinct().ToArray();
        if (ParseExtendEnd(args[0]) is { } atStart) return ExtendAt(null, atStart, specified);
        if (!CoordinateParser.TryResolve(Expressions.ResolveInput(args[0]), null, out var point, out var error))
            return CommandResult.Failure(error);
        return ExtendAt(point, specified: specified);
    }

    private CommandResult ExtendAt(CadPoint? point, bool? atStart = null, DrawingEntity[]? specified = null)
    {
        var source = SelectedPath;
        if (PathProblem(source, DrawingCommand.Extend) is { } error) return CommandResult.Failure(error);
        if (source is null) return CommandResult.Failure("Select one object to extend.");
        if (point is { } pick) atStart = EntityExtender.PickStart(source, pick, DistanceTolerance);
        if (atStart is null) return CommandResult.Failure("Pick a point on the selected object, or enter START or END.");
        if (ResolveBoundaries(source, specified) is not { } boundaries)
            return CommandResult.Failure("Use other visible lines, polylines, splines, Bézier curves, arcs, circles, ellipses or rectangles as boundaries.");

        // Resolve against live geometry even if a preview was displayed earlier.
        var plan = EntityExtender.Plan(source, atStart.Value, boundaries, DistanceTolerance, out var extended, out var problem);
        if (plan is null || extended is null) return CommandResult.Failure(problem);
        Journal.ReplacePath(Drawing!, "Extend", source, extended, null);
        ReturnToSelect();
        return CommandResult.Edited($"Extended {source.Kind} to {FormatPoint(plan.To)}.");
    }
}
