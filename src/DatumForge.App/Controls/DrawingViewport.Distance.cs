using System.Globalization;
using Avalonia;
using Avalonia.Input;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    // One edit buffer for typing on the canvas and editing in the command bar.
    public static readonly StyledProperty<string?> CommandTextProperty =
        AvaloniaProperty.Register<DrawingViewport, string?>(nameof(CommandText));

    public string? CommandText { get => GetValue(CommandTextProperty); set => SetValue(CommandTextProperty, value); }

    private string? _measurementError;

    private string? MeasurementLabel => _anchor is null ? null : ActiveTool switch
    {
        "Circle" => "Radius",
        "Rectangle" => _editingHeight ? "Height" : "Width",
        "Line" or "Polyline" or "Mirror" => "Length",
        "Dimension" or "Move" or "Copy" => "Distance",
        "Rotate" => "Rotation",
        _ => null
    };

    private bool CanEnterDirection => _anchor is not null && ActiveTool is "Line" or "Polyline" or "Dimension" or "Move" or "Copy" or "Mirror";

    // Keep incomplete entries (e.g. "50<-" or "1e") editable without
    // intercepting commands, Cartesian coordinates or @relative coordinates.
    private bool IsMeasurementText(string? text, string? tool = null)
    {
        var value = text.AsSpan().Trim();
        var characters = (tool ?? ActiveTool) == "Rectangle" ? RectangleCharacters : "0123456789.+-eE<°";
        return !value.IsEmpty && value[0] is not ('e' or 'E') && value.IndexOfAnyExcept(characters) < 0;
    }

    private bool EditingMeasurement => MeasurementLabel is not null && IsMeasurementText(CommandText);

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (e.Handled || MeasurementLabel is null || string.IsNullOrEmpty(e.Text) || _lastPanPosition is not null)
            return;

        // Decimal keys can produce a comma on localized keyboards. The command
        // bar still treats a comma as the separator in an X,Y coordinate pair.
        var input = e.Text.Replace(',', '.');
        if (ActiveTool == "Rectangle")
        {
            e.Handled = EditRectangleField(input);
            return;
        }

        var text = (EditingMeasurement ? CommandText : "") + input;
        if (!IsMeasurementText(text)) return;
        SetCurrentValue(CommandTextProperty, text);
        e.Handled = true;
    }

    private bool HandleMeasurementKey(KeyEventArgs e)
    {
        if (ActiveTool == "Rectangle" && _anchor is not null &&
            e.Key == Key.Tab && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift &&
            (EditingMeasurement || string.IsNullOrWhiteSpace(CommandText)))
        {
            SwitchRectangleField();
            return true;
        }

        if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.None && CanEnterDirection)
        {
            var length = CommandText?.Trim();
            if (!string.IsNullOrEmpty(length) && (!TryNumber(length, out var value) || value <= 0))
                return false;
            SetCurrentValue(CommandTextProperty, length + "<");
            return true;
        }

        if (!EditingMeasurement) return false;
        switch (e.Key)
        {
            case Key.Back:
                if (ActiveTool == "Rectangle") EditRectangleField("", backspace: true);
                else SetCurrentValue(CommandTextProperty, CommandText![..^1]);
                return true;
            case Key.Enter:
                SubmitCoordinate(CommandText);
                return true;
            default:
                return false;
        }
    }

    private void ClearMeasurement(string? previousTool = null)
    {
        if (_anchor is not null && IsMeasurementText(CommandText, previousTool)) SetCurrentValue(CommandTextProperty, string.Empty);
        _editingHeight = false;
        _replaceDimension = false;
        _rectanglePointer = null;
    }

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    private PointerTarget? ResolveMeasurement(string input, CadPoint? pointer, out string? error, bool preview = false)
    {
        if (ActiveTool == "Rectangle") return ResolveRectangle(input, pointer, out error, preview);

        var anchor = _anchor!.Value;
        input = input.Trim();
        var separator = input.IndexOf('<');
        if (separator < 0 && !input.EndsWith('°') && ActiveTool != "Rotate")
            return ResolveDistance(anchor, input, pointer, out error, allowDefaultDirection: ActiveTool == "Circle");

        if (ActiveTool == "Circle" || ActiveTool == "Rotate" && separator > 0)
        {
            error = ActiveTool == "Circle" ? "Enter a radius" : "Enter only the rotation angle";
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
                return ResolveDistance(anchor, input[..separator], pointer, out _, allowDefaultDirection: true);
            return null;
        }

        var (sin, cos) = double.SinCosPi((degrees % 360) / 180);
        if (ActiveTool == "Rotate")
            return ResolveRotation(anchor, sin, cos, angle, out error);

        // A typed angle fixes the direction. With no length, measure directly
        // to the pointer so that snapping cannot pull the endpoint off the ray.
        double distance;
        if (separator > 0)
        {
            if (!TryNumber(input[..separator], out distance) || distance <= 0)
            {
                error = "Enter a positive distance";
                return null;
            }
        }
        else
        {
            distance = pointer is { } p ? double.Hypot(p.X - anchor.X, p.Y - anchor.Y) : 0;
            if (distance == 0)
            {
                error = "Move the pointer to set length";
                return null;
            }
        }
        var endpoint = new CadPoint(anchor.X + distance * cos, anchor.Y + distance * sin);
        return TypedEndpoint(endpoint, distance, out error, angle: angle);
    }

    private PointerTarget? ResolveDistance(CadPoint anchor, string input, CadPoint? pointer, out string? error,
        bool allowDefaultDirection)
    {
        if (!TryNumber(input, out var value) || value <= 0)
        {
            error = "Enter a positive number";
            return null;
        }

        // Aim along the pointer or a tracked direction, then apply the exact
        // length once. Grid rounding would change the angle or the distance.
        var aim = pointer is { } raw ? ResolvePointerPoint(raw, forDistance: true) : new PointerTarget(anchor, "Free");
        var dx = aim.Point.X - anchor.X;
        var dy = aim.Point.Y - anchor.Y;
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
        DirectionSnap? direction = aim.Mode != "Free" && aim.Point != anchor
            ? new DirectionSnap(aim.Point, aim.Mode, aim.ObjectKind)
            : null;
        return TypedEndpoint(point, value, out error, direction);
    }

    private PointerTarget? TypedEndpoint(CadPoint point, double value, out string? error,
        DirectionSnap? direction = null, string? angle = null)
    {
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y) || point == _anchor ||
            !double.IsFinite(value * value))
        {
            error = "Distance out of range";
            return null;
        }

        error = null;
        return new PointerTarget(point, "Typed", Distance: value, Direction: direction, AngleText: angle);
    }

    private PointerTarget? ResolveRotation(CadPoint reference, double sin, double cos, string angle, out string? error)
    {
        if (_pivot is not { } center || double.Hypot(reference.X - center.X, reference.Y - center.Y) < 1e-9)
        {
            error = "Choose a reference away from the pivot";
            return null;
        }

        var x = reference.X - center.X;
        var y = reference.Y - center.Y;
        var point = new CadPoint(center.X + x * cos - y * sin, center.Y + x * sin + y * cos);
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y) || point == reference)
        {
            error = "Enter a nonzero rotation";
            return null;
        }

        error = null;
        return new PointerTarget(point, "Typed", AngleText: angle);
    }
}
