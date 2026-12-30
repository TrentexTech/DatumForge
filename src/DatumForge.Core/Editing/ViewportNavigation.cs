using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public static class ViewportNavigation
{
    public const double MinimumZoom = 0.000001;
    // At 10,000 pixels per meter, a default 3.5 mm label renders at 35 pixels.
    public const double MaximumZoom = 10_000;
    private const double ZoomStep = 1.15;

    public static (double Zoom, CadPoint Pan)? Fit(CadSelectionBounds box, double viewportWidth,
        double viewportHeight, double fraction = 0.9)
    {
        var width = box.Right - box.Left;
        var height = box.Top - box.Bottom;
        if (!double.IsFinite(width) || !double.IsFinite(height) || width < 0 || height < 0 ||
            !(viewportWidth > 0 && viewportHeight > 0 && fraction > 0 && fraction <= 1)) return null;
        // A horizontal or vertical line is limited only by the nonzero span.
        var scale = fraction * Math.Min(viewportWidth / width, viewportHeight / height);
        if (scale < MinimumZoom) return null;
        return (Math.Min(scale, MaximumZoom), new CadPoint(-box.Left - width / 2, -box.Bottom - height / 2));
    }

    public static CadPoint PanByPixels(CadPoint pan, double deltaX, double deltaY, double zoom)
    {
        var normalizedZoom = Math.Max(MinimumZoom, zoom);
        return new CadPoint(
            pan.X + deltaX / normalizedZoom,
            pan.Y - deltaY / normalizedZoom);
    }

    public static (double Zoom, CadPoint Pan) ZoomAt(
        CadPoint pan,
        double zoom,
        double wheelDelta,
        double pointerX,
        double pointerY,
        double viewportWidth,
        double viewportHeight)
    {
        var currentZoom = Math.Clamp(zoom, MinimumZoom, MaximumZoom);
        var nextZoom = Math.Clamp(currentZoom * Math.Pow(ZoomStep, wheelDelta), MinimumZoom, MaximumZoom);
        if (nextZoom == currentZoom) return (currentZoom, pan);
        var worldX = (pointerX - viewportWidth / 2) / currentZoom - pan.X;
        var worldY = -(pointerY - viewportHeight / 2) / currentZoom - pan.Y;
        var nextPan = new CadPoint(
            (pointerX - viewportWidth / 2) / nextZoom - worldX,
            -(pointerY - viewportHeight / 2) / nextZoom - worldY);
        return (nextZoom, nextPan);
    }
}
