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
            (source.Kind is not (EntityKind.Line or EntityKind.Polyline or EntityKind.Arc) ||
             source.Points.Count > 1 && source.Points[0] == source.Points[^1]))
            return "Extend needs a line, arc or open polyline.";
        if (!EntityTrimmer.Supports(source.Kind))
            return $"{command} supports lines, polylines, arcs, circles and rectangles.";
        if (Drawing!.Layers.Find(l => l.Id == source.LayerId) is not { IsVisible: true, IsLocked: false })
            return "Choose an object on a visible, unlocked layer.";
        return EntityInspection.Problem(source);
    }

    public string SplitPrompt => Anchor is not null ? "Pick second split point" :
        SelectedPath is { } source && EntitySplitter.Closed(source) ? "Pick first split point" : "Pick split point";

    // Only pointer input has a screen-space pick aperture. Commands require points on the path.
    public CadPoint? ProjectSplitPoint(CadPoint point, double tolerance = EntitySplitter.Tolerance) =>
        Tool == DrawingCommand.Split && SelectedPath is { } source
            ? EntitySplitter.Locate(source, point, tolerance)?.Point : null;

    public (DrawingEntity First, DrawingEntity Second)? PreviewSplit(CadPoint point) =>
        Tool == DrawingCommand.Split && SelectedPath is { } source &&
        EntitySplitter.Locate(source, point, EntitySplitter.Tolerance) is { } cut
            ? EntitySplitter.Divide(source, cut, Anchor) : null;

    private CommandResult SplitArguments(string[] args)
    {
        var closed = EntitySplitter.Closed(SelectedPath!);
        if (args.Length != (closed ? 2 : 1))
            return CommandResult.Failure(closed ? "Use SPLIT firstPoint secondPoint on a closed object." :
                "Use SPLIT point on an open object.");
        var result = SubmitInput(args[0], default);
        return result.Success && closed ? SubmitInput(args[1], default) : result;
    }

    private CommandResult SplitAt(CadPoint point)
    {
        var source = SelectedPath;
        if (PathProblem(source, DrawingCommand.Split) is { } error) return CommandResult.Failure(error);
        if (source is null || EntitySplitter.Locate(source, point, EntitySplitter.Tolerance) is not { } cut)
            return CommandResult.Failure("Pick a point on the selected object.");
        if (EntitySplitter.Closed(source) && Anchor is null)
        {
            Anchor = cut.Point;
            return CommandResult.Pending($"First cut at {FormatPoint(cut.Point)}. Pick a second point on the object.");
        }

        if (EntitySplitter.Divide(source, cut, Anchor) is not { } pieces)
            return CommandResult.Failure("Choose a distinct interior point that leaves two valid pieces.");
        var kind = source.Kind;
        Journal.ReplacePath(Drawing!, "Split", source, pieces.First, pieces.Second);
        ReturnToSelect();
        return CommandResult.Edited($"Split {kind} into two pieces.");
    }
}
