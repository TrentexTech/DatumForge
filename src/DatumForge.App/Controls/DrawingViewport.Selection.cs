using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    private const double PickRadius = 3;
    private bool IsSelectingObjects => ActiveTool == "Select" || Engine.IsSelectingTargets;
    private bool PickingStretch => ActiveTool == "Stretch" && Engine.IsSelectingTargets;
    private EntityGrip[] _hoveredVertices = [];
    private DrawingEntity? _hoveredEntity;
    private SelectionDrag? _selectionDrag;
    private const KeyModifiers ToggleModifiers = KeyModifiers.Control | KeyModifiers.Shift;
    private static readonly Color WindowColor = Color.FromRgb(0x4C, 0x8D, 0xFF);
    private static readonly Color CrossingColor = Color.FromRgb(0x53, 0xC8, 0x78);

    private static readonly Dictionary<SelectionAction, KeyGesture> SelectionGestures = new()
    {
        [SelectionAction.All] = new(Key.A, KeyModifiers.Control),
        [SelectionAction.None] = new(Key.A, KeyModifiers.Control | KeyModifiers.Shift),
        [SelectionAction.Invert] = new(Key.I, KeyModifiers.Control),
        [SelectionAction.Previous] = new(Key.P, KeyModifiers.Control | KeyModifiers.Shift)
    };

    internal static KeyGesture? SelectionGesture(Control source, SelectionAction action)
    {
        if (!SelectionGestures.TryGetValue(action, out var gesture)) return null;
        return TopLevel.GetTopLevel(source)?.KeyBindings.Any(binding => gesture.Equals(binding.Gesture)) == true
            ? null : gesture;
    }

    internal bool CanQuickSelect => !_zoomWindow && _grip is null && _selectionDrag is null &&
        _lastPanPosition is null && !Engine.HasPendingInput && Drawing is not null;

    internal void SelectObjects(SelectionAction action) => ProcessResult(Engine.SelectObjects(action));

    private bool HandleSelectionKey(KeyEventArgs e)
    {
        if (!IsSelectingObjects || !CanQuickSelect) return false;
        foreach (var (action, gesture) in SelectionGestures)
        {
            if (gesture.Key != e.Key || gesture.KeyModifiers != e.KeyModifiers) continue;
            if (SelectionGesture(this, action) is null) return false;
            SelectObjects(action);
            return true;
        }
        return false;
    }

    private sealed class SelectionDrag(Point start, KeyModifiers modifiers, IPointer pointer, SelectionCursorKind pressedCursor)
    {
        public Point Start { get; } = start;
        public Point Current { get; set; } = start;
        public IPointer Pointer { get; } = pointer;
        public SelectionCursorKind PressedCursor { get; } = pressedCursor;
        public HashSet<Guid> PreviewIds { get; } = [];
        public EntityGrip[] PreviewVertices { get; set; } = [];
        public bool Toggle => (modifiers & ToggleModifiers) != 0;
        public bool IsWindow => ViewportSelectionBehavior.IsDrag(Current.X - Start.X, Current.Y - Start.Y);
        public bool IsCrossing => ViewportSelectionBehavior.IsCrossing(Start.X, Current.X);
        public Color Color => IsCrossing ? CrossingColor : WindowColor;
    }

    public void ClearSelection()
    {
        if (Engine.Selection.Count != 0) NotifySelectionChanged([]);
    }

    private void NotifySelectionChanged(IReadOnlyCollection<Guid> selected, CadSelectionBounds? crossing = null)
    {
        Engine.SetViewportSelection(selected, crossing);
        SelectionChanged?.Invoke(this, new EntitySelectionChangedEventArgs(selected));
        if (_selectionDrag is null && _lastPointerPosition is not null && IsSelectingObjects) RefreshPointerFeedback();
        InvalidateVisual();
    }

    // Hit-test the painted label boxes in reverse drawing order.
    private readonly List<(Rect Bounds, DrawingEntity Entity)> _dimensionLabels = [];
    private bool TargetFilter(DrawingEntity entity) =>
        (entity.Kind != EntityKind.Text || FontSizeAt(TextGeometry.Height(entity), EffectiveZoom) >= MinVisibleFontSize) &&
        (!Engine.IsSelectingTargets || Engine.CanPickTarget(entity));

    private DrawingEntity? HitEntity(CadPoint point)
    {
        if (Drawing is not { } drawing) return null;
        var screen = ToScreen(point);
        var labelIndex = -1;
        for (var i = _dimensionLabels.Count - 1; i >= 0; i--)
        {
            var (box, entity) = _dimensionLabels[i];
            if (!entity.IsViewVisible || !box.Contains(screen) || !drawing.Layers.Any(l => l.Id == entity.LayerId && l.IsDrawable()) ||
                !TargetFilter(entity)) continue;
            labelIndex = drawing.Entities.IndexOf(entity);
            if (labelIndex >= 0) break;
        }

        // A label covers the pointer. Only geometry painted over it can win.
        var zoom = EffectiveZoom;
        var tolerance = labelIndex >= 0 ? 0 : PickRadius / zoom;
        var hit = EntityHitTester.HitTest(drawing, point, tolerance, SpatialIndex, TargetFilter,
            strokeRadius: layer => LayerStrokeWidth(layer) / (2 * zoom), measureText: MeasureLettering);
        if (labelIndex >= 0 && (hit is null || drawing.Entities.IndexOf(hit) < labelIndex))
            return drawing.Entities[labelIndex];
        return hit;
    }

    private EntityGrip[] HitStretchVertices(CadPoint point)
    {
        var radius = 6 / EffectiveZoom;
        var candidates = Engine.StretchPointsIn(CadSelectionBounds.Around(point, radius), SpatialIndex);
        if (candidates.Length == 0) return [];
        var closest = candidates.MinBy(g => EntityGeometry.Distance(point, g.Position)).Position;
        if (EntityGeometry.Distance(point, closest) > radius) return [];
        return candidates.Where(g => EntityGeometry.Distance(g.Position, closest) <= 1e-8).ToArray();
    }

    private void UpdateSelectionPreview(CadPoint point)
    {
        _hoveredVertices = PickingStretch ? HitStretchVertices(point) : [];
        var hovered = _hoveredVertices.Length > 0 ? null : HitEntity(point);
        if (_hoveredEntity == hovered) return;
        _hoveredEntity = hovered;
        InvalidateVisual();
    }

    private void BeginSelectionDrag(Point start, KeyModifiers modifiers, IPointer pointer)
    {
        _selectionDrag = new SelectionDrag(start, modifiers, pointer, ResolveSelectionCursor());
        _hoveredVertices = [];
        _hoveredEntity = null;
        pointer.Capture(this);
        UpdateCursor();
        InvalidateVisual();
    }

    private IReadOnlyList<Guid> WindowMatches(SelectionDrag drag) => Drawing is { } drawing
        ? EntityRectangleSelector.Select(drawing, ToWorld(drag.Start), ToWorld(drag.Current), drag.IsCrossing,
            SpatialIndex, TargetFilter, MeasureLettering, VisibleLabelBounds, 1 / EffectiveZoom)
        : [];

    private void UpdateSelectionWindowPreview(SelectionDrag drag, Point current)
    {
        drag.Current = current;
        drag.PreviewIds.Clear();
        if (PickingStretch)
        {
            drag.PreviewVertices = drag.IsWindow ? Engine.StretchPointsIn(
                CadSelectionBounds.FromPoints(ToWorld(drag.Start), ToWorld(current)), SpatialIndex) : [];
            drag.PreviewIds.UnionWith(drag.PreviewVertices.Select(g => g.EntityId));
        }
        else if (drag.IsWindow) drag.PreviewIds.UnionWith(WindowMatches(drag));
        InvalidateVisual();
    }

    private void CompleteSelectionDrag(SelectionDrag drag, Point end)
    {
        drag.Current = end;
        if (PickingStretch)
        {
            var vertices = drag.IsWindow ? Engine.StretchPointsIn(
                CadSelectionBounds.FromPoints(ToWorld(drag.Start), ToWorld(end)), SpatialIndex)
                : HitStretchVertices(ToWorld(end));
            if (drag.IsWindow || vertices.Length > 0)
            {
                EndSelectionDrag(drag);
                if (vertices.Length > 0) ProcessResult(Engine.PickStretchPoints(vertices, drag.Toggle));
                return;
            }
        }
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
        else NotifySelectionChanged(matches, drag.IsWindow && drag.IsCrossing
            ? CadSelectionBounds.FromPoints(ToWorld(drag.Start), ToWorld(drag.Current)) : null);
        EndSelectionDrag(drag);
    }

    private void EndSelectionDrag(SelectionDrag drag)
    {
        _selectionDrag = null;
        if (drag.Pointer.Captured == this) drag.Pointer.Capture(null);
        RefreshPointerFeedback();
        InvalidateVisual();
    }

    private void DrawStretchVertices(DrawingContext context)
    {
        if (ActiveTool != "Stretch" || _stretchPreview is { Count: > 0 }) return;
        void Marker(EntityGrip grip, IBrush brush)
        {
            var p = ToScreen(grip.Position);
            if (MarkerVisible(p, 5)) context.DrawRectangle(brush, GripPen, new Rect(p.X - 4, p.Y - 4, 8, 8));
        }
        foreach (var grip in Engine.StretchGrips) Marker(grip, Brushes.White);
        if (!PickingStretch) return;
        foreach (var grip in _selectionDrag?.PreviewVertices ?? _hoveredVertices) Marker(grip, SnapColor);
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
