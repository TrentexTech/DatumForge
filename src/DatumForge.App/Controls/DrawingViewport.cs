using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport : Control
{
    public event EventHandler<EntityCreatedEventArgs>? EntityCreated;
    public event EventHandler<EntitySelectionChangedEventArgs>? SelectionChanged;
    public event EventHandler<EntityTransformRequestedEventArgs>? TransformRequested;
    public event EventHandler? ViewChanged;
    public event EventHandler? InteractionCancelled;
    public event EventHandler? SelectToolRequested;
    public event EventHandler? TextEntryRequested;
    internal event Action? TextEntryLayoutChanged;
    internal Rect? TextEntrySpan
    {
        get
        {
            if (Engine.TextInsertion is not { } insertion) return null;
            var point = ToScreen(insertion);
            var height = ActiveTool == "Text" ? Engine.LetterHeight * Engine.LineHeightInEms * EffectiveZoom : 0;
            var bottom = point.Y + TextGeometry.DistanceBelowAnchor(Engine.VerticalAlignment, height);
            return new Rect(point.X, bottom - height, 0, height);
        }
    }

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
    public static readonly StyledProperty<IReadOnlyList<DrawingEntity>?> PropertyPreviewProperty =
        AvaloniaProperty.Register<DrawingViewport, IReadOnlyList<DrawingEntity>?>(nameof(PropertyPreview));
    public IReadOnlyList<DrawingEntity>? PropertyPreview
    {
        get => GetValue(PropertyPreviewProperty);
        set => SetValue(PropertyPreviewProperty, value);
    }
    public static readonly StyledProperty<int> LayerStyleRevisionProperty =
        AvaloniaProperty.Register<DrawingViewport, int>(nameof(LayerStyleRevision));
    public static readonly StyledProperty<int> LayoutRevisionProperty =
        AvaloniaProperty.Register<DrawingViewport, int>(nameof(LayoutRevision));
    public static readonly DirectProperty<DrawingViewport, string> CursorPositionTextProperty =
        AvaloniaProperty.RegisterDirect<DrawingViewport, string>(
            nameof(CursorPositionText),
            control => control.CursorPositionText);
    public static readonly DirectProperty<DrawingViewport, bool> HasPointTargetProperty =
        AvaloniaProperty.RegisterDirect<DrawingViewport, bool>(nameof(HasPointTarget), control => control.HasPointTarget);

    // Standalone controls own a session. Hosted views use the same session as the ribbon.
    public static readonly StyledProperty<DrawingCommandEngine?> CommandEngineProperty =
        AvaloniaProperty.Register<DrawingViewport, DrawingCommandEngine?>(nameof(CommandEngine));
    public DrawingCommandEngine? CommandEngine { get => GetValue(CommandEngineProperty); set => SetValue(CommandEngineProperty, value); }
    private readonly DrawingCommandEngine _localEngine = new();
    public bool NavigationOnly { get; set; }

    internal void FitPreview(IReadOnlyCollection<Guid> ids)
    {
        _localEngine.SetSelection(ids);
        if (Navigate("ZoomSelection") != null) Navigate("ZoomAll");
        _localEngine.SetSelection([]);
    }
    private DrawingCommandEngine Engine => CommandEngine ?? _localEngine;
    // The pivot counts as pending input, but is not the reference for an angle yet.
    private CadPoint? _anchor => _grip?.Reference ?? (Engine.PickingPivotReference ? null : Engine.Anchor);
    private CadPoint? TrackingOrigin => Engine.UsesPickedPivot ? _pivot : _anchor;
    private CadPoint? _arcStart => Engine.ArcStart;
    private PointerTarget? _target;
    private (DrawingEntity First, DrawingEntity Second)? _splitPreview;
    private TrimPreview? _trimPreview;
    private ExtendPreview? _extendPreview;
    private DrawingEntity? _offsetPreview;
    private FilletPreview? _filletPreview;
    private ChamferPreview? _chamferPreview;
    private IReadOnlyList<DrawingEntity>? _arrayPreview;
    private IReadOnlyList<DrawingEntity>? _stretchPreview;
    private string? _pathError;
    private string? _constructionError;
    private CadPoint? _pivot => Engine.Pivot;
    private Point? _lastPointerPosition;
    private Point? _lastPanPosition;
    private string _cursorPositionText = ViewportCoordinateDisplay.Format(null);
    private DrawingSpatialIndex? _spatialIndex;

    // Keep the direct scan for small drawings. All viewport queries share the same tree.
    private DrawingSpatialIndex? SpatialIndex => Drawing is { Entities.Count: >= 128 }
        ? _spatialIndex ??= new DrawingSpatialIndex(RenderPadding, MeasureLettering)
        : null;

    static DrawingViewport()
    {
        AffectsRender<DrawingViewport>(DrawingProperty, LayoutProperty, ActiveToolProperty, ArcOrderProperty,
            RevisionTokenProperty, LayerStyleRevisionProperty, LayoutRevisionProperty, PropertyPreviewProperty);
        DrawingProperty.Changed.AddClassHandler<DrawingViewport>((control, _) => control.RefreshDrawing());
        LayoutProperty.Changed.AddClassHandler<DrawingViewport>((control, _) =>
        {
            control.CancelZoomWindow();
            control._lastPanPosition = null;
            control.EndGrip();
            control.RefreshLayout();
        });
        LayoutRevisionProperty.Changed.AddClassHandler<DrawingViewport>((control, _) => control.RefreshLayout());
        LayerStyleRevisionProperty.Changed.AddClassHandler<DrawingViewport>((control, _) => control.RefreshPointerFeedback());
        BoundsProperty.Changed.AddClassHandler<DrawingViewport>((control, _) => control.RefreshPointerFeedback());
        RevisionTokenProperty.Changed.AddClassHandler<DrawingViewport>((control, _) => control.RefreshFromModel());
        PropertyPreviewProperty.Changed.AddClassHandler<DrawingViewport>((control, _) =>
        {
            if (control.PropertyPreview is { Count: > 0 }) control.EndGrip();
            if (control.IsSelectingObjects) control.RefreshPointerFeedback();
        });
        ActiveToolProperty.Changed.AddClassHandler<DrawingViewport>((control, change) => control.ChangeActiveTool(change.OldValue as string));
        ArcOrderProperty.Changed.AddClassHandler<DrawingViewport>((control, _) => control._localEngine.ArcOrder = control.ArcOrder);
        CommandTextProperty.Changed.AddClassHandler<DrawingViewport>((control, _) =>
        {
            if (control.IsAwaitingTextEntry) control.InvalidateVisual();
            if (control.MeasurementLabel is null && control._hotGrip is null && !control.Engine.IsPlacingDraft) return;
            control.RefreshPointerFeedback();
            control.InvalidateVisual();
        });
    }

    public DrawingDocument? Drawing { get => GetValue(DrawingProperty); set => SetValue(DrawingProperty, value); }
    public LayoutDefinition? Layout { get => GetValue(LayoutProperty); set => SetValue(LayoutProperty, value); }
    public string ActiveTool { get => GetValue(ActiveToolProperty); set => SetValue(ActiveToolProperty, value); }
    public ArcPointOrder ArcOrder { get => GetValue(ArcOrderProperty); set => SetValue(ArcOrderProperty, value); }
    public int RevisionToken { get => GetValue(RevisionTokenProperty); set => SetValue(RevisionTokenProperty, value); }
    public int LayerStyleRevision { get => GetValue(LayerStyleRevisionProperty); set => SetValue(LayerStyleRevisionProperty, value); }
    public int LayoutRevision { get => GetValue(LayoutRevisionProperty); set => SetValue(LayoutRevisionProperty, value); }
    public bool IsAwaitingTextEntry => Engine.IsAwaitingText;
    public bool HasPointTarget => _target is not null;
    public string CursorPositionText
    {
        get => _cursorPositionText;
        private set => SetAndRaise(CursorPositionTextProperty, ref _cursorPositionText, value);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var pointer = e.GetCurrentPoint(this);
        _pointerModifiers = e.KeyModifiers;
        _lastPointerPosition = pointer.Position;
        var properties = pointer.Properties;
        if (_zoomWindow)
        {
            if (properties.IsRightButtonPressed) CancelZoomWindow();
            else if (properties.IsLeftButtonPressed && _zoomPointer is null)
            {
                _zoomStart = pointer.Position;
                _zoomPointer = e.Pointer;
                e.Pointer.Capture(this);
                UpdateCursor();
                InvalidateVisual();
            }
            e.Handled = true;
            return;
        }
        if (_grip is not null && properties.IsRightButtonPressed)
        {
            EndGrip();
            e.Handled = true;
            return;
        }
        if (_gripPointer is not null) return;
        if (Layout is not null && properties.IsMiddleButtonPressed)
        {
            if (e.ClickCount == 2)
            {
                RequestNavigation("ZoomAll");
                e.Handled = true;
                return;
            }
            _lastPanPosition = _lastPointerPosition;
            _panStart = CurrentView;
            RefreshPointerFeedback();
            InvalidateVisual();
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        if (Drawing is null || NavigationOnly) return;
        if (Engine.IsSelectingTargets)
        {
            if (properties.IsRightButtonPressed && _selectionDrag is null) SubmitCoordinate("");
            else if (properties.IsLeftButtonPressed) BeginSelectionDrag(pointer.Position, e.KeyModifiers, e.Pointer);
            e.Handled = true;
            return;
        }
        if (ActiveTool == "Select")
        {
            if (!properties.IsLeftButtonPressed) return;
            if (_grip is not null) PlaceGrip(pointer.Position);
            else if (e.KeyModifiers != KeyModifiers.None || !BeginGrip(pointer.Position, e.Pointer))
                BeginSelectionDrag(pointer.Position, e.KeyModifiers, e.Pointer);
            e.Handled = true;
            return;
        }

        if (NeedsEditableLayer)
        {
            RefreshPointerFeedback();
            e.Handled = true;
            return;
        }

        if (ActiveTool is "Polyline" or "Spline" && properties.IsRightButtonPressed)
        {
            FinishPolyline();
            e.Handled = true;
            return;
        }

        if (!properties.IsLeftButtonPressed) return;
        if (EditingMeasurement || HasPlacementInput)
        {
            var result = SubmitCoordinate(CommandText);
            if (PickingSide && result.Success) ProcessInputPoint(ToWorld(pointer.Position));
            e.Handled = true;
            return;
        }
        if (ActiveTool is "Polyline" or "Spline" && e.ClickCount > 1)
        {
            FinishPolyline();
            e.Handled = true;
            return;
        }

        var target = ResolvePointerPoint(ToWorld(pointer.Position));
        if (Engine.PickingAngleLine) ProcessResult(Engine.SubmitAngleLine(target.DimensionSource));
        else if (target.DimensionSource is { } source) ProcessResult(Engine.SubmitDimensionCurve(source));
        else ProcessInputPoint(target.Point);
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        _pointerModifiers = e.KeyModifiers;
        // Resume keyboard entry without a click that would place the next point.
        if ((MeasurementLabel is not null || Engine.IsPlacingDraft) && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Visual focused
            && (focused.FindAncestorOfType<DrawingAidsBar>() is not null
                || focused.FindAncestorOfType<LayersPanel>() is not null || focused.Classes.Contains("drawing-aid")))
            Focus();
        _lastPointerPosition = e.GetPosition(this);
        RefreshPointerFeedback();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _pointerModifiers = e.KeyModifiers;
        _lastPointerPosition = e.GetPosition(this);
        if (_zoomWindow)
        {
            RefreshPointerFeedback();
            e.Handled = true;
            return;
        }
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
            }

            e.Handled = true;
            return;
        }

        if (!Engine.IsSelectingTargets) AcquireSnapGuide(ToWorld(_lastPointerPosition.Value));
        RefreshPointerFeedback();
        if (_selectionDrag is not null || _grip is not null) e.Handled = true;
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
        _pointerModifiers = e.KeyModifiers;
        if (_zoomPointer == e.Pointer && e.InitialPressMouseButton == MouseButton.Left)
        {
            _lastPointerPosition = e.GetPosition(this);
            FinishZoomWindow(_lastPointerPosition.Value);
            e.Handled = true;
            return;
        }
        if (_gripPointer == e.Pointer && e.InitialPressMouseButton == MouseButton.Left)
        {
            var position = e.GetPosition(this);
            ReleaseGripPointer();
            // A click arms the handle for a second pick or keyboard input.
            if (!new Rect(Bounds.Size).Contains(position)) EndGrip();
            else if (!AtGripPress(position)) PlaceGrip(position);
            else _gripPress = null;
            e.Handled = true;
            return;
        }
        if (_selectionDrag is { } drag && e.InitialPressMouseButton == MouseButton.Left)
        {
            _lastPointerPosition = e.GetPosition(this);
            CompleteSelectionDrag(drag, _lastPointerPosition.Value);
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
        if (_zoomPointer is not null) CancelZoomWindow();
        if (_gripPointer is not null) EndGrip();
        if (_selectionDrag is { } drag) EndSelectionDrag(drag);
        if (_lastPanPosition is null) return;
        if (EndPanning()) ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    private bool EndPanning()
    {
        var changed = Layout is not null && CurrentView != _panStart;
        if (changed) History.Record(_panStart);
        _lastPanPosition = null;
        RefreshPointerFeedback();
        return changed;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Layout is null || e.Delta.Y == 0 || _zoomPointer is not null) return;
        var pointer = e.GetPosition(this);
        _pointerModifiers = e.KeyModifiers;
        _lastPointerPosition = pointer;
        var view = ViewportNavigation.ZoomAt(
            Layout.Pan,
            Layout.Zoom,
            e.Delta.Y,
            pointer.X,
            pointer.Y,
            Bounds.Width,
            Bounds.Height);
        if (_lastPanPosition is null) ApplyView(view, wheel: true);
        else
        {
            (Layout.Zoom, Layout.Pan) = view;
            InvalidateVisual();
        }
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (NavigationOnly) return;
        if (e.Handled) return;
        if (_zoomWindow && e.Key == Key.Escape)
        {
            CancelZoomWindow();
            e.Handled = true;
            return;
        }
        if (HandleViewKey(e) || _zoomWindow || HandleSelectionKey(e))
        {
            e.Handled = true;
            return;
        }
        if (Engine.IsSelectingTargets && e.Key is Key.Enter or Key.Space && e.KeyModifiers == KeyModifiers.None)
        {
            if (_selectionDrag is null) SubmitCoordinate("");
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.None && ActiveTool == "Select" &&
            Engine.LastTool is not null && _grip is null && _selectionDrag is null && _lastPanPosition is null &&
            string.IsNullOrWhiteSpace(CommandText))
        {
            ProcessResult(Engine.RepeatLastTool());
            e.Handled = true;
            return;
        }
        if (HandleMeasurementKey(e))
        {
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Enter && (Engine.ContinuingDimension || Engine.DimensionEnd is not null || Engine.PlacingAngle ||
            DrawingCommands.IsRadialDimension(Engine.Tool) && _anchor is not null))
        {
            SubmitCoordinate("");
            e.Handled = true;
            return;
        }
        if (ActiveTool is "Polyline" or "Spline" or "Bezier" && Engine.Vertices.Count > 0 && string.IsNullOrWhiteSpace(CommandText))
        {
            if (e.Key == Key.Back && e.KeyModifiers == KeyModifiers.None)
            {
                RemoveLastPolylineVertex();
                e.Handled = true;
            }
            else if (ActiveTool != "Bezier" && e.Key == Key.Enter && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Control)
            {
                if (e.KeyModifiers == KeyModifiers.Control) ClosePolyline();
                else FinishPolyline();
                e.Handled = true;
            }
        }
        if (e.Key == Key.Escape && HandleEscape()) e.Handled = true;
    }

    public bool HandleEscape()
    {
        if (_zoomWindow)
        {
            CancelZoomWindow();
            return true;
        }
        if (_grip is not null)
        {
            EndGrip();
            return true;
        }
        if (Engine.IsPlacingDraft)
        {
            SetCurrentValue(CommandTextProperty, string.Empty);
            ProcessResult(Engine.Execute(DrawingCommand.Select));
            return true;
        }
        if (EditingMeasurement)
        {
            ClearMeasurement();
            return true;
        }

        if (_selectionDrag is { } drag)
        {
            EndSelectionDrag(drag);
            return true;
        }

        if (Engine.IsSelectingTargets)
        {
            ProcessResult(Engine.CancelTargetSelection());
            return true;
        }

        switch (ViewportEscapeBehavior.Decide(Drawing is not null, Engine.HasPendingInput, ActiveTool))
        {
            case ViewportEscapeAction.CancelInteraction:
                Engine.Cancel();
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

    private void ResetInteraction(string? previousTool = null)
    {
        CancelZoomWindow();
        if (_selectionDrag is { } drag) EndSelectionDrag(drag);
        EndGrip();
        _hotGrip = null;
        _snapGuide = null;
        ClearMeasurement(previousTool);
        _hoveredEntity = null;
        InvalidateVisual();
    }

    private void ChangeActiveTool(string? previousTool)
    {
        if (previousTool is "Gear" or "Hole")
        {
            _gearPath = null;
            SetCurrentValue(CommandTextProperty, string.Empty);
        }
        _toolBadge = CreateToolBadge(ActiveTool);
        ResetInteraction(previousTool);
        if (CommandEngine is null)
        {
            if (ActiveTool is "Erase" or "Join" or "Explode" && DrawingCommands.TryResolve(ActiveTool, out var edit))
            {
                if (_localEngine.Tool != edit) ProcessResult(_localEngine.Execute(edit));
            }
            else if (DrawingCommands.TryResolveTool(ActiveTool, out var command))
                _localEngine.Execute(command);
        }
        RefreshPointerFeedback();
    }

    private void RefreshDrawing()
    {
        ResetInteraction();
        Lettering = new(Drawing?.LetteringFont ?? FontFamilyName.DrawingDefault);
        _letteringMetrics.Clear();
        _annotationMetrics.Clear();
        _annotationCache.Clear();
        if (CommandEngine is null)
        {
            _localEngine.SetDrawing(Drawing);
            if (Application.Current is not null) Lettering.ApplyTo(_localEngine);
            _localEngine.Layout = Layout;
            if (DrawingCommands.TryResolveTool(ActiveTool, out var command)) _localEngine.Execute(command);
        }
        RefreshFromModel();
    }

    private void RefreshFromModel()
    {
        EndGrip();
        _snapGuide = null;
        _spatialIndex?.OnDrawingChanged(Drawing);
        if (CommandEngine is null) ClearSelection();
        RefreshPointerFeedback();
    }

    private void RefreshLayout()
    {
        _localEngine.Layout = Layout;
        _snapGuide = null;
        RefreshPointerFeedback();
    }

    private void RefreshPointerFeedback()
    {
        TextEntryLayoutChanged?.Invoke();
        CadPoint? raw = _lastPointerPosition is { } pointer ? ToWorld(pointer) : null;
        var previous = _target;
        var previousGrip = _hotGrip;
        UpdatePointerTarget(raw);
        CursorPositionText = ViewportCoordinateDisplay.Format(_target?.Point ?? raw);
        UpdateCursor();
        if (previous.HasValue != HasPointTarget)
            RaisePropertyChanged(HasPointTargetProperty, previous.HasValue, HasPointTarget);
        if (_zoomWindow || Engine.IsSelectingTargets || previousGrip != _hotGrip || previous is not null || _target is not null)
            InvalidateVisual();
    }

    private DrawingEntity[] _holePreview = [];

    private void UpdatePointerTarget(CadPoint? raw)
    {
        _hoveredVertices = [];
        _target = null;
        _measurementError = null;
        _gripError = null;
        _gripPreview = null;
        _hotGrip = null;
        if (_zoomWindow)
        {
            _hoveredEntity = null;
            return;
        }
        if (ActiveTool == "Rectangle" && _lastPanPosition is null)
            _rectanglePointer = _anchor is null ? null : raw ?? _rectanglePointer;
        if (EditingMeasurement && !PickingSide && Drawing is not null && _lastPanPosition is null)
            _target = PreviewMeasurement(CommandText!, raw, out _measurementError);
        else if (HasPlacementInput && _lastPanPosition is null &&
            CoordinateParser.TryResolve(CommandText, _anchor ?? Engine.PlacementCenter, out var typed, out _))
            _target = new(typed, "Typed");
        if (_target is null && raw is { } point && Drawing is not null && _lastPanPosition is null)
        {
            if (_selectionDrag is { } drag && _lastPointerPosition is { } current)
                UpdateSelectionWindowPreview(drag, current);
            else if (_grip is { } edit)
                _target = _lastPointerPosition is { } mouse && AtGripPress(mouse)
                    ? new(edit.Grip.Position, "Grip") : ResolvePointerPoint(point);
            else if (IsSelectingObjects)
            {
                if (!Engine.IsSelectingTargets) _hotGrip = HitGrip(point);
                UpdateSelectionPreview(point);
            }
            else _target = ResolvePointerPoint(point);
        }
        else if (_hoveredEntity is not null)
        {
            _hoveredEntity = null;
            InvalidateVisual();
        }

        if (_grip is { } grip && _target is { } destination && _measurementError is null)
            _gripPreview = grip.Preview(destination.Point, out _gripError, grip.IsRadius ? destination.Distance : null);
        _pathError = null;
        _splitPreview = ActiveTool == "Split" && _target is { } split
            ? Engine.PreviewSplit(split.Point, out _pathError) : null;
        _trimPreview = ActiveTool == "Trim" && _target is { } trim
            ? Engine.PreviewTrim(trim.Point, out _pathError) : null;
        _extendPreview = ActiveTool == "Extend" && _target is { } extend
            ? Engine.PreviewExtend(extend.Point, out _pathError) : null;
        _offsetPreview = ActiveTool == "Offset" && _target is { } side
            ? Engine.PreviewOffset(side.Point, out _pathError, SideMeasurement) : null;
        _filletPreview = ActiveTool == "Fillet" && _target is { } corner
            ? Engine.PreviewFillet(corner.Point, out _pathError, SideMeasurement) : null;
        _chamferPreview = ActiveTool == "Chamfer" && _target is { } bevel
            ? Engine.PreviewChamfer(bevel.Point, out _pathError, ChamferInput) : null;
        _arrayPreview = ActiveTool == "Array" && _measurementError is null && _target is { } placement
            ? Engine.PreviewArray(placement.Point, out _pathError) : null;
        _stretchPreview = ActiveTool == "Stretch" && _measurementError is null && _target is { } destinationPoint
            ? Engine.PreviewStretch(destinationPoint.Point, out _pathError) : null;
        _constructionError = _target is { } candidate && _grip is null && _measurementError is null
            ? Engine.ConstructionPointProblem(candidate.Point, candidate.DimensionSource, candidate.Distance) : null;
        _holePreview = Engine.IsPlacingHole && _constructionError is null
            ? Engine.PreviewHole(_target?.Point, out _constructionError) : [];
    }

    private readonly record struct DirectionSnap(CadPoint Point, string Mode, ObjectSnapKind? ObjectKind);

    private readonly record struct PointerTarget(
        CadPoint Point, string Mode, ObjectSnapKind? ObjectKind = null,
        double? Distance = null, DirectionSnap? Direction = null, string? AngleText = null, DrawingEntity? DimensionSource = null,
        double? TransformValue = null);

    private PointerTarget ResolvePointerPoint(CadPoint point, bool forDistance = false, bool track = true)
    {
        if (Engine.PickingAngleLine)
            return Engine.FindDimensionLine(point, 12 / EffectiveZoom, SpatialIndex) is { } line
                ? new(line.Point, "Line", ObjectSnapKind.Nearest, DimensionSource: line.Source)
                : new(point, "Pick line");
        if (DrawingCommands.IsRadialDimension(Engine.Tool))
        {
            if (_anchor is null)
                return Engine.FindDimensionCurve(point, 12 / EffectiveZoom, SpatialIndex) is { } curve
                    ? new(curve.Point, curve.Source.Kind.ToString(), ObjectSnapKind.Nearest, DimensionSource: curve.Source)
                    : new(point, "Pick curve");
            var placement = ResolveSnappedPoint(point, forDistance, track);
            return Engine.TryPendingRadialDimension(placement.Point, out _, out var label) && label != placement.Point
                ? new(label, "Arc endpoint") : placement;
        }
        // Grid and object snaps must not pull the side pick onto the source.
        if (ActiveTool == "Offset") return new(point, "Side");
        if (ActiveTool is "Fillet" or "Chamfer") return new(point, "Corner");
        // Pick along the selected object without a grid or nearby snap changing the chosen side.
        if (ActiveTool == "Extend")
            return Engine.ProjectExtendPoint(point, 12 / EffectiveZoom) is { } location
                ? new(location, "Extend", ObjectSnapKind.Nearest)
                : new(point, "Off object");
        if (ActiveTool == "Trim")
            return Engine.ProjectTrimPoint(point, 12 / EffectiveZoom) is { } pick
                ? new(pick, "Trim", ObjectSnapKind.Nearest)
                : new(point, "Off object");
        // A grid cell needs both components. The ellipse already constrains its second axis.
        var cell = ActiveTool == "Array" && Engine.Pattern.Mode == ArrayMode.Rectangular;
        var target = ResolveSnappedPoint(point, forDistance, track && !cell && Engine.EllipseAxis is null);
        if (Engine.ArcEllipse is { } oval && target.Point != oval.Center)
        {
            var projected = oval.PointAt(oval.Parameter(target.Point));
            return EntityGeometry.Distance(projected, target.Point) < 1e-8
                ? target with { Point = projected } : new(projected, "On ellipse");
        }
        if (ActiveTool != "Split") return target;
        // A snap to a nearby object or an off-path grid point cannot move the cut off the selection.
        var aperture = 12 / EffectiveZoom;
        if (EntityGeometry.Distance(target.Point, point) <= aperture &&
            Engine.ProjectSplitPoint(target.Point) is { } snapped)
            return target with { Point = snapped };
        return Engine.ProjectSplitPoint(point, aperture) is { } nearest
            ? new(nearest, "On object", ObjectSnapKind.Nearest)
            : new(point, "Off object");
    }

    private PointerTarget ResolveSnappedPoint(CadPoint point, bool forDistance, bool track)
    {
        if (Layout is not { SnappingAidsEnabled: true } layout) return new(point, "Free");

        var snap = layout.SnapToObjects && Drawing is not null
            ? ObjectSnapper.FindNearest(
                Drawing,
                point,
                12 / EffectiveZoom,
                layout.ObjectSnaps,
                SpatialIndex,
                TrackingOrigin,
                _snapGuide, _grip?.Grip.EntityId)
            : null;
        if (snap is not null && (!forDistance || snap.Point != _anchor))
            return new(snap.Point, snap.Kind.ToString(), snap.Kind);
        var spacing = !forDistance && layout.SnapToGrid ? layout.GridSpacing : 0;
        if (spacing > 0) point = TrackingConstraints.ApplyGrid(point, spacing);

        if (track && !Engine.PlacingAngle && Engine.DimensionEnd is null && TrackingOrigin is { } anchor)
        {
            if (layout.OrthographicTracking)
            {
                var mode = layout.TrackingPlane == OrthoPlane.Standard ? "Ortho" : $"Iso {layout.TrackingPlane}";
                return new(TrackingConstraints.ApplyOrthographic(anchor, point, layout.TrackingPlane), spacing > 0 ? "Grid + " + mode : mode);
            }
            if (layout is { PolarTracking: true, PolarIncrementDegrees: > 0 and <= 180 })
                return new(TrackingConstraints.ApplyPolar(anchor, point, layout.PolarIncrementDegrees), spacing > 0 ? "Grid + Polar" : "Polar");
        }
        return new(point, spacing > 0 ? "Grid" : "Free");
    }

    private Point ToScreen(CadPoint point)
    {
        var zoom = Layout?.Zoom ?? 1;
        var pan = Layout?.Pan ?? default;
        return new Point(Bounds.Width / 2 + (point.X + pan.X) * zoom, Bounds.Height / 2 - (point.Y + pan.Y) * zoom);
    }

    private double EffectiveZoom => Math.Max(ViewportNavigation.MinimumZoom, Layout?.Zoom ?? 1);

    internal CadPoint ToWorld(Point point)
    {
        var zoom = EffectiveZoom;
        var pan = Layout?.Pan ?? default;
        return new CadPoint((point.X - Bounds.Width / 2) / zoom - pan.X, -(point.Y - Bounds.Height / 2) / zoom - pan.Y);
    }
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
    public CadPoint? Pivot { get; init; }
    public CadPoint? RotationPivot
    {
        get => Kind == EntityTransformKind.Rotate ? Pivot : null;
        init => Pivot = value;
    }
}
