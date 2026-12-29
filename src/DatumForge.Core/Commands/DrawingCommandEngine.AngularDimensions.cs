using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private AngularDimension? _angleRays;
    private DrawingEntity? _secondAngleLine;
    public DrawingEntity? FirstAngleLine { get; private set; }
    public CadPoint? FirstAnglePoint { get; private set; }
    public bool PlacingAngle => _angleRays.HasValue;
    public bool PickingAngleLine => Tool == DrawingCommand.DimAngular && FirstAnglePoint is null && !PlacingAngle;

    public string AngularPrompt => (PlacingAngle, PickingAngleLine) switch
    {
        (true, _) => "Place the arc, enter a radius or press Enter for automatic placement.",
        (_, true) => FirstAngleLine is null ? "Pick the first line or enter the first point." : "Pick the second line.",
        _ when FirstAnglePoint is null => "Pick a point on the first ray.",
        _ when Anchor == FirstAnglePoint => "Pick the vertex.",
        _ => "Pick a point on the second ray."
    };

    private CommandResult ActivateAngle()
    {
        if (PickingAngleLine && Drawing is not null && !NeedsEditableLayer && Selection.Count is 1 or 2)
        {
            var sources = Drawing.Entities.Where(e => Selection.Contains(e.Id)).ToList();
            if (sources.Count == Selection.Count && sources.All(CanDimensionLine))
            {
                BeginAngleLine(sources[0]);
                if (sources.Count == 2 && !BeginAngleLine(sources[1]).Success)
                    return new(true, true, "Selected lines are parallel. Pick a different second line.", CommandEffect.Tool);
            }
        }
        return new(true, true, AngularPrompt, CommandEffect.Tool);
    }

    private bool CanDimensionLine(DrawingEntity source) =>
        source.IsViewVisible && source.Kind == EntityKind.Line && Drawing!.Layers.Exists(layer => layer.Id == source.LayerId && layer.IsVisible)
        && EntityInspection.Problem(source) is null;

    public (DrawingEntity Source, CadPoint Point)? FindDimensionLine(CadPoint point, double tolerance,
        DrawingSpatialIndex? index = null) => PickingAngleLine
        ? FindDimensionSource(point, tolerance, index, line => line != FirstAngleLine && CanDimensionLine(line))
        : null;

    public CommandResult SubmitAngleLine(DrawingEntity? source) =>
        Publish(PickingAngleLine && source is not null && Drawing?.Entities.Contains(source) == true
            ? BeginAngleLine(source) : CommandResult.Failure(AngularPrompt));

    private string? AngleLineProblem(DrawingEntity source, out AngularDimension rays)
    {
        rays = default;
        if (!CanDimensionLine(source)) return "Choose a visible line.";
        if (FirstAngleLine is not { } first) return null;
        if (!CanDimensionLine(first)) return "The first line is no longer available. Cancel and choose again.";
        return source == first || !AngularDimension.TryFromLines(first, source, out rays)
            ? "Choose two distinct, non-parallel lines." : null;
    }

    private CommandResult BeginAngleLine(DrawingEntity source)
    {
        if (NeedsEditableLayer) return CommandResult.Failure(NoLayerMessage);
        if (AngleLineProblem(source, out var rays) is { } problem) return CommandResult.Failure(problem);
        if (FirstAngleLine is null)
        {
            FirstAngleLine = source;
            Anchor = source.Points[0];
        }
        else
        {
            if (!Drawing!.Entities.Contains(FirstAngleLine))
                return CommandResult.Failure("The first line is no longer available. Cancel and choose again.");
            _secondAngleLine = source;
            _angleRays = rays;
            Anchor = rays.Vertex;
        }
        return CommandResult.Pending(AngularPrompt);
    }

    private string? AnglePointProblem(CadPoint point, out AngularDimension rays)
    {
        rays = default;
        if (FirstAnglePoint is not { } first) return null;
        if (Anchor == first) return point == first ? "Choose a vertex distinct from the first point." : null;
        rays = new AngularDimension(first, Anchor!.Value, point);
        return rays.TryPlace(null, null, out _, out _) ? null : "Choose a point on a distinct second ray.";
    }

    private CommandResult ProcessAnglePoint(CadPoint point)
    {
        if (PlacingAngle) return FinishAngle(point);
        if (FirstAngleLine is not null) return CommandResult.Failure(AngularPrompt);
        if (AnglePointProblem(point, out var rays) is { } problem) return CommandResult.Failure(problem);
        if (FirstAnglePoint is not { } first)
            Anchor = FirstAnglePoint = point;
        else if (Anchor == first)
            Anchor = point;
        else
            _angleRays = rays;
        return CommandResult.Pending(AngularPrompt);
    }

    private CommandResult FinishAngle(CadPoint? pick, double? radius = null)
    {
        bool Missing(DrawingEntity line) => !Drawing!.Entities.Contains(line) || !CanDimensionLine(line);
        if (FirstAngleLine is { } first && (Missing(first) || Missing(_secondAngleLine!)))
            return CommandResult.Failure("A measured line is no longer available. Cancel and choose again.");
        if (_angleRays is not { } rays || !rays.TryPlace(pick, radius, out var dimension, out var placed))
            return CommandResult.Failure("Place the arc away from the vertex or enter a positive radius.");
        return AddEntity(EntityKind.Dimension, [placed.First, placed.Vertex, placed.Second],
            dimension.AngleArc!.Value.Radius, dimensionKind: DimensionKind.Angular);
    }

    private CommandResult AngularDimensionArguments(string[] args)
    {
        if (PlacingAngle && args.Length == 1) return SubmitInput(args[0], default);
        var lines = PickingAngleLine && args.Length > 0 && Expressions.IsEntity(args[0]);
        var count = lines ? (FirstAngleLine is null ? 2 : 1) : 3;
        if (args.Length < count || args.Length > count + 1)
            return CommandResult.Failure("Use DIMANGULAR line line [placement] or DIMANGULAR3P first vertex second [placement].");
        for (var i = 0; i < count; i++)
        {
            var result = lines ? BeginAngleLine(Expressions.Entity(args[i])) : SubmitInput(args[i], default);
            if (!result.Success) return result;
        }
        return args.Length > count ? SubmitInput(args[count], default) : FinishAngle(null);
    }
}
