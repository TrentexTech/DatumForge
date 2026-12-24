using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    // CommandText holds both dimensions, including blank fields such as "80x" or "x40".
    private bool _editingHeight;
    private bool _replaceDimension;
    private CadPoint? _rectanglePointer;
    private const string RectangleCharacters = "0123456789.+-eExX×";

    private static (string Width, string Height) RectangleFields(string? input)
    {
        var text = input?.Trim() ?? "";
        var separator = text.AsSpan().IndexOfAny('x', 'X', '×');
        return separator < 0 ? (text, "") : (text[..separator], text[(separator + 1)..]);
    }

    private void SwitchRectangleField()
    {
        _editingHeight = !_editingHeight;
        _replaceDimension = true;
        var (width, height) = RectangleFields(CommandText);
        SetCurrentValue(CommandTextProperty, $"{width}x{height}");
        // Switching back can leave the shared command text unchanged.
        InvalidateVisual();
    }

    private bool EditRectangleField(string text, bool backspace = false)
    {
        if (text.AsSpan().IndexOfAnyExcept(RectangleCharacters) >= 0) return false;
        if (text is "x" or "X" or "×")
        {
            SwitchRectangleField();
            return true;
        }

        var (width, height) = RectangleFields(EditingMeasurement ? CommandText : null);
        var field = _editingHeight ? height : width;
        if (backspace)
            field = field.Length == 0 ? "" : field[..^1];
        else if (text.AsSpan().IndexOfAny('x', 'X', '×') >= 0)
        {
            // Both sides may arrive in a single text input event.
            if (!IsMeasurementText(text)) return false;
            (width, field) = RectangleFields(text);
            _editingHeight = true;
        }
        else
            field = _replaceDimension ? text : field + text;
        if (field.StartsWith('e') || field.StartsWith('E')) return false;
        _replaceDimension = false;

        if (_editingHeight) height = field;
        else width = field;
        SetCurrentValue(CommandTextProperty, _editingHeight || height.Length > 0 ? $"{width}x{height}" : width);
        return true;
    }

    private PointerTarget? ResolveRectangle(string input, CadPoint? pointer, out string? error, bool preview)
    {
        var anchor = _anchor!.Value;
        var (width, height) = RectangleFields(input);
        var raw = pointer ?? _rectanglePointer;

        static double? Endpoint(string field, double origin, double? mouse)
        {
            if (!TryNumber(field, out var size) || size <= 0 || !double.IsFinite(size * size)) return null;
            var end = mouse < origin ? origin - size : origin + size;
            return double.IsFinite(end) && end != origin ? end : null;
        }

        var x = Endpoint(width, anchor.X, raw?.X);
        var y = Endpoint(height, anchor.Y, raw?.Y);
        // A fixed side replaces tracking. Keep grid and object snaps on a free axis.
        var free = (x is null || y is null) && raw is { } mouse
            ? ResolvePointerPoint(mouse, track: false).Point : anchor;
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
        return new PointerTarget(corner, "Typed");
    }
}
