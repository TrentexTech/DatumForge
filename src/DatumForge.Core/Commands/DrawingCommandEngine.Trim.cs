using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private sealed record TrimCache(DrawingEntity Source, int Revision, int Count, HashSet<Guid> Visible,
        List<EntitySplitter.Cut> Boundaries);
    private TrimCache? _trimCache;

    public CadPoint? ProjectTrimPoint(CadPoint point, double tolerance) =>
        Tool == DrawingCommand.Trim && SelectedPath is { } source
            ? EntitySplitter.Locate(source, point, tolerance, DistanceTolerance)?.Point : null;

    // Reuse intersections while moving the cursor. A commit always checks the live drawing again.
    public TrimPreview? PreviewTrim(CadPoint point, out string error)
    {
        error = "Pick a point on the selected object.";
        if (Tool != DrawingCommand.Trim || Drawing is null || SelectedPath is not { } source ||
            EntitySplitter.Locate(source, point, DistanceTolerance, DistanceTolerance) is not { } pick) return null;
        if (PathProblem(source, DrawingCommand.Trim) is { } problem)
        {
            error = problem;
            return null;
        }
        var visible = Drawing.Layers.Where(l => l.IsVisible).Select(l => l.Id);
        if (_trimCache is not { } cache || cache.Source != source || cache.Revision != Drawing.GeometryRevision ||
            cache.Count != Drawing.Entities.Count || !cache.Visible.SetEquals(visible))
        {
            var layers = visible.ToHashSet();
            var cuts = EntityTrimmer.Boundaries(source, Drawing.Entities.Where(e => e.IsViewVisible && layers.Contains(e.LayerId)), DistanceTolerance);
            _trimCache = cache = new(source, Drawing.GeometryRevision, Drawing.Entities.Count, layers, cuts);
        }
        return EntityTrimmer.Plan(source, cache.Boundaries, pick, DistanceTolerance, out error);
    }

    private CommandResult TrimArguments(string[] args)
    {
        if (args.Length != 1 && (args.Length < 3 || !Is(args[1], "BY")))
            return CommandResult.Failure("Use TRIM point or TRIM point BY cutter [cutter ...].");
        if (!CoordinateParser.TryResolve(Expressions.ResolveInput(args[0]), null, out var point, out var error))
            return CommandResult.Failure(error);
        return TrimAt(point, args.Length == 1 ? null : args.Skip(2).Select(Expressions.Entity).Distinct().ToArray());
    }

    private CommandResult TrimAt(CadPoint point, DrawingEntity[]? specified = null)
    {
        var source = SelectedPath;
        if (PathProblem(source, DrawingCommand.Trim) is { } error) return CommandResult.Failure(error);
        if (source is null || EntitySplitter.Locate(source, point, DistanceTolerance, DistanceTolerance) is not { } pick)
            return CommandResult.Failure("Pick a point on the selected object.");

        if (ResolveBoundaries(source, specified) is not { } cutters)
            return CommandResult.Failure("Use other visible lines, polylines, splines, Bézier curves, arcs, circles, ellipses or rectangles as cutters.");
        var boundaries = EntityTrimmer.Boundaries(source, cutters, DistanceTolerance);
        var plan = EntityTrimmer.Plan(source, boundaries, pick, DistanceTolerance, out var problem);
        if (plan is null) return CommandResult.Failure(problem);

        var kind = source.Kind;
        Journal.ReplacePath(Drawing!, "Trim", source, plan.First, plan.Second);
        ReturnToSelect();
        return CommandResult.Edited(kind == EntityKind.Ellipse ? "Trimmed ellipse to an elliptical arc." : $"Trimmed {kind}.");
    }

    private IEnumerable<DrawingEntity>? ResolveBoundaries(DrawingEntity source, DrawingEntity[]? specified)
    {
        var visible = Drawing!.Layers.Where(l => l.IsVisible).Select(l => l.Id).ToHashSet();
        if (specified is null) return Drawing.Entities.Where(e => e.IsViewVisible && visible.Contains(e.LayerId));
        return specified.All(e => e.IsViewVisible && e != source && visible.Contains(e.LayerId) && EntityTrimmer.CanBound(e.Kind) &&
            EntityInspection.Problem(e) is null) ? specified : null;
    }
}
