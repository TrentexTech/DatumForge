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

    private string? _distanceError;

    private string? DistanceLabel => _anchor is null ? null : ActiveTool switch
    {
        "Circle" => "Radius",
        "Line" or "Polyline" => "Length",
        "Dimension" or "Move" or "Copy" => "Distance",
        _ => null
    };

    private static bool IsScalar(string? text)
    {
        var value = text.AsSpan().Trim();
        return !value.IsEmpty && value[0] is not ('e' or 'E') && value.IndexOfAnyExcept("0123456789.+-eE") < 0;
    }

    private bool EditingDistance => DistanceLabel is not null && IsScalar(CommandText);

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (e.Handled || DistanceLabel is null || string.IsNullOrEmpty(e.Text) || _lastPanPosition is not null)
            return;

        // Decimal keys can produce a comma on localized keyboards. The command
        // bar still treats a comma as the separator in an X,Y coordinate pair.
        var text = (EditingDistance ? CommandText : "") + e.Text.Replace(',', '.');
        if (!IsScalar(text)) return;
        SetCurrentValue(CommandTextProperty, text);
        e.Handled = true;
    }

    private bool HandleDistanceKey(Key key)
    {
        if (!EditingDistance) return false;
        switch (key)
        {
            case Key.Back:
                SetCurrentValue(CommandTextProperty, CommandText![..^1]);
                return true;
            case Key.Enter:
                SubmitCoordinate(CommandText);
                return true;
            default:
                return false;
        }
    }

    private void ClearDistance()
    {
        if (_anchor is not null && IsScalar(CommandText)) SetCurrentValue(CommandTextProperty, string.Empty);
    }

    private PointerTarget? ResolveDistance(string input, CadPoint? pointer, out string? error)
    {
        var anchor = _anchor!.Value;
        if (!double.TryParse(input, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
            !double.IsFinite(value) || value <= 0)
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
            if (ActiveTool != "Circle")
            {
                error = "Point away from the start";
                return null;
            }
            // A circle needs no direction. Use its right-hand grip by default.
            dx = 1;
            length = 1;
        }

        var point = new CadPoint(anchor.X + dx / length * value, anchor.Y + dy / length * value);
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y) || point == anchor ||
            !double.IsFinite(value * value))
        {
            error = "Distance out of range";
            return null;
        }

        error = null;
        DirectionSnap? direction = aim.Mode != "Free" && aim.Point != anchor
            ? new DirectionSnap(aim.Point, aim.Mode, aim.ObjectKind)
            : null;
        return new PointerTarget(point, "Typed", Distance: value, Direction: direction);
    }
}
