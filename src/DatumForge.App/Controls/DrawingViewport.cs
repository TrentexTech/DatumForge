using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using System.Globalization;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using CadRectangleGeometry = DatumForge.Core.Editing.RectangleGeometry;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport : Control
{
    private Cursor? _panningCursor;
    private Cursor? _pointCursor;

    public event EventHandler<EntityCreatedEventArgs>? EntityCreated;
    public event EventHandler<EntitySelectionChangedEventArgs>? SelectionChanged;
    public event EventHandler<EntityTransformRequestedEventArgs>? TransformRequested;
    public event EventHandler? ViewChanged;
    public event EventHandler? InteractionCancelled;
    public event EventHandler? SelectToolRequested;
    public event EventHandler? TextEntryRequested;

    public static readonly StyledProperty<DrawingDocument?> DrawingProperty =
        AvaloniaProperty.Register<DrawingViewport, DrawingDocument?>(nameof(Drawing));
    public static readonly StyledProperty<LayoutDefinition?> LayoutProperty =
        AvaloniaProperty.Register<DrawingViewport, LayoutDefinition?>(nameof(Layout));
    public static readonly StyledProperty<string> ActiveToolProperty =
        AvaloniaProperty.Register<DrawingViewport, string>(nameof(ActiveTool), "Select");
    public static readonly StyledProperty<ArcPointOrder> ArcOrderProperty =
        AvaloniaProperty.Register<DrawingViewport, ArcPointOrder>(nameof(ArcOrder), ArcPointOrder.StartEndMid);
    public static readonly StyledProperty<int> RevisionTokenProperty =
        AvaloniaProperty.Register<DrawingViewport, int>(nameof(RevisionToken));
    public static readonly StyledProperty<int> LayoutRevisionProperty =
        AvaloniaProperty.Register<DrawingViewport, int>(nameof(LayoutRevision));
    public static readonly DirectProperty<DrawingViewport, string> CursorPositionTextProperty =
        AvaloniaProperty.RegisterDirect<DrawingViewport, string>(
            nameof(CursorPositionText),
            control => control.CursorPositionText);
    public static readonly DirectProperty<DrawingViewport, bool> HasPointTargetProperty =
        AvaloniaProperty.RegisterDirect<DrawingViewport, bool>(nameof(HasPointTarget), control => control.HasPointTarget);

    private CadPoint? _anchor;
    private CadPoint? _arcStart;
    private readonly PolylineConstruction _polyline = new();
    private PointerTarget? _target;
    private CadPoint? _pivot;
    private Guid? _hoveredEntityId;
    private readonly HashSet<Guid> _selectedEntityIds = [];
    private readonly HashSet<Guid> _selectionPreviewEntityIds = [];
    private Point? _lastPointerPosition;
    private Point? _lastPanPosition;
    private bool _panChangeReported;
    private Point? _selectionDragStart;
    private Point? _selectionDragCurrent;
    private KeyModifiers _selectionDragModifiers;
    private IPointer? _selectionPointer;
    private string _cursorPositionText = ViewportCoordinateDisplay.Format(null);

    static DrawingViewport()
    {
        AffectsRender<DrawingViewport>(DrawingProperty, LayoutProperty, ActiveToolProperty, ArcOrderProperty, RevisionTokenProperty, LayoutRevisionProperty);
        DrawingProperty.Changed.AddClassHandler<DrawingViewport>((control, _) => control.RefreshDrawing());
        LayoutProperty.Changed.AddClassHandler<DrawingViewport>((control, _) => control.RefreshPointerFeedback());
        LayoutRevisionProperty.Changed.AddClassHandler<DrawingViewport>((control, _) => control.RefreshPointerFeedback());
        BoundsProperty.Changed.AddClassHandler<DrawingViewport>((control, _) => control.RefreshPointerFeedback());
        RevisionTokenProperty.Changed.AddClassHandler<DrawingViewport>((control, _) => control.RefreshFromModel());
        ActiveToolProperty.Changed.AddClassHandler<DrawingViewport>((control, change) => control.ChangeActiveTool(change.OldValue as string));
        CommandTextProperty.Changed.AddClassHandler<DrawingViewport>((control, _) =>
        {
            if (control.MeasurementLabel is null) return;
            control.RefreshPointerFeedback();
            control.InvalidateVisual();
        });
    }

    public DrawingDocument? Drawing { get => GetValue(DrawingProperty); set => SetValue(DrawingProperty, value); }
    public LayoutDefinition? Layout { get => GetValue(LayoutProperty); set => SetValue(LayoutProperty, value); }
    public string ActiveTool { get => GetValue(ActiveToolProperty); set => SetValue(ActiveToolProperty, value); }
    public ArcPointOrder ArcOrder { get => GetValue(ArcOrderProperty); set => SetValue(ArcOrderProperty, value); }
    public int RevisionToken { get => GetValue(RevisionTokenProperty); set => SetValue(RevisionTokenProperty, value); }
    public int LayoutRevision { get => GetValue(LayoutRevisionProperty); set => SetValue(LayoutRevisionProperty, value); }
    public bool IsAwaitingTextEntry => ActiveTool == "Text" && _anchor is not null;
    public bool HasPointTarget => _target is not null;
    public string CursorPositionText
    {
        get => _cursorPositionText;
        private set => SetAndRaise(CursorPositionTextProperty, ref _cursorPositionText, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var background = ParseBrush(Layout?.BackgroundColor, "#101419");
        context.FillRectangle(background, Bounds);
        DrawGrid(context);

        if (Drawing is null) return;
        foreach (var entity in Drawing.Entities)
        {
            var layer = Drawing.Layers.FirstOrDefault(item => item.Id == entity.LayerId);
            if (layer is null || !layer.IsVisible) continue;
            DrawEntity(
                context,
                entity,
                layer,
                _selectedEntityIds.Contains(entity.Id),
                _hoveredEntityId == entity.Id,
                _selectionPreviewEntityIds.Contains(entity.Id));
        }

        DrawSelectionWindow(context);

        if (ActiveTool == "Polyline" && _polyline.IsActive)
            DrawPolylinePreview(context);
        else if (_anchor is { } previewAnchor && _target is { Point: var previewPoint })
            DrawInteractionPreview(context, previewAnchor, previewPoint);
        else if (_target is { } first)
            DrawAlignmentGuides(context, ToScreen(first.Point), false, 0.65);

        var origin = ToScreen(new CadPoint(0, 0));
        context.DrawLine(new Pen(Brushes.IndianRed, 1), origin, new Point(origin.X + 36, origin.Y));
        context.DrawLine(new Pen(Brushes.MediumSeaGreen, 1), origin, new Point(origin.X, origin.Y - 36));
        DrawPointerFeedback(context);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        _lastPointerPosition = e.GetPosition(this);
        if (Layout is not null && e.GetCurrentPoint(this).Properties.IsMiddleButtonPressed)
        {
            _lastPanPosition = _lastPointerPosition;
            _panChangeReported = false;
            RefreshPointerFeedback();
            Cursor = _panningCursor ??= new Cursor(StandardCursorType.Hand);
            InvalidateVisual();
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        if (Drawing is null) return;
        var properties = e.GetCurrentPoint(this).Properties;
        if (ActiveTool == "Select")
        {
            if (!properties.IsLeftButtonPressed) return;
            _selectionDragStart = e.GetPosition(this);
            _selectionDragCurrent = _selectionDragStart;
            _selectionDragModifiers = e.KeyModifiers;
            _selectionPointer = e.Pointer;
            _hoveredEntityId = null;
            _selectionPreviewEntityIds.Clear();
            e.Pointer.Capture(this);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (ActiveTool == "Polyline" && properties.IsRightButtonPressed)
        {
            FinishPolyline();
            e.Handled = true;
            return;
        }

        if (!properties.IsLeftButtonPressed) return;
        if (EditingMeasurement)
        {
            SubmitCoordinate(CommandText);
            e.Handled = true;
            return;
        }
        if (ActiveTool == "Polyline" && e.ClickCount > 1)
        {
            FinishPolyline();
            e.Handled = true;
            return;
        }

        var target = ResolvePointerPoint(ToWorld(_lastPointerPosition.Value));
        ProcessInputPoint(target.Point);
        RefreshPointerFeedback();
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        // Resume keyboard entry without a click that would place the next point.
        if (MeasurementLabel is not null && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Visual focused
            && focused.FindAncestorOfType<DrawingAidsBar>() is not null)
            Focus();
        _lastPointerPosition = e.GetPosition(this);
        RefreshPointerFeedback();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _lastPointerPosition = e.GetPosition(this);
        if (_lastPanPosition is { } previous && Layout is not null)
        {
            var current = _lastPointerPosition.Value;
            var delta = current - previous;
            _lastPanPosition = current;
            if (delta.X != 0 || delta.Y != 0)
            {
                Layout.Pan = ViewportNavigation.PanByPixels(Layout.Pan, delta.X, delta.Y, Layout.Zoom);
                RefreshPointerFeedback();
                InvalidateVisual();
                _panChangeReported = true;
            }

            e.Handled = true;
            return;
        }

        RefreshPointerFeedback();
        if (_selectionDragStart is not null) e.Handled = true;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _lastPointerPosition = null;
        RefreshPointerFeedback();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_selectionDragStart is { } selectionStart && e.InitialPressMouseButton == MouseButton.Left)
        {
            var selectionEnd = e.GetPosition(this);
            CompleteSelectionDrag(selectionStart, selectionEnd, _selectionDragModifiers);
            EndSelectionDrag();
            e.Pointer.Capture(null);
            RefreshPointerFeedback();
            e.Handled = true;
            return;
        }
        if (_lastPanPosition is null || e.InitialPressMouseButton != MouseButton.Middle) return;
        var changed = EndPanning();
        e.Pointer.Capture(null);
        if (changed) ViewChanged?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_selectionDragStart is not null)
        {
            EndSelectionDrag();
            RefreshPointerFeedback();
        }
        if (_lastPanPosition is null) return;
        if (EndPanning()) ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    private bool EndPanning()
    {
        var changed = _panChangeReported;
        _lastPanPosition = null;
        _panChangeReported = false;
        Cursor = null;
        RefreshPointerFeedback();
        return changed;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Layout is null || e.Delta.Y == 0) return;
        var pointer = e.GetPosition(this);
        _lastPointerPosition = pointer;
        var view = ViewportNavigation.ZoomAt(
            Layout.Pan,
            Layout.Zoom,
            e.Delta.Y,
            pointer.X,
            pointer.Y,
            Bounds.Width,
            Bounds.Height);
        if (view.Zoom == Layout.Zoom && view.Pan == Layout.Pan) return;
        Layout.Zoom = view.Zoom;
        Layout.Pan = view.Pan;
        RefreshPointerFeedback();
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (HandleMeasurementKey(e))
        {
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Enter && ActiveTool == "Polyline" && _polyline.IsActive)
        {
            FinishPolyline();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && HandleEscape()) e.Handled = true;
    }

    public bool HandleEscape()
    {
        if (EditingMeasurement)
        {
            ClearMeasurement();
            return true;
        }

        if (_selectionDragStart is not null)
        {
            var pointer = _selectionPointer;
            EndSelectionDrag();
            pointer?.Capture(null);
            RefreshPointerFeedback();
            return true;
        }

        switch (ViewportEscapeBehavior.Decide(Drawing is not null, _anchor is not null, ActiveTool))
        {
            case ViewportEscapeAction.CancelInteraction:
                ResetInteraction();
                RefreshPointerFeedback();
                InteractionCancelled?.Invoke(this, EventArgs.Empty);
                return true;

            case ViewportEscapeAction.SelectTool:
                SelectToolRequested?.Invoke(this, EventArgs.Empty);
                return true;

            case ViewportEscapeAction.ClearSelection:
                ClearSelection();
                RefreshPointerFeedback();
                return true;

            default:
                return false;
        }
    }

    public void ClearSelection()
    {
        if (_selectedEntityIds.Count == 0) return;
        _selectedEntityIds.Clear();
        _pivot = null;
        SelectionChanged?.Invoke(this, new EntitySelectionChangedEventArgs([]));
        InvalidateVisual();
    }

    public CoordinateSubmissionResult SubmitCoordinate(string? input)
    {
        if (Drawing is null) return CoordinateSubmissionResult.Failure("Open a drawing before entering coordinates.");
        if (IsAwaitingTextEntry) return FinishText(input);
        if (ActiveTool == "Select") return CoordinateSubmissionResult.Failure("Choose a drawing or modify tool before entering coordinates.");
        if (ActiveTool == "Polyline" && string.IsNullOrWhiteSpace(input)) return FinishPolyline();
        CadPoint point;
        double? distance = null;
        if (MeasurementLabel is not null && IsMeasurementText(input))
        {
            var target = ResolveMeasurement(input!, _lastPointerPosition is { } mouse ? ToWorld(mouse) : null, out var message);
            if (target is null) return CoordinateSubmissionResult.Failure(message!);
            point = target.Value.Point;
            distance = target.Value.Distance;
        }
        else if (!CoordinateParser.TryResolve(input, _anchor, out point, out var error))
            return CoordinateSubmissionResult.Failure(error);

        ClearMeasurement();
        var result = ProcessInputPoint(point, distance);
        RefreshPointerFeedback();
        return result;
    }

    private void ResetInteraction(string? previousTool = null)
    {
        ClearMeasurement(previousTool);
        _anchor = null;
        _arcStart = null;
        _polyline.Reset();
        _hoveredEntityId = null;
        InvalidateVisual();
    }

    private void ChangeActiveTool(string? previousTool)
    {
        ResetInteraction(previousTool);
        _pivot = ActiveTool is "Rotate" or "Scale" && Drawing is not null
            ? DrawingEditJournal.EditableSelectionCenter(Drawing, _selectedEntityIds)
            : null;
        RefreshPointerFeedback();
    }

    private void RefreshDrawing()
    {
        ResetInteraction();
        ClearSelection();
        RefreshPointerFeedback();
    }

    private void RefreshFromModel()
    {
        ClearSelection();
        RefreshPointerFeedback();
    }

    private void RefreshPointerFeedback()
    {
        CadPoint? raw = _lastPointerPosition is { } pointer ? ToWorld(pointer) : null;
        var previous = _target;
        _target = null;
        _measurementError = null;
        if (ActiveTool == "Rectangle" && _lastPanPosition is null)
            _rectanglePointer = _anchor is null ? null : raw ?? _rectanglePointer;
        if (EditingMeasurement && Drawing is not null && _lastPanPosition is null)
            _target = ResolveMeasurement(CommandText!, raw, out _measurementError, preview: true);
        if (_target is null && raw is { } point && Drawing is not null && _lastPanPosition is null)
        {
            if (_selectionDragStart is not null)
            {
                _selectionDragCurrent = _lastPointerPosition;
                UpdateSelectionWindowPreview();
                InvalidateVisual();
            }
            else if (ActiveTool == "Select") UpdateSelectionPreview(point);
            else _target = ResolvePointerPoint(point);
        }
        else if (_hoveredEntityId is not null)
        {
            _hoveredEntityId = null;
            InvalidateVisual();
        }

        CursorPositionText = ViewportCoordinateDisplay.Format(_target?.Point ?? raw);
        if (_lastPanPosition is null)
        {
            var cursor = HasPointTarget && raw is not null ? _pointCursor ??= new Cursor(StandardCursorType.None) : null;
            if (Cursor != cursor) Cursor = cursor;
        }
        if (previous.HasValue != HasPointTarget)
            RaisePropertyChanged(HasPointTargetProperty, previous.HasValue, HasPointTarget);
        if (previous is not null || _target is not null) InvalidateVisual();
    }

    private void UpdateSelectionPreview(CadPoint point)
    {
        var hoveredEntityId = Drawing is null
            ? null
            : EntityHitTester.HitTest(Drawing, point, 8 / Math.Max(0.001, Layout?.Zoom ?? 1))?.Id;
        if (_hoveredEntityId == hoveredEntityId) return;
        _hoveredEntityId = hoveredEntityId;
        InvalidateVisual();
    }

    private CoordinateSubmissionResult ProcessInputPoint(CadPoint point, double? distance = null)
    {
        if (Enum.TryParse<EntityTransformKind>(ActiveTool, out var transformKind))
        {
            if (_selectedEntityIds.Count == 0)
                return CoordinateSubmissionResult.Failure("Select entities before entering transform coordinates.");
            if (_anchor is null)
            {
                _anchor = point;
                InvalidateVisual();
                return CoordinateSubmissionResult.Accepted($"Reference point set to {FormatPoint(point)}; enter the target point.");
            }

            RequestTransform(transformKind, point);
            return CoordinateSubmissionResult.CompletedInput("Transform applied.");
        }

        if (ActiveTool == "Text") return BeginText(point);

        if (ActiveTool == "Arc") return ProcessArcPoint(point);
        if (ActiveTool == "Polyline") return ProcessPolylinePoint(point);

        if (_anchor is null)
        {
            _anchor = point;
            InvalidateVisual();
            return CoordinateSubmissionResult.Accepted($"First point set to {FormatPoint(point)}; enter the next point.");
        }

        var first = _anchor.Value;
        var radius = distance ?? EntityGeometry.Distance(first, point);
        if (ActiveTool == "Circle" && radius == 0)
            return CoordinateSubmissionResult.Failure("Choose a point away from the circle center.");
        if (ActiveTool == "Dimension" && !DimensionGeometry.TryCreate(first, point, out _))
            return CoordinateSubmissionResult.Failure("A dimension needs two distinct points.");

        _anchor = null;
        var kind = ActiveTool switch
        {
            "Circle" => EntityKind.Circle,
            "Rectangle" => EntityKind.Rectangle,
            "Dimension" => EntityKind.Dimension,
            _ => EntityKind.Line
        };
        var points = kind == EntityKind.Rectangle
            ? CadRectangleGeometry.FromOppositeCorners(first, point).ToList()
            : new List<CadPoint> { first, point };
        return AddEntity(kind, points, radius, null)
            ? CoordinateSubmissionResult.CompletedInput($"{kind} created.")
            : CoordinateSubmissionResult.Failure("No visible, unlocked layer is available.");
    }

    private CoordinateSubmissionResult ProcessPolylinePoint(CadPoint point)
    {
        if (!_polyline.TryAddVertex(point))
            return CoordinateSubmissionResult.Failure("Choose a point different from the previous polyline vertex.");

        _anchor = point;
        InvalidateVisual();
        return CoordinateSubmissionResult.Accepted(
            $"Polyline vertex {_polyline.Vertices.Count} set to {FormatPoint(point)}; add another point or press Enter to finish.");
    }

    private CoordinateSubmissionResult BeginText(CadPoint point)
    {
        _anchor = point;
        InvalidateVisual();
        TextEntryRequested?.Invoke(this, EventArgs.Empty);
        return CoordinateSubmissionResult.Accepted(
            $"Text insertion point set to {FormatPoint(point)}; enter the text content.");
    }

    private CoordinateSubmissionResult FinishText(string? input)
    {
        var content = input?.Trim();
        if (string.IsNullOrWhiteSpace(content))
            return CoordinateSubmissionResult.Failure("Enter text content, or press Escape to cancel.");
        if (_anchor is not { } insertion)
            return CoordinateSubmissionResult.Failure("Choose a text insertion point first.");

        if (!AddEntity(EntityKind.Text, [insertion], 0, content, TextGeometry.DefaultHeight))
            return CoordinateSubmissionResult.Failure("No visible, unlocked layer is available.");

        _anchor = null;
        RefreshPointerFeedback();
        InvalidateVisual();
        return CoordinateSubmissionResult.CompletedInput("Text created.");
    }

    private CoordinateSubmissionResult FinishPolyline()
    {
        if (!_polyline.TryComplete(out var points))
            return CoordinateSubmissionResult.Failure("A polyline needs at least two distinct vertices.");

        ClearMeasurement();
        _anchor = null;
        var created = AddEntity(EntityKind.Polyline, points, 0, null);
        RefreshPointerFeedback();
        return created
            ? CoordinateSubmissionResult.CompletedInput($"Polyline created with {points.Count} vertices.")
            : CoordinateSubmissionResult.Failure("No visible, unlocked layer is available.");
    }

    private string ArcPointPrompt => (ArcOrder, _arcStart) switch
    {
        (ArcPointOrder.StartEndMid, null) or (ArcPointOrder.StartMidEnd, not null) => "Pick end point",
        _ => "Pick a point on the arc"
    };

    private bool TryPendingArc(CadPoint candidate, out CadArc arc, out (CadPoint Start, CadPoint Mid, CadPoint End) points)
    {
        arc = default;
        points = default;
        if (_arcStart is not { } start || _anchor is not { } second) return false;
        points = ArcOrder == ArcPointOrder.StartEndMid ? (start, candidate, second) : (start, second, candidate);
        return ArcGeometry.TryCreate(points.Start, points.Mid, points.End, out arc);
    }

    private CoordinateSubmissionResult ProcessArcPoint(CadPoint point)
    {
        if (_anchor is not { } previous)
        {
            _anchor = point;
            InvalidateVisual();
            return CoordinateSubmissionResult.Accepted($"Arc start set to {FormatPoint(point)}. {ArcPointPrompt}.");
        }

        if (_arcStart is null)
        {
            if (point == previous) return CoordinateSubmissionResult.Failure("Choose a point different from the arc start.");
            _arcStart = previous;
            _anchor = point;
            InvalidateVisual();
            return CoordinateSubmissionResult.Accepted($"Second point set to {FormatPoint(point)}. {ArcPointPrompt}.");
        }

        if (!TryPendingArc(point, out var arc, out var points))
            return CoordinateSubmissionResult.Failure("An arc needs three distinct, non-collinear points.");

        _anchor = null;
        _arcStart = null;
        return AddEntity(EntityKind.Arc, [points.Start, points.Mid, points.End], arc.Radius, null)
            ? CoordinateSubmissionResult.CompletedInput("Arc created.")
            : CoordinateSubmissionResult.Failure("No visible, unlocked layer is available.");
    }

    private readonly record struct DirectionSnap(CadPoint Point, string Mode, ObjectSnapKind? ObjectKind);

    private readonly record struct PointerTarget(
        CadPoint Point, string Mode, ObjectSnapKind? ObjectKind = null,
        double? Distance = null, DirectionSnap? Direction = null, string? AngleText = null);

    private PointerTarget ResolvePointerPoint(CadPoint point, bool forDistance = false, bool track = true)
    {
        var snap = Layout?.SnapToObjects == true && Drawing is not null
            ? ObjectSnapper.FindNearest(
                Drawing,
                point,
                12 / Math.Max(0.001, Layout.Zoom),
                Layout.ObjectSnaps)
            : null;
        if (snap is not null && (!forDistance || snap.Point != _anchor))
            return new(snap.Point, snap.Kind.ToString(), snap.Kind);
        var spacing = !forDistance && Layout?.SnapToGrid == true ? Layout.GridSpacing : 0;
        if (spacing > 0)
        {
            point = new CadPoint(
                Math.Round(point.X / spacing) * spacing,
                Math.Round(point.Y / spacing) * spacing);
        }

        if (track && _anchor is { } anchor)
        {
            if (Layout?.OrthographicTracking == true)
                return new(TrackingConstraints.ApplyOrthographic(anchor, point), spacing > 0 ? "Grid + Ortho" : "Ortho");
            if (Layout is { PolarTracking: true, PolarIncrementDegrees: > 0 and <= 180 })
                return new(TrackingConstraints.ApplyPolar(anchor, point, Layout.PolarIncrementDegrees), spacing > 0 ? "Grid + Polar" : "Polar");
        }
        return new(point, spacing > 0 ? "Grid" : "Free");
    }

    private void RequestTransform(EntityTransformKind kind, CadPoint point)
    {
        if (_selectedEntityIds.Count == 0) return;
        if (_anchor is null)
        {
            _anchor = point;
            InvalidateVisual();
            return;
        }

        var reference = _anchor.Value;
        _anchor = null;
        TransformRequested?.Invoke(this, new EntityTransformRequestedEventArgs(
            kind, [.. _selectedEntityIds], reference, point));
        InvalidateVisual();
    }

    private void SelectAt(CadPoint point, KeyModifiers modifiers)
    {
        var hit = EntityHitTester.HitTest(Drawing!, point, 8 / Math.Max(0.001, Layout?.Zoom ?? 1));
        var additive = modifiers.HasFlag(KeyModifiers.Control) || modifiers.HasFlag(KeyModifiers.Shift);
        if (!additive) _selectedEntityIds.Clear();

        if (hit is not null)
        {
            if (additive && _selectedEntityIds.Contains(hit.Id)) _selectedEntityIds.Remove(hit.Id);
            else _selectedEntityIds.Add(hit.Id);
        }

        SelectionChanged?.Invoke(this, new EntitySelectionChangedEventArgs([.. _selectedEntityIds]));
        InvalidateVisual();
    }

    private void CompleteSelectionDrag(Point start, Point end, KeyModifiers modifiers)
    {
        var delta = end - start;
        if (!ViewportSelectionBehavior.IsDrag(delta.X, delta.Y))
        {
            SelectAt(ToWorld(end), modifiers);
            return;
        }

        var matches = EntityRectangleSelector.Select(
            Drawing!,
            ToWorld(start),
            ToWorld(end),
            ViewportSelectionBehavior.IsCrossing(start.X, end.X));
        var additive = modifiers.HasFlag(KeyModifiers.Control) || modifiers.HasFlag(KeyModifiers.Shift);
        if (!additive) _selectedEntityIds.Clear();
        foreach (var entityId in matches)
        {
            if (additive && _selectedEntityIds.Contains(entityId)) _selectedEntityIds.Remove(entityId);
            else _selectedEntityIds.Add(entityId);
        }

        SelectionChanged?.Invoke(this, new EntitySelectionChangedEventArgs([.. _selectedEntityIds]));
        InvalidateVisual();
    }

    private void EndSelectionDrag()
    {
        _selectionDragStart = null;
        _selectionDragCurrent = null;
        _selectionDragModifiers = KeyModifiers.None;
        _selectionPointer = null;
        _selectionPreviewEntityIds.Clear();
        InvalidateVisual();
    }

    private void UpdateSelectionWindowPreview()
    {
        _selectionPreviewEntityIds.Clear();
        if (Drawing is null || _selectionDragStart is not { } start || _selectionDragCurrent is not { } current) return;
        var delta = current - start;
        if (!ViewportSelectionBehavior.IsDrag(delta.X, delta.Y)) return;

        _selectionPreviewEntityIds.UnionWith(EntityRectangleSelector.Select(
            Drawing,
            ToWorld(start),
            ToWorld(current),
            ViewportSelectionBehavior.IsCrossing(start.X, current.X)));
    }

    private void DrawSelectionWindow(DrawingContext context)
    {
        if (_selectionDragStart is not { } start || _selectionDragCurrent is not { } current) return;
        var delta = current - start;
        if (!ViewportSelectionBehavior.IsDrag(delta.X, delta.Y)) return;

        var crossing = ViewportSelectionBehavior.IsCrossing(start.X, current.X);
        var color = Color.Parse(crossing ? "#53C878" : "#4C8DFF");
        var fill = new SolidColorBrush(color) { Opacity = 0.14 };
        var border = new SolidColorBrush(color) { Opacity = 0.9 };
        var pen = new Pen(border, 1, dashStyle: crossing ? new DashStyle([5, 3], 0) : null);
        var bounds = new Rect(
            Math.Min(start.X, current.X),
            Math.Min(start.Y, current.Y),
            Math.Abs(current.X - start.X),
            Math.Abs(current.Y - start.Y));
        context.DrawRectangle(fill, pen, bounds);
    }

    private bool AddEntity(
        EntityKind kind,
        List<CadPoint> points,
        double radius,
        string? text,
        double textHeight = 0)
    {
        var layer = Drawing!.Layers.FirstOrDefault(item => item.IsVisible && !item.IsLocked);
        if (layer is null) return false;
        Drawing.Entities.Add(new DrawingEntity
        {
            Kind = kind,
            LayerId = layer.Id,
            Points = points,
            Radius = radius,
            Text = text,
            TextHeight = textHeight
        });
        EntityCreated?.Invoke(this, new EntityCreatedEventArgs(Drawing.Entities[^1]));
        InvalidateVisual();
        return true;
    }

    private static void DrawObjectSnapMarker(DrawingContext context, Point point, ObjectSnapKind kind, IPen pen)
    {
        const double size = 7;
        switch (kind)
        {
            case ObjectSnapKind.Endpoint:
                context.DrawRectangle(null, pen, new Rect(point.X - size, point.Y - size, size * 2, size * 2));
                break;
            case ObjectSnapKind.Midpoint:
                context.DrawLine(pen, new Point(point.X, point.Y - size), new Point(point.X + size, point.Y));
                context.DrawLine(pen, new Point(point.X + size, point.Y), new Point(point.X, point.Y + size));
                context.DrawLine(pen, new Point(point.X, point.Y + size), new Point(point.X - size, point.Y));
                context.DrawLine(pen, new Point(point.X - size, point.Y), new Point(point.X, point.Y - size));
                break;
            case ObjectSnapKind.Center:
                context.DrawEllipse(null, pen, new Rect(point.X - size, point.Y - size, size * 2, size * 2));
                break;
            case ObjectSnapKind.Intersection:
                context.DrawLine(pen, new Point(point.X - size, point.Y - size), new Point(point.X + size, point.Y + size));
                context.DrawLine(pen, new Point(point.X - size, point.Y + size), new Point(point.X + size, point.Y - size));
                break;
            case ObjectSnapKind.Quadrant:
                context.DrawLine(pen, new Point(point.X - size, point.Y), new Point(point.X + size, point.Y));
                context.DrawLine(pen, new Point(point.X, point.Y - size), new Point(point.X, point.Y + size));
                break;
            case ObjectSnapKind.Nearest:
                context.DrawLine(pen, new Point(point.X - size, point.Y - 2), new Point(point.X + size, point.Y - 2));
                context.DrawLine(pen, new Point(point.X - size, point.Y + 2), new Point(point.X + size, point.Y + 2));
                break;
        }
    }

    private void DrawInteractionPreview(DrawingContext context, CadPoint anchor, CadPoint target)
    {
        if (ActiveTool is "Select" or "Text") return;
        var isTransform = Enum.TryParse<EntityTransformKind>(ActiveTool, out _);
        var brush = new SolidColorBrush(Color.Parse(isTransform ? "#F4B95E" : "#67D6AD")) { Opacity = 0.8 };
        var pen = new Pen(brush, 1.5, dashStyle: new DashStyle([6, 4], 0));
        var first = ToScreen(anchor);
        var second = ToScreen(target);
        DrawAlignmentGuides(context, first, isTransform, 0.4);
        DrawAlignmentGuides(context, second, isTransform, 0.75);

        switch (ActiveTool)
        {
            case "Arc":
                if (TryPendingArc(target, out var arc, out _))
                    DrawArc(context, pen, arc);
                else
                {
                    if (_arcStart is { } start) context.DrawLine(pen, ToScreen(start), first);
                    context.DrawLine(pen, first, second);
                }
                break;
            case "Circle":
                var radius = (_target?.Distance ?? EntityGeometry.Distance(anchor, target)) * (Layout?.Zoom ?? 1);
                context.DrawLine(pen, first, second);
                context.DrawEllipse(null, pen, new Rect(first.X - radius, first.Y - radius, radius * 2, radius * 2));
                break;
            case "Rectangle":
                var bounds = new Rect(first, second).Normalize();
                if (bounds.Width == 0 || bounds.Height == 0)
                    context.DrawLine(pen, first, second);
                else
                    context.DrawRectangle(null, pen, bounds);
                break;
            case "Line":
            case "Move":
            case "Copy":
            case "Rotate":
            case "Scale":
            case "Mirror":
                context.DrawLine(pen, first, second);
                break;
            case "Dimension":
                DrawDimension(context, pen, anchor, target, null);
                break;
        }
    }

    private void DrawPolylinePreview(DrawingContext context)
    {
        var brush = new SolidColorBrush(Color.Parse("#67D6AD")) { Opacity = 0.8 };
        var pen = new Pen(brush, 1.5, dashStyle: new DashStyle([6, 4], 0));
        var vertices = _polyline.Vertices;
        for (var index = 1; index < vertices.Count; index++)
            context.DrawLine(pen, ToScreen(vertices[index - 1]), ToScreen(vertices[index]));

        var anchor = ToScreen(vertices[^1]);
        DrawAlignmentGuides(context, anchor, false, 0.4);
        if (_target is not { Point: var preview } || preview == vertices[^1]) return;

        var target = ToScreen(preview);
        DrawAlignmentGuides(context, target, false, 0.75);
        context.DrawLine(pen, anchor, target);
    }

    private void DrawAlignmentGuides(DrawingContext context, Point point, bool isTransform, double opacity)
    {
        var brush = new SolidColorBrush(Color.Parse(isTransform ? "#9D783D" : "#347B66")) { Opacity = opacity };
        var pen = new Pen(brush, 1, dashStyle: new DashStyle([3, 5], 0));
        context.DrawLine(pen, new Point(0, point.Y), new Point(Bounds.Width, point.Y));
        context.DrawLine(pen, new Point(point.X, 0), new Point(point.X, Bounds.Height));
    }

    private void DrawGrid(DrawingContext context)
    {
        if (Layout?.ShowGrid != true || Layout.GridSpacing <= 0) return;
        var spacing = Layout.GridSpacing * Layout.Zoom;
        if (spacing < 4) return;
        var origin = ToScreen(new CadPoint(0, 0));
        var pen = new Pen(new SolidColorBrush(Color.Parse("#26303A")), 1);
        for (var x = origin.X % spacing; x < Bounds.Width; x += spacing) context.DrawLine(pen, new Point(x, 0), new Point(x, Bounds.Height));
        for (var y = origin.Y % spacing; y < Bounds.Height; y += spacing) context.DrawLine(pen, new Point(0, y), new Point(Bounds.Width, y));
    }

    private void DrawEntity(
        DrawingContext context,
        DrawingEntity entity,
        DrawingLayer layer,
        bool isSelected,
        bool isHovered,
        bool isSelectionPreview)
    {
        var brush = ParseBrush(layer.Color, "#E8EDF2");
        brush.Opacity = Math.Clamp(layer.Opacity, 0, 1);
        var thickness = Layout?.ShowLineWeights == false ? 1 : Math.Max(1, layer.LineWeightMm * 3 * (Layout?.Zoom ?? 1));
        var dash = layer.LineType switch
        {
            CadLineType.Dashed => new DashStyle([8, 5], 0),
            CadLineType.Dotted => new DashStyle([1, 4], 0),
            CadLineType.DashDot => new DashStyle([8, 4, 1, 4], 0),
            CadLineType.Center => new DashStyle([12, 4, 2, 4], 0),
            _ => null
        };
        var pen = isSelectionPreview
            ? new Pen(new SolidColorBrush(Color.Parse(
                _selectionDragStart is { } start && _selectionDragCurrent is { } current &&
                ViewportSelectionBehavior.IsCrossing(start.X, current.X)
                    ? "#53C878"
                    : "#4C8DFF")), thickness + 3)
            : isSelected
                ? new Pen(new SolidColorBrush(Color.Parse("#65D6FF")), thickness + 2)
            : isHovered
                ? new Pen(new SolidColorBrush(Color.Parse("#67D6AD")), thickness + 2)
                : new Pen(brush, thickness, dashStyle: dash);
        if (entity.Points.Count == 0) return;
        var first = ToScreen(entity.Points[0]);
        var second = entity.Points.Count > 1 ? ToScreen(entity.Points[1]) : first;

        switch (entity.Kind)
        {
            case EntityKind.Arc when entity.Points.Count > 2 &&
                                     ArcGeometry.TryCreate(entity.Points[0], entity.Points[1], entity.Points[2], out var arc):
                DrawArc(context, pen, arc);
                break;
            case EntityKind.Circle:
                var r = entity.Radius * (Layout?.Zoom ?? 1);
                context.DrawEllipse(null, pen, new Rect(first.X - r, first.Y - r, r * 2, r * 2));
                break;
            case EntityKind.Rectangle:
                DrawClosedPolyline(context, pen, CadRectangleGeometry.Corners(entity.Points));
                break;
            case EntityKind.Polyline:
                for (var index = 1; index < entity.Points.Count; index++)
                    context.DrawLine(pen, ToScreen(entity.Points[index - 1]), ToScreen(entity.Points[index]));
                break;
            case EntityKind.Text:
                DrawTextEntity(context, pen.Brush ?? brush, entity);
                break;
            case EntityKind.Dimension when entity.Points.Count > 1:
                DrawDimension(context, pen, entity.Points[0], entity.Points[1], entity.Text);
                break;
            default:
                context.DrawLine(pen, first, second);
                break;
        }

        if (isSelected)
        {
            IReadOnlyList<CadPoint> grips = entity.Kind == EntityKind.Rectangle
                ? CadRectangleGeometry.Corners(entity.Points)
                : entity.Points;
            foreach (var grip in grips)
            {
                var screenPoint = ToScreen(grip);
                context.FillRectangle(Brushes.White, new Rect(screenPoint.X - 3, screenPoint.Y - 3, 6, 6));
                context.DrawRectangle(new Pen(new SolidColorBrush(Color.Parse("#167FA4")), 1), new Rect(screenPoint.X - 3, screenPoint.Y - 3, 6, 6));
            }
        }
    }

    private void DrawClosedPolyline(DrawingContext context, Pen pen, IReadOnlyList<CadPoint> points)
    {
        for (var index = 0; index < points.Count; index++)
            context.DrawLine(pen, ToScreen(points[index]), ToScreen(points[(index + 1) % points.Count]));
    }

    private void DrawArc(DrawingContext context, Pen pen, CadArc arc)
    {
        var radius = arc.Radius * (Layout?.Zoom ?? 1);
        var direction = arc.SweepAngle > 0 ? SweepDirection.CounterClockwise : SweepDirection.Clockwise;
        // Stroke the entire arc once so thick lines have no seams and dashes keep their phase.
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.BeginFigure(ToScreen(arc.Start), false);
            path.ArcTo(ToScreen(arc.End), new Size(radius, radius), 0, Math.Abs(arc.SweepAngle) > Math.PI, direction);
            path.EndFigure(false);
        }
        context.DrawGeometry(null, pen, geometry);
    }

    private void DrawTextEntity(DrawingContext context, IBrush brush, DrawingEntity entity)
    {
        if (entity.Points.Count == 0) return;
        var content = string.IsNullOrWhiteSpace(entity.Text) ? "Text" : entity.Text;
        var fontSize = TextGeometry.Height(entity) * Math.Max(0.001, Layout?.Zoom ?? 1);
        if (fontSize < 0.5) return;

        var text = new FormattedText(
            content,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface("Inter", FontStyle.Normal, FontWeight.Normal, FontStretch.Normal),
            Math.Min(fontSize, 2048),
            brush);
        var insertion = ToScreen(entity.Points[0]);
        var origin = new Point(insertion.X, insertion.Y - text.Height);
        var radians = -TextGeometry.NormalizeDegrees(entity.TextRotationDegrees) * Math.PI / 180;
        using (context.PushTransform(Matrix.CreateRotation(radians, insertion)))
            context.DrawText(text, origin);
    }

    private void DrawDimension(
        DrawingContext context,
        Pen pen,
        CadPoint start,
        CadPoint end,
        string? textOverride)
    {
        if (!DimensionGeometry.TryCreate(start, end, out var dimension)) return;

        var first = ToScreen(start);
        var second = ToScreen(end);
        var dx = second.X - first.X;
        var dy = second.Y - first.Y;
        var screenLength = Math.Sqrt(dx * dx + dy * dy);
        if (screenLength < 0.01) return;

        var direction = new Point(dx / screenLength, dy / screenLength);
        var normal = new Point(-direction.Y, direction.X);
        var arrowLength = Math.Min(9, screenLength / 3);
        var arrowWidth = Math.Min(4, screenLength / 6);
        const double witnessLength = 5;

        context.DrawLine(pen, first, second);
        DrawWitnessLine(context, pen, first, normal, witnessLength);
        DrawWitnessLine(context, pen, second, normal, witnessLength);
        DrawArrowhead(context, pen, first, direction, normal, arrowLength, arrowWidth);
        DrawArrowhead(context, pen, second, new Point(-direction.X, -direction.Y), normal, arrowLength, arrowWidth);

        var label = string.IsNullOrWhiteSpace(textOverride)
            ? DimensionGeometry.Label(dimension, Drawing?.Units ?? DrawingUnits.Millimeters)
            : textOverride;
        DrawDimensionLabel(context, pen.Brush ?? Brushes.White, label, first, second, normal);
    }

    private static void DrawWitnessLine(
        DrawingContext context,
        Pen pen,
        Point point,
        Point normal,
        double length)
    {
        context.DrawLine(
            pen,
            new Point(point.X - normal.X * length, point.Y - normal.Y * length),
            new Point(point.X + normal.X * length, point.Y + normal.Y * length));
    }

    private static void DrawArrowhead(
        DrawingContext context,
        Pen pen,
        Point tip,
        Point direction,
        Point normal,
        double length,
        double width)
    {
        var basePoint = new Point(tip.X + direction.X * length, tip.Y + direction.Y * length);
        context.DrawLine(pen, tip, new Point(basePoint.X + normal.X * width, basePoint.Y + normal.Y * width));
        context.DrawLine(pen, tip, new Point(basePoint.X - normal.X * width, basePoint.Y - normal.Y * width));
    }

    private void DrawDimensionLabel(
        DrawingContext context,
        IBrush brush,
        string label,
        Point first,
        Point second,
        Point normal)
    {
        if (normal.Y > 0 || Math.Abs(normal.Y) < 1e-9 && normal.X > 0)
            normal = new Point(-normal.X, -normal.Y);

        var text = new FormattedText(
            label,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface("Inter", FontStyle.Normal, FontWeight.SemiBold, FontStretch.Normal),
            11,
            brush);
        var midpoint = new Point((first.X + second.X) / 2, (first.Y + second.Y) / 2);
        var center = new Point(midpoint.X + normal.X * 12, midpoint.Y + normal.Y * 12);
        var origin = new Point(center.X - text.Width / 2, center.Y - text.Height / 2);
        var background = ParseBrush(Layout?.BackgroundColor, "#101419");
        background.Opacity = 0.92;
        context.FillRectangle(background, new Rect(origin.X - 3, origin.Y - 1, text.Width + 6, text.Height + 2));
        context.DrawText(text, origin);
    }

    private Point ToScreen(CadPoint point)
    {
        var zoom = Layout?.Zoom ?? 1;
        var pan = Layout?.Pan ?? default;
        return new Point(Bounds.Width / 2 + (point.X + pan.X) * zoom, Bounds.Height / 2 - (point.Y + pan.Y) * zoom);
    }

    private CadPoint ToWorld(Point point)
    {
        var zoom = Math.Max(0.001, Layout?.Zoom ?? 1);
        var pan = Layout?.Pan ?? default;
        return new CadPoint((point.X - Bounds.Width / 2) / zoom - pan.X, -(point.Y - Bounds.Height / 2) / zoom - pan.Y);
    }

    private static SolidColorBrush ParseBrush(string? value, string fallback)
    {
        try { return new SolidColorBrush(Color.Parse(value ?? fallback)); }
        catch (FormatException) { return new SolidColorBrush(Color.Parse(fallback)); }
    }

    private static string FormatPoint(CadPoint point) =>
        FormattableString.Invariant($"{point.X:0.###;-0.###;0},{point.Y:0.###;-0.###;0}");
}

public sealed record CoordinateSubmissionResult(bool Success, bool Completed, string Message)
{
    public static CoordinateSubmissionResult Failure(string message) => new(false, false, message);
    public static CoordinateSubmissionResult Accepted(string message) => new(true, false, message);
    public static CoordinateSubmissionResult CompletedInput(string message) => new(true, true, message);
}

public sealed class EntityCreatedEventArgs(DrawingEntity entity) : EventArgs
{
    public DrawingEntity Entity { get; } = entity;
}

public sealed class EntitySelectionChangedEventArgs(IReadOnlyCollection<Guid> entityIds) : EventArgs
{
    public IReadOnlyCollection<Guid> EntityIds { get; } = entityIds;
}

public sealed class EntityTransformRequestedEventArgs(
    EntityTransformKind kind,
    IReadOnlyCollection<Guid> entityIds,
    CadPoint reference,
    CadPoint target) : EventArgs
{
    public EntityTransformKind Kind { get; } = kind;
    public IReadOnlyCollection<Guid> EntityIds { get; } = entityIds;
    public CadPoint Reference { get; } = reference;
    public CadPoint Target { get; } = target;
}
