using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private DrawingEntity? _dimensionCurve;

    private DimensionKind RadialKind => Tool == DrawingCommand.DimDiameter ? DimensionKind.Diameter : DimensionKind.Radius;

    public string RadialPrompt => _dimensionCurve is not null ? "Place the label or press Enter for automatic placement."
        : Tool == DrawingCommand.DimDiameter ? "Pick a visible circle." : "Pick a visible circle or arc.";

    private bool CanDimensionCurve(DrawingEntity source) =>
        (source.Kind == EntityKind.Circle || source.Kind == EntityKind.Arc && Tool == DrawingCommand.DimRadius) &&
        source.IsViewVisible && Drawing!.Layers.Exists(layer => layer.Id == source.LayerId && layer.IsVisible) &&
        EntityInspection.Problem(source) is null;

    // Filter before hit testing so a line or an existing annotation over a curve cannot hide it.
    public (DrawingEntity Source, CadPoint Point)? FindDimensionCurve(CadPoint point, double tolerance,
        DrawingSpatialIndex? index = null)
    {
        if (Drawing is null || !DrawingCommands.IsRadialDimension(Tool) || _dimensionCurve is not null) return null;
        return FindDimensionSource(point, tolerance, index, CanDimensionCurve);
    }

    private (DrawingEntity Source, CadPoint Point)? FindDimensionSource(CadPoint point, double tolerance,
        DrawingSpatialIndex? index, Func<DrawingEntity, bool> accepts)
    {
        if (Drawing is null) return null;
        var candidates = index?.Query(Drawing, CadSelectionBounds.Around(point, tolerance)) ?? Drawing.Entities;
        (DrawingEntity, CadPoint)? best = null;
        for (var i = candidates.Count - 1; i >= 0; i--)
        {
            var entity = candidates[i];
            if (!accepts(entity) || ObjectSnapper.NearestPoint(entity, point) is not { } nearest) continue;
            var gap = EntityInspection.Distance(point, nearest);
            if (!double.IsFinite(gap) || gap > tolerance || best.HasValue && gap == tolerance) continue;
            best = (entity, nearest);
            tolerance = gap;
            if (gap == 0) break;
        }
        return best;
    }

    public CommandResult SubmitDimensionCurve(DrawingEntity source)
    {
        if (Drawing is null || !DrawingCommands.IsRadialDimension(Tool) || _dimensionCurve is not null ||
            !Drawing.Entities.Contains(source)) return Publish(CommandResult.Failure("Choose a curve in the active drawing."));
        return Publish(BeginRadialDimension(source));
    }

    private CommandResult BeginRadialDimension(DrawingEntity source)
    {
        if (NeedsEditableLayer) return CommandResult.Failure(NoLayerMessage);
        if (!CanDimensionCurve(source) || !ObjectSnapper.TryGetCurve(source, out var curve))
            return CommandResult.Failure(Tool == DrawingCommand.DimDiameter
                ? "Diameter needs a visible circle." : "Radius needs a visible circle or arc.");
        _dimensionCurve = source;
        Anchor = curve.Center;
        return CommandResult.Pending(RadialPrompt);
    }

    public bool TryPendingRadialDimension(CadPoint? candidate, out CadDimension line, out CadPoint label) =>
        TryPlaceRadialDimension(candidate, out line, out label, out _);

    private bool TryPlaceRadialDimension(CadPoint? candidate, out CadDimension line, out CadPoint label, out CadArc curve)
    {
        line = default;
        label = default;
        curve = default;
        if (_dimensionCurve is not { } source || !CanDimensionCurve(source) ||
            !ObjectSnapper.TryGetCurve(source, out curve)) return false;
        var center = curve.Center;
        if (candidate is { } pick)
        {
            label = pick;
            // Keep the leader radial even if the pointer crosses the end of a partial arc.
            if (source.Kind == EntityKind.Arc && !curve.ContainsAngle(Math.Atan2(pick.Y - center.Y, pick.X - center.X)))
            {
                var rim = ArcGeometry.NearestPoint(curve, pick);
                var scale = EntityInspection.Distance(center, pick) / curve.Radius;
                label = new(center.X + (rim.X - center.X) * scale, center.Y + (rim.Y - center.Y) * scale);
            }
        }
        else
        {
            var angle = source.Kind == EntityKind.Circle ? Math.PI / 4 : curve.StartAngle + curve.SweepAngle / 2;
            label = new(center.X + curve.Radius * 1.4 * Math.Cos(angle), center.Y + curve.Radius * 1.4 * Math.Sin(angle));
        }
        return DimensionGeometry.TryRadial(center, label, curve.Radius, RadialKind, out line);
    }

    private CommandResult FinishRadialDimension(CadPoint? candidate)
    {
        if (_dimensionCurve is not { } source || !Drawing!.Entities.Contains(source) || !CanDimensionCurve(source))
            return CommandResult.Failure("The measured object is no longer available. Cancel and choose another curve.");
        if (!TryPlaceRadialDimension(candidate, out _, out var label, out var curve))
            return CommandResult.Failure("Place the label away from the center and within drawing range.");
        return AddEntity(EntityKind.Dimension, [curve.Center, label], curve.Radius, dimensionKind: RadialKind);
    }

    private CommandResult RadialDimensionArguments(string[] args)
    {
        if (args.Length == 1 && _dimensionCurve is not null && !Expressions.IsEntity(args[0]))
            return SubmitInput(args[0], default);
        if (args.Length is not (1 or 2))
            return CommandResult.Failure("Use DIMRADIUS circle-or-arc [placement] or DIMDIAMETER circle [placement].");
        var result = BeginRadialDimension(Expressions.Entity(args[0]));
        if (!result.Success) return result;
        return args.Length == 1 ? FinishRadialDimension(null) : SubmitInput(args[1], default);
    }
}
