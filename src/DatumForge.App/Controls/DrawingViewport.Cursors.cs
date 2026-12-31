using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    internal enum CursorMode { Default, ZoomWindow, ZoomDrag, Pan, Point, Selection }
    internal enum SelectionCursorKind
    {
        Idle, Hover, Locked, Add, Remove, Window, Crossing,
        GripPoint, GripMove, GripCorner, GripRadius
    }

    private static readonly ImmutableSolidColorBrush SnapColor = new(0xFFFFCA72);
    private static readonly ImmutableSolidColorBrush TargetColor = new(0xFF73E7BF);
    private static readonly ImmutablePen GripStroke = new(SnapColor, 2);
    private const double BadgeOffset = 16;
    private const double BadgeClearance = BadgeOffset + 8;
    private static readonly ImmutablePen ToolStroke = new(0xFFD6ECFF, 2, lineJoin: PenLineJoin.Round);
    private static readonly ImmutablePen ToolOutline = new(Brushes.Black, 4, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly ImmutablePen ProhibitionStroke = new(0xFFFF6464, 2.5);
    private static readonly ImmutablePen Outline = new(Brushes.Black, 3.5);
    private static readonly ImmutablePen Guide = new(0xFFA7B9C4, 1, new ImmutableDashStyle([2, 4], 0));

    private TopLevel? _cursorHost;
    private Cursor? _pointCursor;
    private PathGeometry? _toolBadge;
    private bool HasPointBadge => _grip is not null || _toolBadge is not null;
    private KeyModifiers _pointerModifiers;
    private Dictionary<(CursorMode Mode, SelectionCursorKind Kind, string? Tool), Cursor> _bitmapCursors = [];

    // Resolve from the current interaction every time. Finishing a temporary
    // mode restores the current tool even if it changed during navigation.
    private CursorMode ResolveCursorMode()
    {
        if (Drawing is null) return CursorMode.Default;
        if (_zoomWindow) return _zoomPointer is null ? CursorMode.ZoomWindow : CursorMode.ZoomDrag;
        if (_lastPanPosition is not null) return CursorMode.Pan;
        // A grip can place points while Select is active.
        if (HasPointTarget) return CursorMode.Point;
        return IsSelectingObjects ? CursorMode.Selection : CursorMode.Default;
    }

    private void UpdateCursor()
    {
        // A typed target can remain visible after the mouse leaves the viewport.
        // Only override the native pointer while it belongs to this control.
        var mode = ResolveCursorMode();
        var next = _cursorHost is null || _lastPointerPosition is null ? null : mode switch
        {
            CursorMode.Default => null,
            CursorMode.Point => _pointCursor ??= new Cursor(StandardCursorType.None),
            _ => BitmapCursor(mode, _cursorHost.RenderScaling)
        };
        if (Cursor != next) Cursor = next;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _cursorHost = TopLevel.GetTopLevel(this);
        if (_cursorHost is not null)
        {
            _cursorHost.ScalingChanged += OnCursorScalingChanged;
            // The mouse can be over the drawing while another control has keyboard focus.
            _cursorHost.AddHandler(KeyDownEvent, OnCursorModifiersChanged, RoutingStrategies.Tunnel, handledEventsToo: true);
            _cursorHost.AddHandler(KeyUpEvent, OnCursorModifiersChanged, RoutingStrategies.Tunnel, handledEventsToo: true);
        }
        UpdateCursor();
    }

    private void OnCursorModifiersChanged(object? sender, KeyEventArgs e)
    {
        if (_lastPointerPosition is null || _pointerModifiers == e.KeyModifiers) return;
        _pointerModifiers = e.KeyModifiers;
        UpdateCursor();
        if (_hotGrip is not null) InvalidateVisual();
    }

    private void OnCursorScalingChanged(object? sender, EventArgs e)
    {
        var previous = _bitmapCursors;
        _bitmapCursors = [];
        UpdateCursor();
        foreach (var cursor in previous.Values) cursor.Dispose();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_cursorHost is not null)
        {
            _cursorHost.ScalingChanged -= OnCursorScalingChanged;
            _cursorHost.RemoveHandler(KeyDownEvent, OnCursorModifiersChanged);
            _cursorHost.RemoveHandler(KeyUpEvent, OnCursorModifiersChanged);
        }
        _cursorHost = null;
        _lastPointerPosition = null;
        RefreshPointerFeedback();
        _pointCursor?.Dispose();
        foreach (var cursor in _bitmapCursors.Values) cursor.Dispose();
        _bitmapCursors.Clear();
        _pointCursor = null;
        base.OnDetachedFromVisualTree(e);
    }

    private GripHit? HoveredGrip =>
        _pointerModifiers == KeyModifiers.None && string.IsNullOrWhiteSpace(CommandText) ? _hotGrip : null;

    private static SelectionCursorKind GripCursor(EntityKind kind, int index) => kind switch
    {
        EntityKind.EllipticalArc when index == 0 => SelectionCursorKind.GripMove,
        EntityKind.Circle or EntityKind.Ellipse when index != 0 => SelectionCursorKind.GripRadius,
        EntityKind.Circle or EntityKind.Ellipse or EntityKind.Text => SelectionCursorKind.GripMove,
        EntityKind.Rectangle => SelectionCursorKind.GripCorner,
        _ => SelectionCursorKind.GripPoint
    };

    internal SelectionCursorKind ResolveSelectionCursor()
    {
        if (_selectionDrag is { } drag)
        {
            if (!drag.IsWindow) return drag.PressedCursor;
            return drag.IsCrossing ? SelectionCursorKind.Crossing : SelectionCursorKind.Window;
        }
        if (HoveredGrip is { } hit) return hit.Cursor;
        if (PickingStretch && _hoveredVertices.Length > 0)
            return (_pointerModifiers & ToggleModifiers) == 0 ? SelectionCursorKind.Hover :
                Engine.StretchGrips.Contains(_hoveredVertices[0]) ? SelectionCursorKind.Remove : SelectionCursorKind.Add;
        if (_hoveredEntity is not { } entity) return SelectionCursorKind.Idle;
        if ((_pointerModifiers & ToggleModifiers) != 0 && !Engine.IsSelectingSingleTarget)
            return Engine.Selection.Contains(entity.Id) ? SelectionCursorKind.Remove : SelectionCursorKind.Add;
        if (Drawing?.Layers.Any(layer => layer.Id == entity.LayerId && layer.IsLocked) == true)
            return SelectionCursorKind.Locked;
        return SelectionCursorKind.Hover;
    }

    private Cursor BitmapCursor(CursorMode mode, double scale)
    {
        var kind = mode == CursorMode.Selection ? ResolveSelectionCursor() : SelectionCursorKind.Idle;
        // A toggle or selection window describes the next action more precisely than the tool.
        var tool = mode == CursorMode.Selection && Engine.IsSelectingTargets &&
            kind is SelectionCursorKind.Idle or SelectionCursorKind.Hover
            ? ActiveTool : null;
        var key = (mode, kind, tool);
        if (_bitmapCursors.TryGetValue(key, out var cached)) return cached;
        using var bitmap = mode == CursorMode.Selection
            ? CreateSelectionCrosshair(scale, out var hotspot, kind, tool is null ? null : _toolBadge)
            : CreateNavigationCursor(scale, out hotspot, mode);
        var cursor = new Cursor(bitmap, hotspot);
        _bitmapCursors.Add(key, cursor);
        return cursor;
    }

    internal static RenderTargetBitmap CreateNavigationCursor(double scale, out PixelPoint hotspot, CursorMode mode)
    {
        if (mode == CursorMode.Pan) return CreatePanArrows(scale, out hotspot);

        const string lens = "M3,9 A6,6 0 1 1 15,9 A6,6 0 1 1 3,9 Z M13,13 L16.5,16.5";
        const string plus = " M6,9 H12 M9,6 V12";
        var dragging = mode == CursorMode.ZoomDrag;
        return CreateSelectionCrosshair(scale, out hotspot,
            dragging ? SelectionCursorKind.Hover : SelectionCursorKind.Idle,
            PathGeometry.Parse(dragging ? lens + plus : lens));
    }

    private static RenderTargetBitmap CreatePanArrows(double scale, out PixelPoint hotspot)
    {
        var center = (int)Math.Ceiling(16 * scale);
        hotspot = new PixelPoint(center, center);
        var bitmap = new RenderTargetBitmap(new PixelSize(2 * center + 1, 2 * center + 1));
        using var context = bitmap.CreateDrawingContext();
        // Center the arrows and dot on the middle of the hotspot pixel at every scale.
        using var transform = context.PushTransform(Matrix.CreateScale(scale, scale) *
            Matrix.CreateTranslation(center + 0.5, center + 0.5));
        var arrows = PathGeometry.Parse("M-12,0 H-4 M4,0 H12 M0,-12 V-4 M0,4 V12 " +
            "M-8,-4 L-12,0 L-8,4 M8,-4 L12,0 L8,4 M-4,-8 L0,-12 L4,-8 M-4,8 L0,12 L4,8");
        context.DrawGeometry(null, new Pen(Brushes.Black, 4, lineJoin: PenLineJoin.Round), arrows);
        context.DrawGeometry(null, new Pen(TargetColor, 2, lineJoin: PenLineJoin.Round), arrows);
        context.DrawEllipse(Brushes.White, new Pen(Brushes.Black, 1), new Point(0, 0), 1.7, 1.7);
        return bitmap;
    }

    internal static RenderTargetBitmap CreateSelectionCrosshair(double scale, out PixelPoint hotspot,
        SelectionCursorKind kind = SelectionCursorKind.Idle, PathGeometry? toolBadge = null)
    {
        // Native cursors use physical pixels. Scale the arms, but keep the exact
        // pick point on a single pixel with clear space around it.
        var radius = (int)Math.Round(12 * scale);
        var gap = (int)Math.Round(5 * scale);
        // The larger tool symbols need extra padding around the same centered hotspot.
        var center = (int)Math.Ceiling((toolBadge is null ? 16 : 20) * scale);
        hotspot = new PixelPoint(center, center);
        var size = 2 * center + 1;
        var bitmap = new RenderTargetBitmap(new PixelSize(size, size));
        using var context = bitmap.CreateDrawingContext();
        IBrush accent = kind switch
        {
            SelectionCursorKind.Hover or SelectionCursorKind.Add => TargetColor,
            SelectionCursorKind.Locked => SnapColor,
            SelectionCursorKind.Remove => new ImmutableSolidColorBrush(0xFFFF8585),
            SelectionCursorKind.Window => new ImmutableSolidColorBrush(WindowColor),
            SelectionCursorKind.Crossing => new ImmutableSolidColorBrush(CrossingColor),
            SelectionCursorKind.GripPoint or SelectionCursorKind.GripMove or
                SelectionCursorKind.GripCorner or SelectionCursorKind.GripRadius => SelectionColor,
            _ => Brushes.White
        };
        void Mark(Rect rect, IBrush color)
        {
            context.FillRectangle(Brushes.Black, rect.Inflate(1));
            context.FillRectangle(color, rect);
        }

        var length = radius - gap + 1;
        Mark(new Rect(center - radius, center, length, 1), accent);
        Mark(new Rect(center + gap, center, length, 1), accent);
        Mark(new Rect(center, center - radius, 1, length), accent);
        Mark(new Rect(center, center + gap, 1, length), accent);
        Mark(new Rect(center, center, 1, 1), Brushes.White);
        using var transform = context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(center, center));
        if (toolBadge is not null)
        {
            using var inset = context.PushTransform(Matrix.CreateTranslation(2, 2));
            DrawToolBadge(context, toolBadge);
        }
        else DrawSelectionBadge(context, kind, accent);
        return bitmap;
    }

    private static void DrawSelectionBadge(DrawingContext context, SelectionCursorKind kind, IBrush accent)
    {
        switch (kind)
        {
            case SelectionCursorKind.Add:
            case SelectionCursorKind.Remove:
                context.FillRectangle(Brushes.Black, new Rect(4, 8, 12, 4));
                if (kind == SelectionCursorKind.Add) context.FillRectangle(Brushes.Black, new Rect(8, 4, 4, 12));
                context.FillRectangle(accent, new Rect(5, 9, 10, 2));
                if (kind == SelectionCursorKind.Add) context.FillRectangle(accent, new Rect(9, 5, 2, 10));
                break;
            case SelectionCursorKind.Locked:
                var shackle = new Rect(7, 5, 6, 8);
                context.DrawRectangle(null, new Pen(Brushes.Black, 4), shackle, 3, 3);
                context.DrawRectangle(null, new Pen(accent, 2), shackle, 3, 3);
                context.DrawRectangle(accent, new Pen(Brushes.Black, 1), new Rect(5, 8, 10, 7), 1, 1);
                context.FillRectangle(Brushes.Black, new Rect(9, 10, 2, 3));
                break;
            case SelectionCursorKind.Window:
            case SelectionCursorKind.Crossing:
                var box = new Rect(5, 6, 9, 8);
                context.DrawRectangle(null, new Pen(Brushes.Black, 4), box);
                context.DrawRectangle(null, new Pen(accent, 2), box);
                if (kind == SelectionCursorKind.Crossing)
                {
                    // Center a gap on each edge. A continuous dash pattern breaks the corners.
                    context.FillRectangle(Brushes.Black, new Rect(8, 4, 3, 4));
                    context.FillRectangle(Brushes.Black, new Rect(8, 12, 3, 4));
                    context.FillRectangle(Brushes.Black, new Rect(3, 9, 4, 2));
                    context.FillRectangle(Brushes.Black, new Rect(12, 9, 4, 2));
                }
                break;
            default:
                DrawGripBadge(context, kind);
                break;
        }
    }

    private static void DrawGripBadge(DrawingContext context, SelectionCursorKind kind)
    {
        // The small gold square represents the handle being edited.
        void Handle(Rect bounds)
        {
            context.FillRectangle(Brushes.Black, bounds.Inflate(1));
            context.FillRectangle(SnapColor, bounds);
        }

        switch (kind)
        {
            case SelectionCursorKind.GripPoint:
                context.DrawLine(Outline, new Point(5, 15), new Point(13, 7));
                context.DrawLine(GripStroke, new Point(5, 15), new Point(13, 7));
                Handle(new Rect(10, 4, 5, 5));
                break;
            case SelectionCursorKind.GripCorner:
                var box = new Rect(5, 6, 8, 8);
                context.DrawRectangle(null, Outline, box);
                context.DrawRectangle(null, GripStroke, box);
                Handle(new Rect(10, 4, 5, 5));
                break;
            case SelectionCursorKind.GripRadius:
                var center = new Point(10, 10);
                context.DrawEllipse(null, Outline, center, 5, 5);
                context.DrawLine(Outline, center, new Point(14, 6));
                context.DrawEllipse(null, GripStroke, center, 5, 5);
                context.DrawLine(GripStroke, center, new Point(14, 6));
                context.FillRectangle(SnapColor, new Rect(9, 9, 2, 2));
                break;
            case SelectionCursorKind.GripMove:
                DrawMoveArrows(context, Outline);
                DrawMoveArrows(context, GripStroke);
                break;
        }
    }

    private static void DrawMoveArrows(DrawingContext context, IPen pen)
    {
        var center = new Point(10, 10);
        void Arrow(Vector direction)
        {
            var tip = center + direction * 6.5;
            var wing = new Vector(-direction.Y, direction.X) * 2.75;
            context.DrawLine(pen, center, tip);
            context.DrawLine(pen, tip, tip - direction * 2.75 + wing);
            context.DrawLine(pen, tip, tip - direction * 2.75 - wing);
        }
        Arrow(new Vector(1, 0));
        Arrow(new Vector(-1, 0));
        Arrow(new Vector(0, 1));
        Arrow(new Vector(0, -1));
    }

    // Simplified ribbon symbols, centered at (10, 10) like the grip badges.
    // PathGeometry lets a standalone viewport change tools before a renderer exists.
    internal static PathGeometry? CreateToolBadge(string tool)
    {
        var path = tool switch
        {
            "Line" => "M5,13 H7 V15 H5 Z M7,13 L13,7 M13,5 H15 V7 H13 Z",
            "Bezier" => "M3,15 C3,2 17,2 17,15 M3,15 V4 H5 M17,15 V4 H15",
            "Spline" => "M3,13 C6,-3 14,23 17,7",
            "Polyline" => "M4,14 L7,5 L13,15 L16,6",
            "Polygon" => "M10,3 L17,8 14,16 6,16 3,8 Z",
            "Circle" => "M4,10 A6,6 0 1 1 16,10 A6,6 0 1 1 4,10 Z M9,10 H11",
            "EllipticalArc" => "M3,10 A7,4 0 1 1 10,14 M9,10 H11",
            "Ellipse" => "M3,10 A7,4 0 1 1 17,10 A7,4 0 1 1 3,10 Z M9,10 H11",
            "Arc" => "M4,13 A6,6 0 0 1 16,13",
            "Hatch" => "M4,4 H16 V16 H4 Z M4,10 L10,4 M4,16 L16,4 M10,16 L16,10",
            "Rectangle" => "M4,6 H16 V14 H4 Z",
            "Hole" => "M4,10 A6,6 0 1 1 16,10 A6,6 0 1 1 4,10 M1,10 H7 M13,10 H19 M10,1 V7 M10,13 V19",
            "Gear" => "M5,10 A5,5 0 1 1 15,10 A5,5 0 1 1 5,10 M8,10 A2,2 0 1 1 12,10 A2,2 0 1 1 8,10 M10,2 V5 M10,15 V18 M2,10 H5 M15,10 H18 M4,4 L6.5,6.5 M13.5,13.5 L16,16 M4,16 L6.5,13.5 M13.5,6.5 L16,4",
            "CenterMark" => "M2,10 H18 M10,2 V18 M6,6 H7 M13,14 H14",
            "Centerline" => "M2,15 L7,10 M9,8 L10,7 M12,5 L15,2 M6,18 L18,6",
            "Leader" => "M3,16 L11,5 H17 M3,10 V16 H9 M12,9 H17",
            "Text" => "M5,8 V5 H15 V8 M10,5 V15 M7,15 H13",
            "Dimension" => "M4,10 L10,16 M10,4 L16,10 M7,13 L13,7",
            "DimHorizontal" => "M4,5 V15 M16,5 V15 M4,10 H16",
            "DimVertical" => "M5,4 H15 M5,16 H15 M10,4 V16",
            "DimRadius" => "M6,16 V5 H11 A3,3 0 0 1 11,11 H6 M10,11 L15,16",
            "DimDiameter" => "M5,10 A5,5 0 1 1 15,10 A5,5 0 1 1 5,10 Z M4,16 L16,4",
            "DimAngular" => "M12,4 L4,15 H16 M8,9 A7,7 0 0 1 11,15",
            "DimAngular3P" => "M10,5 L5,15 H15 M9,4 H11 V6 H9 Z M4,14 H6 V16 H4 Z M14,14 H16 V16 H14 Z",
            "Move" => "M4,10 H16 M10,4 V16 M6,7.5 L4,10 L6,12.5 M14,7.5 L16,10 L14,12.5 M7.5,6 L10,4 L12.5,6 M7.5,14 L10,16 L12.5,14",
            "Copy" => "M8,8 H16 V16 H8 Z M4,12 V4 H12",
            "Stretch" => "M4,4 V16 M4,6 H9 M4,14 H9 M9,4 V16 M11,10 H17 M14,7 L17,10 L14,13",
            "Array" => "M4,4 H8 V8 H4 Z M12,4 H16 V8 H12 Z M4,12 H8 V16 H4 Z M12,12 H16 V16 H12 Z",
            "Rotate" => "M15,9 A5,5 0 1 0 14,13 M15,4 V9 H10",
            "Scale" => "M5,10 V5 H10 M10,15 H15 V10 M5,5 L15,15",
            "Mirror" => "M10,4 V8 M10,9 V11 M10,12 V16 M7,6 L4,14 H7 Z M13,6 L16,14 H13 Z",
            "Split" => "M4,15 L8,12 M12,8 L16,5 M10,4 V8 M10,12 V16",
            "Trim" => "M4,4 V16 M16,4 V16 M7,7 L13,13 M13,7 L7,13",
            "Extend" => "M16,4 V16 M4,10 H13 M9,6 L13,10 L9,14",
            "Offset" => "M3,12 L8,4 H16 M5,16 L10,8 H17",
            "Fillet" => "M4,16 V12 A8,8 0 0 1 12,4 H16 M4,7 V4 H7",
            "Chamfer" => "M4,16 V11 L11,4 H16 M4,7 V4 H7",
            "Join" => "M3,15 L10,8 L17,15 M8,6 H12 V10 H8 Z",
            "Explode" => "M4,8 V4 H8 M12,4 H16 V8 M16,12 V16 H12 M8,16 H4 V12 M8,8 L12,12 M8,12 L12,8",
            "Erase" => "M4,11 L11,4 L16,9 L10,15 H8 Z M7,8 L12,13 M10,15 H16",
            _ => null
        };
        return path is null ? null : PathGeometry.Parse(path);
    }

    private static void DrawToolBadge(DrawingContext context, PathGeometry badge)
    {
        context.DrawGeometry(null, ToolOutline, badge);
        context.DrawGeometry(null, ToolStroke, badge);
    }

    private bool InvalidPointAction(PointerTarget target, bool rejectedTransform)
    {
        if (_measurementError is not null || _constructionError is not null || rejectedTransform) return true;
        if (_grip is not null) return _gripError is not null;
        if (Engine.PickingPivotReference && _pivot is { } pivot)
            return EntityGeometry.Distance(pivot, target.Point) < 1e-9;
        return ActiveTool switch
        {
            "Split" => _pathError is not null,
            "Trim" => _trimPreview is null,
            "Extend" => _extendPreview is null,
            "Offset" => _offsetPreview is null,
            "Fillet" => _filletPreview is null,
            "Chamfer" => _chamferPreview is null,
            "Move" or "Copy" => Engine.TranslationSourceBounds is null,
            "Mirror" => Engine.MirrorSourceCenter is null,
            "Rotate" or "Scale" => !Engine.UsesPickedPivot && _pivot is null,
            _ => false
        };
    }

    private static void DrawProhibitionBadge(DrawingContext context)
    {
        void Symbol(IPen pen)
        {
            context.DrawEllipse(null, pen, new Point(10, 10), 6, 6);
            context.DrawLine(pen, new Point(6, 6), new Point(14, 14));
        }
        Symbol(ToolOutline);
        Symbol(ProhibitionStroke);
    }

    private void DrawPointBadge(DrawingContext context, Point point, Point mouse, Point aim, bool invalid)
    {
        // Keep the snap glyph clear and flip the badge inward at viewport edges.
        var x = point.X + (point.X + BadgeClearance > Bounds.Width ? -BadgeOffset : BadgeOffset);
        var y = point.Y + (point.Y + BadgeClearance > Bounds.Height ? -BadgeOffset : BadgeOffset);
        // A grid snap or typed distance can put the pointer or direction marker over the badge.
        bool Obscured(double cx, double cy) =>
            (Math.Abs(cx - mouse.X) < 7 && Math.Abs(cy - mouse.Y) < 7) ||
            (Math.Abs(cx - aim.X) < 15 && Math.Abs(cy - aim.Y) < 15);
        if (Obscured(x, y))
        {
            var left = point.X - BadgeOffset;
            var top = point.Y - BadgeOffset;
            if (left >= 8 && !Obscured(left, y)) x = left;
            else if (top >= 8 && !Obscured(x, top)) y = top;
            else if (left >= 8 && top >= 8 && !Obscured(left, top)) (x, y) = (left, top);
        }
        using var offset = context.PushTransform(Matrix.CreateTranslation(x - 10, y - 10));
        if (invalid)
            DrawProhibitionBadge(context);
        else if (_grip is not null)
            DrawGripBadge(context, _activeGripCursor);
        else if (_toolBadge is { } badge)
            DrawToolBadge(context, badge);
    }

    private void DrawCursorFeedback(DrawingContext context, CursorMode mode, bool rejectedTransform)
    {
        if (mode == CursorMode.Selection && Engine.IsSelectingTargets)
        {
            if (_lastPointerPosition is { } cursor && _selectionDrag is null)
                DrawReadout(context, cursor, false, ActiveTool, ToolHint);
            return;
        }

        if (!Engine.IsSelectingTargets) DrawCommandAnchors(context);
        if (mode == CursorMode.Point && _target is { } target)
            DrawPointCursor(context, target, InvalidPointAction(target, rejectedTransform));
        else if (mode != CursorMode.Pan && _anchor is { } origin)
            DrawReadout(context, ToScreen(origin), true, _grip is null ? ActiveTool : "Grip", ToolHint);
    }

    private void DrawPointCursor(DrawingContext context, PointerTarget resolved, bool invalid)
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
        {
            DrawCrosshair(context, point, accent, resolved.ObjectKind, sharedTarget);
            if (invalid || HasPointBadge) DrawPointBadge(context, point, mouse, aim, invalid);
        }
        DrawTargetReadout(context, point, mouse, resolved.ObjectKind is not null, resolved.Mode, resolved.Direction is null ? null : aim);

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
