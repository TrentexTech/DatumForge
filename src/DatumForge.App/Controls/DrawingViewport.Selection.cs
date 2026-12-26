using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    private const double PickRadius = 3;
    private bool IsSelectingObjects => ActiveTool == "Select" || Engine.IsSelectingTargets;
    private DrawingEntity? _hoveredEntity;
    private SelectionDrag? _selectionDrag;
    private const KeyModifiers ToggleModifiers = KeyModifiers.Control | KeyModifiers.Shift;
    private static readonly Color WindowColor = Color.FromRgb(0x4C, 0x8D, 0xFF);
    private static readonly Color CrossingColor = Color.FromRgb(0x53, 0xC8, 0x78);

    private sealed class SelectionDrag(Point start, KeyModifiers modifiers, IPointer pointer, SelectionCursorKind pressedCursor)
    {
        public Point Start { get; } = start;
        public Point Current { get; set; } = start;
        public IPointer Pointer { get; } = pointer;
        public SelectionCursorKind PressedCursor { get; } = pressedCursor;
        public HashSet<Guid> PreviewIds { get; } = [];
        public bool Toggle => (modifiers & ToggleModifiers) != 0;
        public bool IsWindow => ViewportSelectionBehavior.IsDrag(Current.X - Start.X, Current.Y - Start.Y);
        public bool IsCrossing => ViewportSelectionBehavior.IsCrossing(Start.X, Current.X);
        public Color Color => IsCrossing ? CrossingColor : WindowColor;
    }

    public void ClearSelection()
    {
        if (Engine.Selection.Count != 0) NotifySelectionChanged([]);
    }

    private void NotifySelectionChanged(IReadOnlyCollection<Guid> selected)
    {
        Engine.SetSelection(selected);
        SelectionChanged?.Invoke(this, new EntitySelectionChangedEventArgs(selected));
        if (_selectionDrag is null && _lastPointerPosition is not null && IsSelectingObjects) RefreshPointerFeedback();
        InvalidateVisual();
    }

    // Labels use screen-space fonts. Reuse the painted boxes at the current zoom.
    private readonly List<(Rect Bounds, DrawingEntity Entity)> _dimensionLabels = [];
    private Predicate<DrawingEntity>? TargetFilter => Engine.IsSelectingTargets ? Engine.CanPickTarget : null;

    private DrawingEntity? HitEntity(CadPoint point)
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
            return drawing.Entities[labelIndex];
        return hit;
    }

    private void UpdateSelectionPreview(CadPoint point)
    {
        var hovered = HitEntity(point);
        if (_hoveredEntity == hovered) return;
        _hoveredEntity = hovered;
        InvalidateVisual();
    }

    private void BeginSelectionDrag(Point start, KeyModifiers modifiers, IPointer pointer)
    {
        _selectionDrag = new SelectionDrag(start, modifiers, pointer, ResolveSelectionCursor());
        _hoveredEntity = null;
        pointer.Capture(this);
        UpdateCursor();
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
            : HitEntity(ToWorld(end)) is { } hit ? [hit.Id] : [];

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
