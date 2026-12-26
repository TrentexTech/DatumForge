using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using DatumForge.Core.Editing;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    private enum CursorMode { Default, ZoomWindow, Pan, Point, Selection }

    private static readonly ImmutableSolidColorBrush SnapColor = new(0xFFFFCA72);
    private static readonly ImmutableSolidColorBrush TargetColor = new(0xFF73E7BF);
    private static readonly ImmutablePen Outline = new(Brushes.Black, 3.5);
    private static readonly ImmutablePen Guide = new(0xFFA7B9C4, 1, new ImmutableDashStyle([2, 4], 0));

    private TopLevel? _cursorHost;
    private Cursor? _zoomCursor;
    private Cursor? _panningCursor;
    private Cursor? _pointCursor;
    private Cursor? _selectionCursor;

    // Resolve from the current interaction every time. Finishing a temporary
    // mode restores the current tool even if it changed during navigation.
    private CursorMode ResolveCursorMode()
    {
        if (Drawing is null) return CursorMode.Default;
        if (_zoomWindow) return CursorMode.ZoomWindow;
        if (_lastPanPosition is not null) return CursorMode.Pan;
        // A grip can place points while Select is active.
        if (HasPointTarget) return CursorMode.Point;
        return IsSelectingObjects ? CursorMode.Selection : CursorMode.Default;
    }

    private void UpdateCursor()
    {
        // A typed target can remain visible after the mouse leaves the viewport.
        // Only override the native pointer while it belongs to this control.
        var next = _cursorHost is null || _lastPointerPosition is null ? null : ResolveCursorMode() switch
        {
            CursorMode.ZoomWindow => _zoomCursor ??= new Cursor(StandardCursorType.Cross),
            CursorMode.Pan => _panningCursor ??= new Cursor(StandardCursorType.Hand),
            CursorMode.Point => _pointCursor ??= new Cursor(StandardCursorType.None),
            CursorMode.Selection => _selectionCursor ??= CreateSelectionCursor(_cursorHost.RenderScaling),
            _ => null
        };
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

    private void DrawCursorFeedback(DrawingContext context, CursorMode mode)
    {
        if (mode == CursorMode.Selection && Engine.IsSelectingTargets)
        {
            if (_lastPointerPosition is { } cursor && _selectionDrag is null)
                DrawReadout(context, cursor, TargetColor, ActiveTool, ToolHint);
            return;
        }

        if (!Engine.IsSelectingTargets) DrawCommandAnchors(context);
        if (mode == CursorMode.Point && _target is { } target)
            DrawPointCursor(context, target);
        else if (mode != CursorMode.Pan && _anchor is { } origin)
            DrawReadout(context, ToScreen(origin), SnapColor, _grip is null ? ActiveTool : "Grip", ToolHint);
    }

    private void DrawPointCursor(DrawingContext context, PointerTarget resolved)
    {
        const double guideDistance = 18;
        var point = ToScreen(resolved.Point);
        var mouse = _lastPointerPosition ?? point;
        var accent = resolved.ObjectKind is null ? TargetColor : SnapColor;
        var aim = resolved.Direction is { } direction ? ToScreen(direction.Point) : point;
        var separation = double.Hypot(mouse.X - aim.X, mouse.Y - aim.Y);
        if (separation > guideDistance) DrawSegment(context, Guide, mouse, aim);

        // A typed length can stop short of the snap supplying its direction.
        if (resolved.Direction is { } source && _anchor is { } startPoint &&
            EntityGeometry.Distance(startPoint, source.Point) > resolved.Distance)
            DrawSegment(context, Guide, point, aim);

        var sharedTarget = resolved.Direction is not null && double.Hypot(aim.X - point.X, aim.Y - point.Y) < 3;
        if (MarkerVisible(point, 16))
            DrawCrosshair(context, point, accent, resolved.ObjectKind, sharedTarget);
        DrawTargetReadout(context, point, mouse, accent, resolved.Mode, resolved.Direction is null ? null : aim);

        // Keep the direction snap and actual mouse position above the readout.
        if (resolved.Direction is { } snap && MarkerVisible(aim, 10))
            DrawDirectionSnap(context, aim, snap.ObjectKind, sharedTarget);
        var aimVisible = new Rect(Bounds.Size).Contains(aim);
        if (_lastPointerPosition is not null && (separation > 5 || !aimVisible))
            DrawMouseIndicator(context, mouse, separation > guideDistance || !aimVisible);
    }

    private static void DrawCrosshair(DrawingContext context, Point point, IBrush accent,
        ObjectSnapKind? objectKind, bool sharedTarget)
    {
        void Marker(IPen pen)
        {
            const double arm = 14;
            var gap = objectKind is null && !sharedTarget ? 4 : 10;
            context.DrawLine(pen, point.WithX(point.X - arm), point.WithX(point.X - gap));
            context.DrawLine(pen, point.WithX(point.X + gap), point.WithX(point.X + arm));
            context.DrawLine(pen, point.WithY(point.Y - arm), point.WithY(point.Y - gap));
            context.DrawLine(pen, point.WithY(point.Y + gap), point.WithY(point.Y + arm));
            if (objectKind is { } kind) ObjectSnapIcon.Draw(context, point, kind, pen);
        }

        Marker(Outline);
        Marker(new Pen(accent, 1.75));
        context.DrawEllipse(accent, new Pen(Brushes.Black), point, 2.5, 2.5);
    }

    private static void DrawMouseIndicator(DrawingContext context, Point mouse, bool showRing)
    {
        if (showRing) context.DrawEllipse(null, new Pen(Brushes.White), mouse, 6, 6);
        context.DrawEllipse(Brushes.White, new Pen(Brushes.Black, 1.5), mouse, 2.5, 2.5);
    }

    private static void DrawDirectionSnap(DrawingContext context, Point aim, ObjectSnapKind? kind, bool sharedTarget)
    {
        void Symbol(IPen pen)
        {
            if (kind is { } objectKind) ObjectSnapIcon.Draw(context, aim, objectKind, pen);
            else context.DrawEllipse(null, pen, aim, 7, 7);
        }
        Symbol(Outline);
        Symbol(new Pen(SnapColor, 2));
        context.DrawEllipse(sharedTarget ? TargetColor : SnapColor, new Pen(Brushes.Black), aim, 2.5, 2.5);
    }
}
