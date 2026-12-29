using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    public CommandResult SetDimensionStyle(DimensionStyle style)
    {
        if (Drawing is null) return Publish(CommandResult.Failure("Open a drawing first."));
        if (!style.IsValid) return Publish(CommandResult.Failure("Choose 0 to 6 decimal places and a label height of 1 to 25 mm."));
        if (Drawing.DimensionStyle == style) return new(true, true, "Dimension style unchanged.");
        Journal.ChangeStyle(Drawing, style);
        return Publish(new(true, true, "Updated dimension style", CommandEffect.Properties));
    }

    public CadPoint? DimensionEnd { get; private set; }
    private CadDimension? _previousSpan;
    public bool ContinuingDimension => _previousSpan.HasValue;
    public bool ChainDimensions
    {
        get;
        set
        {
            field = value;
            if (!value && ContinuingDimension) Cancel();
        }
    }

    private double? DimensionAxis => Tool switch
    {
        DrawingCommand.DimHorizontal => 0,
        DrawingCommand.DimVertical => -90,
        _ => null
    };

    private string DimensionError => Tool switch
    {
        DrawingCommand.DimHorizontal => "Choose points with different X coordinates.",
        DrawingCommand.DimVertical => "Choose points with different Y coordinates.",
        _ => "A dimension needs two distinct points."
    };

    public bool TryPendingDimension(CadPoint candidate, out CadDimension line)
    {
        line = default;
        if (DrawingCommands.IsAngularDimension(Tool))
            return _angleRays is { } rays && rays.TryPlace(candidate, null, out line, out _);
        if (DrawingCommands.IsRadialDimension(Tool))
            return TryPendingRadialDimension(candidate, out line, out _);
        // Project subsequent axis dimensions onto the first line. Aligned spans
        // can turn corners, so carry the signed normal offset instead.
        if (_previousSpan is { } previous && Anchor is { } shared)
            return DimensionGeometry.TryPlace(shared, candidate, DimensionAxis,
                DimensionAxis is null ? null : previous.End, previous.Offset, out line);
        return DrawingCommands.IsDimension(Tool) && Anchor is { } start &&
            DimensionGeometry.TryPlace(start, DimensionEnd ?? candidate, DimensionAxis,
                DimensionEnd is null ? null : candidate, 0, out line);
    }

    private CommandResult ProcessDimensionPoint(CadPoint point)
    {
        if (DimensionEnd is not null) return FinishDimension(point);
        if (!TryPendingDimension(point, out var line)) return CommandResult.Failure(DimensionError);
        if (ContinuingDimension) return AddSpan(Anchor!.Value, point, line);
        DimensionEnd = point;
        var label = DimensionGeometry.DisplayLabel(line, Drawing!.Units, Drawing.DimensionStyle, null, PendingMeasurementScale(point));
        return CommandResult.Pending($"{label} · Place the dimension line, type an offset or press Enter for zero offset.");
    }

    private CommandResult FinishDimension(CadPoint? pick, double offset = 0)
    {
        if (Anchor is not { } start || DimensionEnd is not { } end ||
            !DimensionGeometry.TryPlace(start, end, DimensionAxis, pick, offset, out var line))
            return CommandResult.Failure("Dimension placement out of range.");
        return AddSpan(start, end, line);
    }

    private CommandResult AddSpan(CadPoint start, CadPoint end, CadDimension line)
    {
        var result = AddEntity(EntityKind.Dimension, [start, end], line.Length, dimensionOffset: line.Offset);
        if (!result.Success || !ChainDimensions) return result;
        Anchor = end;
        _previousSpan = line;
        return result with { Message = "Created dimension · Pick next point or press Enter to finish" };
    }

    private CommandResult DimensionArguments(string[] args)
    {
        if (args.Length is not (2 or 3))
            return CommandResult.Failure("Use DIM, DIMALIGNED, DIMHORIZONTAL or DIMVERTICAL with two points and an optional placement point or offset.");
        foreach (var input in args)
        {
            var result = SubmitInput(input, default);
            if (!result.Success || result.Completed) return result;
        }
        return FinishDimension(null);
    }
}
