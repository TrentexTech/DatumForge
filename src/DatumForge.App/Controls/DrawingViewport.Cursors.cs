using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    private TopLevel? _cursorHost;
    private Cursor? _zoomCursor;
    private Cursor? _panningCursor;
    private Cursor? _pointCursor;
    private Cursor? _selectionCursor;

    // Resolve from the current interaction every time. Finishing a temporary
    // mode restores the current tool even if it changed during navigation.
    private Cursor? ResolveCursor()
    {
        if (_cursorHost is null || _lastPointerPosition is null || Drawing is null) return null;
        if (_zoomWindow) return _zoomCursor ??= new Cursor(StandardCursorType.Cross);
        if (_lastPanPosition is not null) return _panningCursor ??= new Cursor(StandardCursorType.Hand);

        // A grip can place points while Select is active. Hide the native pointer
        // only when the viewport draws the point marker itself.
        if (HasPointTarget) return _pointCursor ??= new Cursor(StandardCursorType.None);
        if (IsSelectingObjects) return _selectionCursor ??= CreateSelectionCursor(_cursorHost.RenderScaling);
        return null;
    }

    private void UpdateCursor()
    {
        var next = ResolveCursor();
        if (Cursor != next) Cursor = next;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _cursorHost = TopLevel.GetTopLevel(this);
        if (_cursorHost is not null) _cursorHost.ScalingChanged += OnCursorScalingChanged;
        UpdateCursor();
    }

    private void OnCursorScalingChanged(object? sender, EventArgs e)
    {
        var previous = _selectionCursor;
        _selectionCursor = null;
        UpdateCursor();
        previous?.Dispose();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_cursorHost is not null) _cursorHost.ScalingChanged -= OnCursorScalingChanged;
        _cursorHost = null;
        _lastPointerPosition = null;
        RefreshPointerFeedback();
        _zoomCursor?.Dispose();
        _panningCursor?.Dispose();
        _pointCursor?.Dispose();
        _selectionCursor?.Dispose();
        _zoomCursor = _panningCursor = _pointCursor = _selectionCursor = null;
        base.OnDetachedFromVisualTree(e);
    }

    private static Cursor CreateSelectionCursor(double scale)
    {
        using var bitmap = CreateSelectionCrosshair(scale, out var hotspot);
        return new Cursor(bitmap, hotspot);
    }

    internal static RenderTargetBitmap CreateSelectionCrosshair(double scale, out PixelPoint hotspot)
    {
        // Native cursors use physical pixels. Scale the arms, but keep the exact
        // pick point on a single pixel with clear space around it.
        var radius = (int)Math.Round(12 * scale);
        var gap = (int)Math.Round(5 * scale);
        var center = radius + 2;
        hotspot = new PixelPoint(center, center);
        var size = 2 * center + 1;
        var bitmap = new RenderTargetBitmap(new PixelSize(size, size));
        using var context = bitmap.CreateDrawingContext();
        void Mark(Rect rect)
        {
            context.FillRectangle(Brushes.Black, rect.Inflate(1));
            context.FillRectangle(Brushes.White, rect);
        }

        var length = radius - gap + 1;
        Mark(new Rect(center - radius, center, length, 1));
        Mark(new Rect(center + gap, center, length, 1));
        Mark(new Rect(center, center - radius, 1, length));
        Mark(new Rect(center, center + gap, 1, length));
        Mark(new Rect(center, center, 1, 1));
        return bitmap;
    }
}
