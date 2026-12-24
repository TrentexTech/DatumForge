using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    private CadPoint? _rectanglePointer;

    private PointerTarget? ResolveRectangle(string input, CadPoint? pointer, out string? error, bool preview)
    {
        var anchor = _anchor!.Value;
        var (width, height) = MeasurementFields(input);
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
