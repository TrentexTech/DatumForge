using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    // Pointer tracking and preview resolve the same object many times per frame.
    private int _pathIndex = -1;
    private DrawingEntity? SelectedPath
    {
        get
        {
            if (Drawing is null || Selection.Count != 1) return null;
            var entities = Drawing.Entities;
            if (_pathIndex < 0 || _pathIndex >= entities.Count || !Selection.Contains(entities[_pathIndex].Id))
                _pathIndex = entities.FindIndex(e => Selection.Contains(e.Id));
            return _pathIndex < 0 ? null : entities[_pathIndex];
        }
    }

    private string? PathProblem(DrawingEntity? source, DrawingCommand command)
    {
        if (source is null) return $"Select exactly one object to {command.ToString().ToLowerInvariant()}.";
        if (command == DrawingCommand.Extend &&
            (source.Kind is not (EntityKind.Line or EntityKind.Polyline or EntityKind.Arc or EntityKind.EllipticalArc) ||
             EntitySplitter.Closed(source)))
            return "Extend needs a line, arc or open polyline.";
        if (source.Kind == EntityKind.Bezier && command == DrawingCommand.Offset)
            return "Offset is unavailable for Bézier curves.";
        if (!EntityTrimmer.Supports(source.Kind))
            return command == DrawingCommand.Offset
                ? "Offset supports lines, polylines, arcs, circles, ellipses and rectangles."
                : $"{command} supports lines, polylines, arcs, circles, ellipses, rectangles and Bézier curves.";
        if (!source.IsViewVisible || Drawing!.Layers.Find(l => l.Id == source.LayerId) is not { IsVisible: true, IsLocked: false })
            return "Choose an object on a visible, unlocked layer.";
        return EntityInspection.Problem(source);
    }

    public bool EditingEllipse => SelectedPath?.Kind is EntityKind.Ellipse or EntityKind.EllipticalArc;
    public string SplitPrompt => (Anchor is not null ? "Pick second split point" :
        SelectedPath is { } source && EntitySplitter.Closed(source) ? "Pick first split point" : "Pick split point") +
        (EditingEllipse ? " · Creates two elliptical arcs" : "");

    // Only pointer input has a screen-space pick aperture. Commands require points on the path.
    public CadPoint? ProjectSplitPoint(CadPoint point, double? tolerance = null) =>
        Tool == DrawingCommand.Split && SelectedPath is { } source
            ? EntitySplitter.Locate(source, point, tolerance ?? DistanceTolerance, DistanceTolerance)?.Point : null;

    public (DrawingEntity First, DrawingEntity Second)? PreviewSplit(CadPoint point) =>
        PreviewSplit(point, out _);

    // A valid first cut on a closed object has no pieces yet and no error.
    public (DrawingEntity First, DrawingEntity Second)? PreviewSplit(CadPoint point, out string? error) =>
        PlanSplit(point, out _, out error);

    private CommandResult SplitArguments(string[] args)
    {
        var closed = EntitySplitter.Closed(SelectedPath!);
        if (args.Length != (closed ? 2 : 1))
            return CommandResult.Failure(closed ? "Use SPLIT firstPoint secondPoint on a closed object." :
                "Use SPLIT point on an open object.");
        var result = SubmitInput(args[0], default);
        return result.Success && closed ? SubmitInput(args[1], default) : result;
    }

    private (DrawingEntity First, DrawingEntity Second)? PlanSplit(CadPoint point, out CadPoint? firstCut, out string? error)
    {
        firstCut = null;
        error = "Pick a point on the selected object.";
        if (Tool != DrawingCommand.Split) return null;
        var source = SelectedPath;
        if (PathProblem(source, DrawingCommand.Split) is { } problem)
        {
            error = problem;
            return null;
        }
        if (source is null || EntitySplitter.Locate(source, point, DistanceTolerance, DistanceTolerance) is not { } cut) return null;
        error = null;
        if (EntitySplitter.Closed(source) && Anchor is null)
        {
            firstCut = cut.Point;
            return null;
        }
        var pieces = EntitySplitter.Divide(source, cut, Anchor, DistanceTolerance);
        if (pieces is null) error = "Choose a distinct interior point that leaves two valid pieces.";
        return pieces;
    }

    private CommandResult SplitAt(CadPoint point)
    {
        var result = PlanSplit(point, out var firstCut, out var error);
        if (firstCut is { } start)
        {
            Anchor = start;
            return CommandResult.Pending($"First cut at {FormatPoint(start)}. Pick a second point on the object.");
        }
        if (result is not { } pieces) return CommandResult.Failure(error!);
        var source = SelectedPath!;
        var kind = source.Kind;
        Journal.ReplacePath(Drawing!, "Split", source, pieces.First, pieces.Second);
        ReturnToSelect();
        return CommandResult.Edited(kind == EntityKind.Ellipse ? "Split ellipse into two elliptical arcs." :
            $"Split {kind} into two pieces.");
    }
}
