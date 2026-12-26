using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    private const double PickRadius = 3;
    private Cursor? _selectionCursor;
    private double _selectionCursorScale;
    private Guid? _hoveredEntityId;
    private SelectionDrag? _selectionDrag;

    private Cursor SelectionCursor()
    {
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        if (_selectionCursor is not null && _selectionCursorScale == scale) return _selectionCursor;

        using var bitmap = CreateSelectionCrosshair(scale, out var hotspot);
        _selectionCursor?.Dispose();
        _selectionCursor = new Cursor(bitmap, hotspot);
        _selectionCursorScale = scale;
        return _selectionCursor;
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

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_selectionCursor is not null && Cursor == _selectionCursor) Cursor = null;
        _selectionCursor?.Dispose();
        _selectionCursor = null;
        base.OnDetachedFromVisualTree(e);
    }

    private sealed class SelectionDrag(Point start, KeyModifiers modifiers, IPointer pointer)
    {
        public Point Start { get; } = start;
        public Point Current { get; set; } = start;
        public IPointer Pointer { get; } = pointer;
        public HashSet<Guid> PreviewIds { get; } = [];
        public bool Toggle => (modifiers & (KeyModifiers.Control | KeyModifiers.Shift)) != 0;
        public bool IsWindow => ViewportSelectionBehavior.IsDrag(Current.X - Start.X, Current.Y - Start.Y);
        public bool IsCrossing => ViewportSelectionBehavior.IsCrossing(Start.X, Current.X);
        public Color Color => IsCrossing ? Color.FromRgb(0x53, 0xC8, 0x78) : Color.FromRgb(0x4C, 0x8D, 0xFF);
    }

    public void ClearSelection()
    {
        if (Engine.Selection.Count != 0) NotifySelectionChanged([]);
    }

    private void NotifySelectionChanged(IReadOnlyCollection<Guid> selected)
    {
        Engine.SetSelection(selected);
        SelectionChanged?.Invoke(this, new EntitySelectionChangedEventArgs(selected));
        InvalidateVisual();
    }

    // Labels use screen-space fonts. Reuse the painted boxes at the current zoom.
    private readonly List<(Rect Bounds, DrawingEntity Entity)> _dimensionLabels = [];
    private Predicate<DrawingEntity>? TargetFilter => Engine.IsSelectingTargets ? Engine.CanPickTarget : null;

    private Guid? HitEntity(CadPoint point)
    {
        if (Drawing is not { } drawing) return null;
        var screen = ToScreen(point);
        var labelIndex = -1;
        for (var i = _dimensionLabels.Count - 1; i >= 0; i--)
        {
            var (box, entity) = _dimensionLabels[i];
            if (!box.Contains(screen) || !drawing.Layers.Any(l => l.Id == entity.LayerId && l.IsVisible) ||
                Engine.IsSelectingTargets && !Engine.CanPickTarget(entity)) continue;
            labelIndex = drawing.Entities.IndexOf(entity);
            if (labelIndex >= 0) break;
        }

        // A label covers the pointer. Only geometry painted over it can win.
        var zoom = EffectiveZoom;
        var tolerance = labelIndex >= 0 ? 0 : PickRadius / zoom;
        var hit = EntityHitTester.HitTest(drawing, point, tolerance, SpatialIndex, TargetFilter,
            strokeRadius: layer => LayerStrokeWidth(layer) / (2 * zoom));
        if (labelIndex >= 0 && (hit is null || drawing.Entities.IndexOf(hit) < labelIndex))
            return drawing.Entities[labelIndex].Id;
        return hit?.Id;
    }

    private void UpdateSelectionPreview(CadPoint point)
    {
        var hovered = HitEntity(point);
        if (_hoveredEntityId == hovered) return;
        _hoveredEntityId = hovered;
        InvalidateVisual();
    }

    private void BeginSelectionDrag(Point start, KeyModifiers modifiers, IPointer pointer)
    {
        _selectionDrag = new SelectionDrag(start, modifiers, pointer);
        _hoveredEntityId = null;
        pointer.Capture(this);
        InvalidateVisual();
    }

    private IReadOnlyList<Guid> WindowMatches(SelectionDrag drag) => Drawing is { } drawing
        ? EntityRectangleSelector.Select(drawing, ToWorld(drag.Start), ToWorld(drag.Current), drag.IsCrossing, SpatialIndex, TargetFilter)
        : [];

    private void UpdateSelectionWindowPreview(SelectionDrag drag, Point current)
    {
        drag.Current = current;
        drag.PreviewIds.Clear();
        if (drag.IsWindow) drag.PreviewIds.UnionWith(WindowMatches(drag));
        InvalidateVisual();
    }

    private void CompleteSelectionDrag(SelectionDrag drag, Point end)
    {
        drag.Current = end;
        IReadOnlyList<Guid> matches = drag.IsWindow
            ? WindowMatches(drag)
            : HitEntity(ToWorld(end)) is { } hit ? [hit] : [];

        if (Engine.IsSelectingTargets)
        {
            EndSelectionDrag(drag);
            if (matches.Count > 0) ProcessResult(Engine.PickTargets(matches, drag.Toggle));
            return;
        }
        if (drag.Toggle)
        {
            var selected = Engine.Selection.ToHashSet();
            selected.SymmetricExceptWith(matches);
            NotifySelectionChanged(selected);
        }
        else NotifySelectionChanged(matches);
        EndSelectionDrag(drag);
    }

    private void EndSelectionDrag(SelectionDrag drag)
    {
        _selectionDrag = null;
        if (drag.Pointer.Captured == this) drag.Pointer.Capture(null);
        RefreshPointerFeedback();
        InvalidateVisual();
    }

    private void DrawSelectionWindow(DrawingContext context)
    {
        if (_selectionDrag is not { IsWindow: true } drag) return;
        var fill = new SolidColorBrush(drag.Color) { Opacity = 0.14 };
        var border = new SolidColorBrush(drag.Color) { Opacity = 0.9 };
        var pen = new Pen(border, 1, dashStyle: drag.IsCrossing ? new DashStyle([5, 3], 0) : null);
        DrawFrame(context, pen, new Rect(drag.Start, drag.Current).Normalize(), fill);
    }
}
