using System.Globalization;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

/// <param name="Pointer">Raw world point for quadrant and angle-only input.</param>
/// <param name="Aim">Optional snapped direction or free-axis target supplied by an interactive host.</param>
public readonly record struct MeasurementContext(CadPoint? Pointer, CadPoint? Aim = null);
public readonly record struct MeasurementTarget(CadPoint Point, double? Distance = null, string? AngleText = null)
{
    // Keep typed degrees or scale independent of the quantized world-space preview point.
    public double? TransformValue { get; init; }
}

public sealed partial class DrawingCommandEngine
{
    public const string RectangleCharacters = "0123456789.+-eExX×";
    public const string DirectionCharacters = "0123456789.+-eE<°";

    public bool CanMeasure => PlacingAngle || Anchor is not null && !PickingPivotReference &&
        (IsPlacingGear || UsesPickedPivot || Tool is DrawingCommand.Circle or DrawingCommand.Ellipse or DrawingCommand.EllipticalArc or DrawingCommand.Polygon or DrawingCommand.Rectangle
        or DrawingCommand.Line or DrawingCommand.Centerline or DrawingCommand.CenterMark or DrawingCommand.Polyline or DrawingCommand.Spline or DrawingCommand.Bezier or DrawingCommand.Mirror or DrawingCommand.Dimension
        or DrawingCommand.DimHorizontal or DrawingCommand.DimVertical
        or DrawingCommand.Move or DrawingCommand.Copy or DrawingCommand.Array or DrawingCommand.Stretch or DrawingCommand.Rotate);

    public static bool IsMeasurementText(string? text, bool rectangle)
    {
        var value = text.AsSpan().Trim();
        var characters = rectangle ? RectangleCharacters : DirectionCharacters;
        return !value.IsEmpty && value[0] is not ('e' or 'E') && value.IndexOfAnyExcept(characters) < 0;
    }

    public static bool TryNumber(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    public MeasurementTarget? ResolveMeasurement(string input, MeasurementContext context, out string? error, bool preview = false)
    {
        if (!CanMeasure)
        {
            error = "Choose a reference point before entering a measurement.";
            return null;
        }
        if (IsPlacingGear)
        {
            if (NeedsEditableLayer)
            {
                error = NoLayerMessage;
                return null;
            }
            var angle = input.Trim().TrimEnd('°');
            if (!TryNumber(angle, out var degrees))
            {
                error = "Enter the rotation angle in degrees";
                return null;
            }
            error = null;
            return new(PreviewGear(null, degrees)!.Value.FirstTooth, AngleText: angle) { TransformValue = degrees };
        }
        if (Tool == DrawingCommand.Rectangle) return ResolveRectangle(input, context, out error, preview);
        if (ArcEllipse is { } oval)
        {
            error = EllipseStart.HasValue ? "Enter a nonzero sweep between -360° and 360°" : "Enter a start angle in degrees";
            if (!TryNumber(input.TrimEnd('°'), out var degrees) ||
                EllipseStart.HasValue && (degrees == 0 || Math.Abs(degrees) >= 360)) return null;
            error = null;
            return new(oval.PointAt((EllipseStart ?? 0) + degrees % 360 * Math.PI / 180), degrees);
        }
        if (Tool is DrawingCommand.Ellipse or DrawingCommand.EllipticalArc && Anchor is { } center && EllipseAxis is { } axis)
        {
            error = "Enter a positive second radius";
            if (!TryNumber(input, out var second) || second <= 0) return null;
            var extent = PerpendicularExtent(center, axis, context.Pointer ?? center, out var normal);
            var signed = extent < 0 ? -second : second;
            var tip = new CadPoint(center.X + signed * normal.X, center.Y + signed * normal.Y);
            return TypedEndpoint(center, tip, second, out error);
        }
        if (Tool is DrawingCommand.Ellipse or DrawingCommand.EllipticalArc or DrawingCommand.Polygon && Anchor is { } origin && TryNumber(input, out _))
            return ResolveDistance(origin, input, context.Aim ?? context.Pointer, out error, allowDefaultDirection: true);
        if (Tool == DrawingCommand.Scale && Pivot is { } pivot && Anchor is { } reference)
        {
            error = "Enter a positive scale factor";
            if (!TryNumber(input, out var factor) || factor <= 0) return null;
            var scaled = EntityGeometry.ScalePoint(pivot, reference, factor);
            if (!IsFinite(scaled) || EntityGeometry.Distance(scaled, pivot) < 1e-9)
            {
                error = "Scale factor out of range";
                return null;
            }
            if (!preview && factor == 1)
            {
                error = "Choose a factor other than 1";
                return null;
            }
            error = null;
            return new(scaled) { TransformValue = factor };
        }
        if (_angleRays is { } rays)
        {
            error = "Enter a positive radius";
            if (!TryNumber(input, out var radius) ||
                !rays.TryPlace(context.Pointer, radius, out var angular, out _)) return null;
            error = null;
            return new(angular.Midpoint, radius);
        }
        if (DimensionEnd is { } end)
        {
            error = "Enter a signed offset";
            if (!TryNumber(input, out var offset) ||
                !DimensionGeometry.TryPlace(Anchor!.Value, end, DimensionAxis, null, offset, out var line)) return null;
            error = null;
            return new(line.Midpoint, offset);
        }
        return ResolveDirection(Anchor!.Value, Tool == DrawingCommand.Circle, input, context, out error, preview);
    }

    public MeasurementTarget? ResolveGripMeasurement(GripEdit edit, string input, MeasurementContext context,
        out string? error, bool preview = false) =>
        ResolveDirection(edit.Reference, edit.IsRadius, input, context, out error, preview);

    private MeasurementTarget? ResolveDirection(CadPoint anchor, bool radiusOnly, string input,
        MeasurementContext context, out string? error, bool preview)
    {
        var pointer = context.Pointer;
        input = input.Trim();
        var separator = input.IndexOf('<');
        if (separator < 0 && !input.EndsWith('°') && Tool != DrawingCommand.Rotate)
            return ResolveDistance(anchor, input, context.Aim ?? pointer, out error, allowDefaultDirection: radiusOnly);

        if (radiusOnly || Tool == DrawingCommand.Rotate && separator > 0)
        {
            error = radiusOnly ? "Enter a radius" : "Enter only the rotation angle";
            return null;
        }

        var angle = input[(separator + 1)..];
        if (angle.EndsWith('°')) angle = angle[..^1];
        if (!TryNumber(angle, out var degrees))
        {
            error = "Enter an angle in degrees";
            // While editing the angle, keep aiming with the fixed length.
            // Submission still requires a complete angle.
            if (preview && separator > 0)
                return ResolveDistance(anchor, input[..separator], context.Aim ?? pointer, out _, allowDefaultDirection: true);
            return null;
        }

        var (sin, cos) = double.SinCosPi((degrees % 360) / 180);
        if (Tool == DrawingCommand.Rotate)
            return ResolveRotation(anchor, sin, cos, degrees, angle, out error);

        // A typed angle fixes the direction. With no length, measure directly
        // to the pointer so that snapping cannot pull the endpoint off the ray.
        double distance = 0;
        var invalidLength = separator > 0 && (!TryNumber(input[..separator], out distance) || distance <= 0);
        if (invalidLength && !preview)
        {
            error = "Enter a positive distance";
            return null;
        }
        if (separator <= 0 || invalidLength)
        {
            // Keep the chosen direction during partial edits such as ".<30".
            distance = pointer is { } p ? double.Hypot(p.X - anchor.X, p.Y - anchor.Y) : 0;
            if (distance == 0)
            {
                error = invalidLength ? "Enter a positive distance" : "Move the pointer or type a length";
                return null;
            }
        }
        var endpoint = new CadPoint(anchor.X + distance * cos, anchor.Y + distance * sin);
        var target = TypedEndpoint(anchor, endpoint, distance, out error, angle: angle);
        if (invalidLength) error = "Enter a positive distance";
        return target;
    }

    private static MeasurementTarget? ResolveDistance(CadPoint anchor, string input, CadPoint? pointer, out string? error,
        bool allowDefaultDirection)
    {
        if (!TryNumber(input, out var value) || value <= 0)
        {
            error = "Enter a positive number";
            return null;
        }

        // Aim along the pointer or a tracked direction, then apply the exact
        // length once. Grid rounding would change the angle or the distance.
        var aim = pointer ?? anchor;
        var dx = aim.X - anchor.X;
        var dy = aim.Y - anchor.Y;
        var length = double.Hypot(dx, dy);
        if (length == 0)
        {
            if (!allowDefaultDirection)
            {
                error = "Point away from the start or press Tab for angle";
                return null;
            }
            // Use +X for a circle grip or a pending angle with no pointer direction.
            dx = 1;
            length = 1;
        }

        var point = new CadPoint(anchor.X + dx / length * value, anchor.Y + dy / length * value);
        return TypedEndpoint(anchor, point, value, out error);
    }

    private static MeasurementTarget? TypedEndpoint(CadPoint anchor, CadPoint point, double value, out string? error,
        string? angle = null)
    {
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y) || point == anchor ||
            !double.IsFinite(value * value))
        {
            error = "Distance out of range";
            return null;
        }

        error = null;
        return new MeasurementTarget(point, value, angle);
    }

    private MeasurementTarget? ResolveRotation(CadPoint reference, double sin, double cos, double degrees, string angle, out string? error)
    {
        if (Pivot is not { } center || double.Hypot(reference.X - center.X, reference.Y - center.Y) < 1e-9)
        {
            error = "Choose a reference away from the pivot";
            return null;
        }

        var point = EntityGeometry.RotatePoint(reference, center, sin, cos);
        if (!IsFinite(point) || degrees % 360 == 0)
        {
            error = "Enter a nonzero rotation";
            return null;
        }

        error = null;
        return new MeasurementTarget(point, AngleText: angle) { TransformValue = degrees };
    }

    private MeasurementTarget? ResolveRectangle(string input, MeasurementContext context, out string? error, bool preview)
    {
        var anchor = Anchor!.Value;
        input = input.Trim();
        var separator = input.AsSpan().IndexOfAny('x', 'X', '×');
        var (width, height) = separator < 0 ? (input, "") : (input[..separator], input[(separator + 1)..]);
        var raw = context.Pointer;

        static double? Endpoint(string field, double origin, double? mouse)
        {
            if (!TryNumber(field, out var size) || size <= 0 || !double.IsFinite(size * size)) return null;
            var end = mouse < origin ? origin - size : origin + size;
            return double.IsFinite(end) && end != origin ? end : null;
        }

        var x = Endpoint(width, anchor.X, raw?.X);
        var y = Endpoint(height, anchor.Y, raw?.Y);
        // A fixed side replaces tracking. Keep grid and object snaps on a free axis.
        var free = context.Aim ?? raw ?? anchor;
        var corner = new CadPoint(x ?? free.X, y ?? free.Y);
        error = width.Length > 0 && x is null ? "Enter a positive width"
            : height.Length > 0 && y is null ? "Enter a positive height"
            : null;

        // A partial edit keeps the other side fixed, but cannot create a flat rectangle.
        if (!preview)
        {
            if (corner.X == anchor.X) error ??= "Set the width";
            if (corner.Y == anchor.Y) error ??= "Set the height";
            if (error is not null) return null;
        }
        return new MeasurementTarget(corner);
    }
}
