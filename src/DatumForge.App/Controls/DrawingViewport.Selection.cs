using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    private readonly HashSet<Guid> _selectedEntityIds = [];
    private Guid? _hoveredEntityId;
    private SelectionDrag? _selectionDrag;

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
        if (_selectedEntityIds.Count == 0) return;
        _selectedEntityIds.Clear();
        NotifySelectionChanged();
    }

    private void NotifySelectionChanged()
    {
        if (CommandEngine is null) _localEngine.SetSelection(_selectedEntityIds);
        SelectionChanged?.Invoke(this, new EntitySelectionChangedEventArgs([.. _selectedEntityIds]));
        InvalidateVisual();
    }

    private Guid? HitEntity(CadPoint point) => Drawing is { } drawing
        ? EntityHitTester.HitTest(drawing, point, 8 / EffectiveZoom, SpatialIndex)?.Id
        : null;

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
        ? EntityRectangleSelector.Select(drawing, ToWorld(drag.Start), ToWorld(drag.Current), drag.IsCrossing, SpatialIndex)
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

        if (drag.Toggle) _selectedEntityIds.SymmetricExceptWith(matches);
        else
        {
            _selectedEntityIds.Clear();
            _selectedEntityIds.UnionWith(matches);
        }
        NotifySelectionChanged();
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
