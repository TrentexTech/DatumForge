using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using CadRectangleGeometry = DatumForge.Core.Editing.RectangleGeometry;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    private static readonly ImmutablePen PreviewPen = new(0xCC67D6AD, 1.5, new ImmutableDashStyle([6, 4], 0));
    private static readonly ImmutablePen TransformPen = new(0xCCF4B95E, 1.5, new ImmutableDashStyle([6, 4], 0));
    private static readonly ImmutablePen HandlePen = new(0xFF65D6FF, 1, new ImmutableDashStyle([4, 3], 0));
    private static readonly ImmutablePen GripPen = new(0xFF167FA4);
    private static readonly ImmutableSolidColorBrush SelectionColor = new(0xFF65D6FF);
    private static readonly ImmutablePen RetainedPen = new(0xFF67D6AD, 3);
    private static readonly ImmutablePen TrimRemovedPen = new(0xFFFF6464, 4);
    private static readonly ImmutablePen SplitSecondPen = new(0xFFF4B95E, 3);

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var viewport = new Rect(Bounds.Size);
        using var clip = context.PushClip(viewport);
        var background = ParseBrush(Layout?.BackgroundColor, "#101419");
        context.FillRectangle(background, viewport);
        DrawGrid(context);
        _dimensionLabels.Clear();

        if (Drawing is not { } drawing) return;
        var transform = TransformPreview();
        DrawEntities(context, drawing, transform ?? []);
        var cursorMode = ResolveCursorMode();
        if (cursorMode is CursorMode.ZoomWindow or CursorMode.ZoomDrag)
        {
            DrawZoomWindow(context);
            return;
        }
        // Preview copies can move into view from outside the live drawing's spatial index.
        if (PropertyPreview is { Count: > 0 } preview)
            foreach (var entity in preview)
                if (entity.Points.Count > 0 && MayBeVisible(entity, PreviewPen.Thickness))
                    DrawEntity(context, entity, PreviewPen, false);
        DrawSelectionWindow(context);
        DrawStretchVertices(context);
        DrawSnapGuide(context);

        if (_offsetPreview is { } offset) DrawEntity(context, offset, RetainedPen, false);
        if (_splitPreview is { } pieces)
        {
            DrawEntity(context, pieces.First, RetainedPen, false);
            DrawEntity(context, pieces.Second, SplitSecondPen, false);
        }
        if (_trimPreview is { } trim)
        {
            DrawEntity(context, trim.First, RetainedPen, false);
            if (trim.Second is not null) DrawEntity(context, trim.Second, RetainedPen, false);
            DrawEntity(context, trim.Removed, TrimRemovedPen, false);
        }
        if (_extendPreview is { } extension)
        {
            var destination = ToScreen(extension.To);
            if (extension.AddedArc is { } arc) DrawArc(context, RetainedPen, arc);
            else if (extension.AddedEllipse is { } addition) DrawEllipse(context, RetainedPen, addition);
            else DrawSegment(context, RetainedPen, ToScreen(extension.From), destination);
            if (MarkerVisible(destination, 6))
                context.DrawEllipse(Brushes.Black, RetainedPen, destination, 4, 4);
        }

        if (Engine.PickingAngleLine && Engine.FirstAngleLine is { } selectedLine)
            DrawEntity(context, selectedLine, RetainedPen, false);
        if (_grip is { } grip && _target is { } gripTarget)
        {
            var point = ToScreen(gripTarget.Point);
            DrawAlignmentGuides(context, point, false, 0.65);
            DrawSegment(context, TransformPen, ToScreen(grip.Reference), point);
            if (_gripPreview is { } change && MayBeVisible(change, TransformPreviewPen.Thickness))
                DrawEntity(context, change, TransformPreviewPen, change.Kind == EntityKind.Bezier);
        }
        else if (Engine.PreviewText(CommandText) is { } lettering)
            DrawTextEntity(context, SelectionColor, lettering);
        else if (_target?.DimensionSource is { } source)
            DrawEntity(context, source, RetainedPen, false);
        else if (ActiveTool == "Leader" && (Engine.TextInsertion ?? _target?.Point) is { } landing &&
            Engine.PreviewLeader(landing, CommandText) is { } leader)
            DrawLeader(context, PreviewPen, leader, true);
        else if (ActiveTool == "Bezier" && Engine.Vertices.Count > 0)
            DrawBezierPreview(context);
        else if (ActiveTool is "Polyline" or "Spline" && Engine.Vertices.Count > 0)
            DrawPolylinePreview(context);
        else if (_anchor is { } previewAnchor && _target is { Point: var previewPoint })
            DrawInteractionPreview(context, previewAnchor, previewPoint);
        else if (!PickingSide && ActiveTool is not ("Trim" or "Extend") && _target is { } first)
            DrawAlignmentGuides(context, ToScreen(first.Point), false, 0.65);

        var origin = ToScreen(new CadPoint(0, 0));
        if (MarkerVisible(origin, 38))
        {
            DrawSegment(context, new Pen(Brushes.IndianRed, 1), origin, new Point(origin.X + 36, origin.Y));
            DrawSegment(context, new Pen(Brushes.MediumSeaGreen, 1), origin, new Point(origin.X, origin.Y - 36));
        }
        if (Engine.TextInsertion is { } insertion)
            DrawAnchor(context, ToScreen(insertion));
        else DrawCursorFeedback(context, cursorMode, transform is { Count: 0 });
    }

    private void DrawInteractionPreview(DrawingContext context, CadPoint anchor, CadPoint target)
    {
        if (ActiveTool is "Select" or "Text") return;
        var isTransform = ActiveTool is "Array" or "Stretch" || Enum.TryParse<EntityTransformKind>(ActiveTool, out _);
        var pen = isTransform ? TransformPen : PreviewPen;
        if (ActiveTool is "DimAngular" or "DimAngular3P")
        {
            if (Engine.TryPendingDimension(target, out var angular))
                DrawDimension(context, pen, angular.Start, angular.End, angular, null);
            else if (Engine.FirstAnglePoint is { } start && !Engine.PlacingAngle)
            {
                if (start != anchor) DrawSegment(context, pen, ToScreen(start), ToScreen(anchor));
                DrawSegment(context, pen, ToScreen(anchor), ToScreen(target));
            }
            return;
        }
        var first = ToScreen(anchor);
        var second = ToScreen(target);
        DrawAlignmentGuides(context, first, isTransform, 0.4);
        DrawAlignmentGuides(context, second, isTransform, 0.75);

        switch (ActiveTool)
        {
            case "Arc":
                if (Engine.TryPendingArc(target, out var arc, out _))
                    DrawArc(context, pen, arc);
                else
                {
                    if (_arcStart is { } start) DrawSegment(context, pen, ToScreen(start), first);
                    DrawSegment(context, pen, first, second);
                }
                break;
            case "Polygon":
                if (Engine.Polygon.Build(anchor, target, out var vertices) is null)
                {
                    if (Engine.Polygon.Mode != PolygonMode.Edge) DrawSegment(context, TransformPen, first, second);
                    DrawPolyline(context, pen, vertices);
                }
                break;
            case "EllipticalArc":
            case "Ellipse":
                if (Engine.ArcEllipse is { } oval)
                {
                    DrawEllipse(context, TransformPen, oval);
                    if (Engine.EllipseStart is { } start)
                        DrawSegment(context, TransformPen, first, ToScreen(oval.PointAt(start)));
                    if (target != oval.Center)
                    {
                        var projected = ToScreen(oval.PointAt(oval.Parameter(target)));
                        DrawSegment(context, pen, first, projected);
                        DrawAnchor(context, projected);
                    }
                    if (Engine.TryPendingEllipticalArc(target, _target?.Distance, out var part))
                        DrawEllipse(context, RetainedPen, part);
                }
                else if (Engine.EllipseAxis is { } axis)
                {
                    DrawSegment(context, pen, first, ToScreen(axis));
                    if (Engine.TryPendingEllipse(target, _target?.Distance, out var pending))
                    {
                        DrawEllipse(context, pen, pending);
                        var tip = pending.Quadrant(pending.Local(target).Y < 0 ? 3 : 1);
                        DrawSegment(context, pen, first, ToScreen(tip));
                        DrawSegment(context, pen, ToScreen(tip), second);
                    }
                }
                else DrawSegment(context, pen, first, second);
                break;
            case "Circle":
                var radius = (_target?.Distance ?? EntityGeometry.Distance(anchor, target)) * (Layout?.Zoom ?? 1);
                DrawSegment(context, pen, first, second);
                DrawCurve(context, pen, first, radius);
                break;
            case "Rectangle":
                var bounds = new Rect(first, second).Normalize();
                if (bounds.Width == 0 || bounds.Height == 0)
                    DrawSegment(context, pen, first, second);
                else
                    DrawFrame(context, pen, bounds);
                break;
            case "CenterMark":
                DrawCenterMark(context, pen, anchor, target);
                break;
            case "Centerline":
                DrawCenterline(context, pen, first, second);
                break;
            case "Line":
                DrawSegment(context, pen, first, second);
                break;
            case "Array" when Engine.Pattern.Mode == ArrayMode.Rectangular && first.X != second.X && first.Y != second.Y:
                DrawFrame(context, TransformPen, new Rect(first, second).Normalize());
                break;
            case "Array" or "Stretch" when _measurementError is null:
            case "Move" or "Copy" when _measurementError is null && Engine.TranslationSourceBounds is not null:
                DrawSegment(context, TransformPen, first, second);
                DrawTransformArrow(context, first, second, second);
                break;
            case "Mirror" when _measurementError is null && EntityGeometry.Distance(anchor, target) >= 1e-9:
                DrawMirrorAxis(context, first, second);
                break;
            case "DimRadius":
            case "DimDiameter":
                if (Engine.TryPendingRadialDimension(target, out var radial, out var label))
                    DrawDimension(context, pen, anchor, label, radial, null);
                break;
            case "Dimension":
            case "DimHorizontal":
            case "DimVertical":
                if (Engine.TryPendingDimension(target, out var line))
                    DrawDimension(context, pen, anchor, Engine.DimensionEnd ?? target, line, null);
                break;
        }
    }

    private void DrawBezierPreview(DrawingContext context)
    {
        var picks = Engine.Vertices;
        var points = new List<CadPoint>(picks);
        if (_target is { } target)
        {
            points.Add(target.Point);
            DrawAlignmentGuides(context, ToScreen(target.Point), false, 0.6);
        }
        // While placing the second handle, temporarily end the curve at the pointer.
        if (points.Count == 3) points.Add(points[^1]);
        if (points.Count == 4) DrawCubicPath(context, PreviewPen, points, BezierGeometry.Spans(points));
        DrawHandleLines(context, points);
        DrawAnchor(context, ToScreen(picks[0]));
        for (var i = 1; i < picks.Count; i++)
            context.DrawEllipse(SelectionColor, GripPen, ToScreen(picks[i]), 4, 4);
    }

    private void DrawHandleLines(DrawingContext context, IReadOnlyList<CadPoint> points)
    {
        for (var i = 0; i + 1 < points.Count; i++)
            if (i % 3 != 1) DrawSegment(context, HandlePen, ToScreen(points[i]), ToScreen(points[i + 1]));
    }

    private void DrawPolylinePreview(DrawingContext context)
    {
        var vertices = Engine.Vertices;
        if (ActiveTool == "Spline")
        {
            DrawAlignmentGuides(context, ToScreen(vertices[^1]), false, 0.4);
            if (_target is { Point: var next } && next != vertices[^1])
            {
                DrawAlignmentGuides(context, ToScreen(next), false, 0.75);
                List<CadPoint> pending = [.. vertices, next];
                DrawCubicPath(context, PreviewPen, pending, SplineGeometry.Spans(pending));
            }
            else DrawCubicPath(context, PreviewPen, vertices, SplineGeometry.Spans(vertices));
            foreach (var point in vertices) DrawAnchor(context, ToScreen(point));
            return;
        }
        DrawPolyline(context, PreviewPen, vertices);
        var anchor = ToScreen(vertices[^1]);
        DrawAlignmentGuides(context, anchor, false, 0.4);
        if (_target is not { Point: var preview } || preview == vertices[^1]) return;

        var target = ToScreen(preview);
        DrawAlignmentGuides(context, target, false, 0.75);
        DrawSegment(context, PreviewPen, anchor, target);
    }

    private void DrawAlignmentGuides(DrawingContext context, Point point, bool isTransform, double opacity)
    {
        var brush = new SolidColorBrush(Color.Parse(isTransform ? "#9D783D" : "#347B66")) { Opacity = opacity };
        var pen = new Pen(brush, 1, dashStyle: new DashStyle([3, 5], 0));
        DrawSegment(context, pen, new Point(0, point.Y), new Point(Bounds.Width, point.Y));
        DrawSegment(context, pen, new Point(point.X, 0), new Point(point.X, Bounds.Height));
    }

    private void DrawGrid(DrawingContext context)
    {
        if (Layout is not { ShowGrid: true, GridOpacity: > 0 } layout) return;
        var spacing = layout.GridSpacing * layout.Zoom;
        if (!double.IsFinite(spacing) || spacing < 4) return;
        var origin = ToScreen(default);
        if (!double.IsFinite(origin.X) || !double.IsFinite(origin.Y)) return;

        // Only subdivide visible cells. Snapping always uses GridSpacing.
        var divisions = layout.ShowMinorGrid && spacing >= 50 ? 5 : 1;
        var step = spacing / divisions;
        var background = ParseBrush(layout.BackgroundColor, "#101419").Color;
        var color = background.R * .299 + background.G * .587 + background.B * .114 < 128
            ? Color.Parse("#95B5C4") : Color.Parse("#354853");
        var opacity = layout.GridOpacity * Math.Min(1, spacing / 12);
        var major = new Pen(new SolidColorBrush(color, opacity), .8);
        var minor = new Pen(new SolidColorBrush(color, opacity * .45), .7);
        void DrawAxis(double start, double extent, bool vertical)
        {
            // Reduce the phase before iterating so distant origins don't cost extra work.
            var phase = start % spacing;
            if (phase > 0) phase -= spacing;
            for (var i = 0; ; i++)
            {
                var position = phase + i * step;
                if (position > extent) break;
                if (position < 0) continue;
                var pen = i % divisions == 0 ? major : minor;
                if (vertical) context.DrawLine(pen, new(position, 0), new(position, Bounds.Height));
                else context.DrawLine(pen, new(0, position), new(Bounds.Width, position));
            }
        }
        DrawAxis(origin.X, Bounds.Width, true);
        DrawAxis(origin.Y, Bounds.Height, false);
    }

    // Null means the command is still gathering inputs. An empty preview at the
    // destination means the transform would be rejected by the edit journal.
    private IReadOnlyList<DrawingEntity>? TransformPreview()
    {
        if (ActiveTool == "Array") return _arrayPreview;
        if (ActiveTool == "Stretch") return _stretchPreview;
        if (_filletPreview is { } corner) return corner.Second is { } second
            ? [corner.First, second, corner.Arc] : [corner.First, corner.Arc];
        if (_chamferPreview is { } cut) return cut.Second is { } other
            ? [cut.First, other, cut.Bevel] : [cut.First];
        if (_anchor is null || _measurementError is not null || _target is not { } target) return null;
        return ActiveTool switch
        {
            "Move" or "Copy" => Engine.PreviewTranslation(target.Point),
            "Rotate" => Engine.PreviewRotation(target.Point),
            "Scale" => Engine.PreviewScale(target.Point),
            "Mirror" => Engine.PreviewMirror(target.Point),
            _ => null
        };
    }

    private void DrawEntities(DrawingContext context, DrawingDocument drawing, IReadOnlyList<DrawingEntity> preview)
    {
        if (drawing.Entities.Count == 0) return;

        // Rebuild once per frame so edits to a layer take effect without a separate cache invalidation path.
        var pens = new Dictionary<Guid, Pen>(drawing.Layers.Count);
        foreach (var layer in drawing.Layers)
            if (layer.IsVisible) pens.TryAdd(layer.Id, CreateLayerPen(layer));

        var candidates = VisibleCandidates(drawing, pens);
        var previewLayers = preview.Count > 0
            ? drawing.Layers.Where(layer => layer.IsVisible && !layer.IsLocked).Select(layer => layer.Id).ToHashSet()
            : null;
        foreach (var entity in HatchGeometry.PaintOrder(candidates))
        {
            if (!entity.IsViewVisible || entity.Points.Count == 0 || !pens.TryGetValue(entity.LayerId, out var pen)) continue;
            if (!MayBeVisible(entity, pen.Thickness)) continue;

            var selected = Engine.Selection.Contains(entity.Id);
            if (entity.Id == _gripPreview?.Id)
            {
                using (context.PushOpacity(0.35))
                    DrawEntity(context, entity, TransformOriginalPen, false);
                continue;
            }
            if (selected && previewLayers?.Contains(entity.LayerId) == true)
            {
                // Copy and Array leave the source in place.
                using (context.PushOpacity(ActiveTool is "Copy" or "Array" ? 1 : 0.35))
                    DrawEntity(context, entity, TransformOriginalPen, false);
                continue;
            }
            // Superimposing the original would obscure label or hatch edits.
            if (selected && PropertyPreview is { Count: > 0 } &&
                entity.Kind is EntityKind.Text or EntityKind.Leader or EntityKind.Dimension or EntityKind.Hatch)
                continue;
            if (_selectionDrag is { } drag && drag.PreviewIds.Contains(entity.Id))
                pen = new Pen(new SolidColorBrush(drag.Color), pen.Thickness + 3);
            else if (selected)
                pen = new Pen(SelectionColor, pen.Thickness + 2);
            else if (_hoveredEntity == entity)
                pen = new Pen(0xFF67D6AD, pen.Thickness + 2);

            DrawEntity(context, entity, pen, selected && ActiveTool == "Select" && PropertyPreview is not { Count: > 0 } &&
                drawing.Layers.Any(l => l.Id == entity.LayerId && !l.IsLocked));
        }

        if (previewLayers is null) return;
        // A transform can bring objects into view from outside the spatial query.
        var labelCount = _dimensionLabels.Count;
        foreach (var copy in preview)
            if (previewLayers.Contains(copy.LayerId) && copy.Points.Count > 0 && MayBeVisible(copy, TransformPreviewPen.Thickness))
                DrawEntity(context, copy, TransformPreviewPen, false);
        // Only labels belonging to live entities can be picked.
        _dimensionLabels.RemoveRange(labelCount, _dimensionLabels.Count - labelCount);
        if (Engine.MirrorSourceCenter is { } center && _anchor is { } start && _target is { } end)
        {
            var reflected = EntityGeometry.ReflectAcrossLine(center, start, end.Point);
            DrawTransformArrow(context, ToScreen(center), ToScreen(reflected), ToScreen(end.Point));
        }
    }

    private IReadOnlyList<DrawingEntity> VisibleCandidates(DrawingDocument drawing, Dictionary<Guid, Pen> pens)
    {
        if (pens.Count == 0) return [];
        if (SpatialIndex is not { } index) return drawing.Entities;
        var viewport = CadSelectionBounds.FromPoints(ToWorld(default), ToWorld(new Point(Bounds.Width, Bounds.Height)));
        var margin = (pens.Values.Max(pen => pen.Thickness) / 2 + 5) / EffectiveZoom;
        return index.Query(drawing, viewport.Inflate(margin), worldUnitsPerPixel: 1 / EffectiveZoom);
    }

    private double LayerStrokeWidth(DrawingLayer layer) =>
        Layout switch
        {
            { ShowLineWeights: false } => 1,
            { ScaleLineWeights: true } => Math.Max(1, layer.LineWeightMm * 3 * Layout.Zoom),
            _ => LayerStroke.ScreenWidth(layer.LineWeightMm)
        };

    private Pen CreateLayerPen(DrawingLayer layer)
    {
        var brush = ParseBrush(layer.Color, "#E8EDF2");
        brush.Opacity = Math.Clamp(layer.Opacity, 0, 1);
        return new Pen(brush, LayerStrokeWidth(layer), dashStyle: LayerStroke.Dashes(layer.LineType));
    }

    private void DrawEllipse(DrawingContext context, IPen pen, CadEllipse ellipse)
    {
        var center = ToScreen(ellipse.Center);
        var scale = Layout?.Zoom ?? 1;
        var transform = Matrix.CreateRotation(-ellipse.Angle) * Matrix.CreateTranslation(center.X, center.Y);
        using (context.PushTransform(transform))
        {
            var rx = ellipse.RadiusX * scale;
            var ry = ellipse.RadiusY * scale;
            if (!ellipse.IsArc)
            {
                context.DrawEllipse(null, pen, default(Point), rx, ry);
                return;
            }
            Point LocalPoint(double t) => new(rx * Math.Cos(t), -ry * Math.Sin(t));
            var geometry = new StreamGeometry();
            using (var path = geometry.Open())
            {
                path.BeginFigure(LocalPoint(ellipse.StartAngle), false);
                var direction = ellipse.SweepAngle > 0 ? SweepDirection.CounterClockwise : SweepDirection.Clockwise;
                // Short spans avoid ambiguous opposite or coincident endpoints at screen precision.
                var count = (int)Math.Ceiling(Math.Abs(ellipse.SweepAngle) / (Math.PI / 2));
                for (var i = 1; i <= count; i++)
                    path.ArcTo(LocalPoint(ellipse.StartAngle + ellipse.SweepAngle * i / count),
                        new Size(rx, ry), 0, false, direction);
                path.EndFigure(false);
            }
            context.DrawGeometry(null, pen, geometry);
        }
    }

    private void DrawEntity(DrawingContext context, DrawingEntity entity, IPen pen, bool selected)
    {
        IReadOnlyList<CadPoint> points = entity.Points;
        switch (entity.Kind)
        {
            case EntityKind.Hatch:
                DrawHatch(context, pen, entity);
                break;
            case EntityKind.Arc when points.Count > 2 &&
                                     ArcGeometry.TryCreate(points[0], points[1], points[2], out var arc):
                DrawArc(context, pen, arc);
                break;
            case EntityKind.EllipticalArc:
            case EntityKind.Ellipse:
                if (CadEllipse.TryCreate(entity, out var ellipse)) DrawEllipse(context, pen, ellipse);
                break;
            case EntityKind.Circle:
                DrawCurve(context, pen, ToScreen(points[0]), entity.Radius * (Layout?.Zoom ?? 1));
                break;
            case EntityKind.Rectangle:
                points = CadRectangleGeometry.Corners(points);
                DrawPolyline(context, pen, points, closed: true);
                break;
            case EntityKind.Spline:
            case EntityKind.Bezier:
                DrawCubicPath(context, pen, points, CubicPath.Spans(entity));
                if (selected && entity.Kind == EntityKind.Bezier) DrawHandleLines(context, points);
                break;
            case EntityKind.Polyline:
                DrawPolyline(context, pen, points);
                break;
            case EntityKind.CenterMark when points.Count == 2:
                DrawCenterMark(context, pen, points[0], points[1]);
                break;
            case EntityKind.Centerline when points.Count == 2:
                DrawCenterline(context, pen, ToScreen(points[0]), ToScreen(points[1]));
                break;
            case EntityKind.Leader:
                DrawLeader(context, pen, entity, false);
                break;
            case EntityKind.Text:
                DrawTextEntity(context, pen.Brush ?? Brushes.White, entity);
                break;
            case EntityKind.Dimension:
                if (DimensionGeometry.TryCreate(entity, out var dimension))
                    DrawDimension(context, pen, points[0], points[1], dimension, entity);
                break;
            default:
                var first = ToScreen(points[0]);
                DrawSegment(context, pen, first, points.Count > 1 ? ToScreen(points[1]) : first);
                break;
        }

        if (!selected) return;
        var hotGrip = HoveredGrip?.Handle ?? _grip?.Grip;
        foreach (var grip in EntityGrip.Handles(entity))
        {
            var point = ToScreen(grip.Position);
            if (!MarkerVisible(point, 5)) continue;
            var hot = hotGrip == grip;
            var size = hot ? 5 : 3;
            if (entity.Kind == EntityKind.Bezier && grip.Index % 3 != 0)
            {
                context.DrawEllipse(hot ? SnapColor : SelectionColor, GripPen, point, size + 1, size + 1);
                continue;
            }
            context.DrawRectangle(hot ? SnapColor : Brushes.White, GripPen,
                new Rect(point.X - size, point.Y - size, size * 2, size * 2));
        }
    }

    private void DrawCubicPath(DrawingContext context, IPen pen, IReadOnlyList<CadPoint> points, IEnumerable<CubicSpan> spans)
    {
        if (points.Count < 2) return;
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.BeginFigure(ToScreen(points[0]), false);
            foreach (var span in spans)
                path.CubicBezierTo(ToScreen(span.First), ToScreen(span.Second), ToScreen(span.End));
            path.EndFigure(CubicPath.Closed(points));
        }
        context.DrawGeometry(null, pen, geometry);
    }

    private void DrawPolyline(DrawingContext context, IPen pen, IReadOnlyList<CadPoint> points, bool closed = false)
    {
        if (points.Count < 2) return;
        var start = ToScreen(points[0]);
        var previous = start;
        // Continue a dash through vertices, including portions outside the viewport.
        var offset = 0d;
        for (var index = 1; index < points.Count; index++)
        {
            var next = ToScreen(points[index]);
            DrawSegment(context, pen, previous, next, offset);
            if (pen.DashStyle is not null) offset += double.Hypot(next.X - previous.X, next.Y - previous.Y);
            previous = next;
        }
        if (closed) DrawSegment(context, pen, previous, start, offset);
    }

    private static string TextContent(DrawingEntity entity) =>
        string.IsNullOrWhiteSpace(entity.Text) ? "Text" : entity.Text;

    internal static FormattedText FormatLettering(string content, double size, IBrush brush) =>
        new(content, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Inter"), size, brush);

    private const double MinVisibleFontSize = 0.5;
    private static double FontSizeAt(double height, double zoom) => Math.Min(2048, height * zoom);

    private void DrawTextEntity(DrawingContext context, IBrush brush, DrawingEntity entity)
    {
        var content = TextContent(entity);
        var fontSize = FontSizeAt(TextGeometry.Height(entity), EffectiveZoom);
        var insertion = ToScreen(entity.Points[0]);
        if (fontSize < MinVisibleFontSize || !MayShowText(insertion, content, fontSize)) return;

        var text = FormatLettering(content, fontSize, brush);
        var origin = new Point(insertion.X, insertion.Y - text.Height);
        var radians = -TextGeometry.NormalizeDegrees(entity.TextRotationDegrees) * Math.PI / 180;
        var rotation = Matrix.CreateRotation(radians, insertion);
        var bounds = new Rect(origin, new Size(text.WidthIncludingTrailingWhitespace, text.Height));
        if (!new Rect(Bounds.Size).Intersects(bounds.Inflate(fontSize).TransformToAABB(rotation))) return;
        using (context.PushTransform(rotation))
            context.DrawText(text, origin);
    }

    private void DrawCenterMark(DrawingContext context, IPen pen, CadPoint center, CadPoint tip)
    {
        var tips = CenterGeometry.Tips(center, tip);
        var solid = pen.DashStyle is null ? pen : new Pen(pen.Brush, pen.Thickness);
        DrawSegment(context, solid, ToScreen(tips[0]), ToScreen(tips[1]));
        DrawSegment(context, solid, ToScreen(tips[2]), ToScreen(tips[3]));
    }

    private void DrawCenterline(DrawingContext context, IPen pen, Point first, Point second)
    {
        var pattern = LayerStroke.Dashes(CadLineType.Center)!;
        var line = new Pen(pen.Brush, pen.Thickness, pattern);
        var length = double.Hypot(first.X - second.X, first.Y - second.Y);
        var dashes = pattern.Dashes!;
        var period = dashes.Sum() * line.Thickness;
        var offset = dashes[0] * line.Thickness / 2 - length / 2 % period;
        DrawSegment(context, line, first, second, period + offset);
    }

    private void DrawLeader(DrawingContext context, IPen pen, DrawingEntity entity, bool preview)
    {
        if (Drawing is null || !LeaderPath.TryCreate(entity, Drawing.Units, out var leader) || leader.Elbow is not { } elbow) return;
        var tip = ToScreen(leader.Start);
        var landing = ToScreen(leader.Landing);
        var vector = landing - tip;
        var distance = double.Hypot(vector.X, vector.Y);
        if (!double.IsFinite(distance) || distance < .01) return;
        DrawSegment(context, pen, tip, landing);
        DrawLeaderArrow(context, pen, leader.Arrow);
        var side = new Point(leader.Side, 0);
        var end = ToScreen(elbow);
        DrawSegment(context, pen, landing, end);
        var label = LeaderGeometry.Label(entity, Drawing.Units, Drawing.DimensionStyle);
        DrawDimensionLabel(context, pen.Brush ?? Brushes.White, label, end, side, preview ? null : entity, leader: true);
    }

    private double UnitsPerMillimeter => 1 / (Drawing?.Units ?? DrawingUnits.Millimeters).MillimetersPerUnit();
    private double PixelsPerMillimeter => EffectiveZoom * UnitsPerMillimeter;
    private double LabelHeight => (Drawing?.DimensionStyle.LabelHeightMm ?? 0) * UnitsPerMillimeter;
    internal double LabelSizeAt(double zoom) => FontSizeAt(LabelHeight, zoom);

    private string DimensionLabel(CadDimension dimension, string? textOverride, double scale = 1) =>
        DimensionGeometry.DisplayLabel(dimension, Drawing?.Units ?? DrawingUnits.Millimeters, Drawing?.DimensionStyle, textOverride, scale);

    private void DrawDimension(
        DrawingContext context,
        IPen pen,
        CadPoint start,
        CadPoint end,
        CadDimension dimension,
        DrawingEntity? entity)
    {
        if (dimension.AngleArc is { } angle)
        {
            DrawAngularDimension(context, pen, dimension, angle, entity);
            return;
        }
        var first = ToScreen(dimension.Start);
        var second = ToScreen(dimension.End);
        var dx = second.X - first.X;
        var dy = second.Y - first.Y;
        var screenLength = double.Hypot(dx, dy);
        if (!double.IsFinite(screenLength) || screenLength < 0.01) return;

        var direction = new Point(dx / screenLength, dy / screenLength);
        var normal = new Point(-direction.Y, direction.X);
        DrawSegment(context, pen, first, second);
        var label = DimensionLabel(dimension, entity?.DimensionLabel, entity?.MeasurementScale ?? Engine.PendingMeasurementScale(end));
        if (dimension.Kind != DimensionKind.Linear)
        {
            var leader = LeaderPath.Radial(dimension, end, UnitsPerMillimeter);
            if (leader.OppositeArrow is { } opposite)
                DrawLeaderArrow(context, pen, opposite);
            else
            {
                DrawSegment(context, pen, first - new Point(4, 0), first + new Point(4, 0));
                DrawSegment(context, pen, first - new Point(0, 4), first + new Point(0, 4));
            }
            var landing = ToScreen(leader.Landing);
            if (leader.Elbow is not null && second != landing) DrawSegment(context, pen, second, landing);
            DrawLeaderArrow(context, pen, leader.Arrow);
            if (leader.Elbow is { } elbow)
            {
                normal = new Point(leader.Side, 0);
                var anchor = ToScreen(elbow);
                DrawSegment(context, pen, landing, anchor);
                landing = anchor;
            }
            else if (normal.Y > 0 || normal.Y == 0 && normal.X > 0) normal *= -1;
            DrawDimensionLabel(context, pen.Brush ?? Brushes.White, label, landing, normal, entity);
            return;
        }
        var startReference = ToScreen(start);
        var endReference = ToScreen(end);
        DrawWitnessLine(start, dimension.Start);
        DrawWitnessLine(end, dimension.End);
        var arrowLength = AnnotationArrowhead.DimensionLength(screenLength, PixelsPerMillimeter);
        DrawAnnotationArrowhead(context, pen, first, direction, arrowLength);
        DrawAnnotationArrowhead(context, pen, second, direction * -1, arrowLength);

        var outward = (first.X - startReference.X + second.X - endReference.X) * normal.X +
            (first.Y - startReference.Y + second.Y - endReference.Y) * normal.Y;
        if (outward < 0 || outward == 0 && (normal.Y > 0 || Math.Abs(normal.Y) < 1e-9 && normal.X > 0))
            normal = new Point(-normal.X, -normal.Y);
        var inline = Drawing?.DimensionStyle.InlineText == true &&
            MeasureLabel(label, LabelHeight).InlineGap(dimension, UnitsPerMillimeter) > 0;
        DrawDimensionLabel(context, pen.Brush ?? Brushes.White, label, ToScreen(dimension.Midpoint), normal, entity, inline);

        void DrawWitnessLine(CadPoint reference, CadPoint point)
        {
            var line = DimensionGeometry.ExtensionLine(dimension, reference, point, Drawing?.Units ?? DrawingUnits.Millimeters);
            DrawSegment(context, pen, ToScreen(line.Start), ToScreen(line.End));
        }
    }

    private void DrawAngularDimension(DrawingContext context, IPen pen, CadDimension dimension,
        CadArc arc, DrawingEntity? entity)
    {
        static Point Radial(double angle) => new(Math.Cos(angle), -Math.Sin(angle));
        var center = ToScreen(arc.Center);
        var length = AnnotationArrowhead.DimensionLength(dimension.Length * EffectiveZoom, PixelsPerMillimeter);
        var overshoot = DimensionGeometry.ExtensionOvershootMm * PixelsPerMillimeter;
        void DrawArm(CadPoint end, CadPoint tip, double angle, int direction)
        {
            var normal = Radial(angle);
            var tangent = new Point(normal.Y, -normal.X) * direction;
            DrawSegment(context, pen, center, ToScreen(end) + normal * overshoot);
            DrawAnnotationArrowhead(context, pen, ToScreen(tip), tangent, length);
        }
        DrawArc(context, pen, arc);
        DrawArm(dimension.Start, arc.Start, arc.StartAngle, 1);
        DrawArm(dimension.End, arc.End, arc.StartAngle + arc.SweepAngle, -1);
        DrawDimensionLabel(context, pen.Brush ?? Brushes.White, DimensionLabel(dimension, entity?.DimensionLabel),
            ToScreen(dimension.Midpoint), Radial(arc.StartAngle + arc.SweepAngle / 2), entity);
    }

    private void DrawAnnotationArrowhead(DrawingContext context, IPen pen, Point tip, Point direction, double length) =>
        DrawArrowhead(context, pen, tip, direction, new(-direction.Y, direction.X), length,
            AnnotationArrowhead.HalfWidth(length), Drawing?.DimensionStyle.FilledArrows == true);

    private void DrawLeaderArrow(DrawingContext context, IPen pen, LeaderArrow arrow) =>
        DrawArrowhead(context, pen, ToScreen(arrow.Tip), ToScreen(arrow.Left), ToScreen(arrow.Right),
            Drawing?.DimensionStyle.FilledArrows == true);

    private void DrawArrowhead(
        DrawingContext context,
        IPen pen,
        Point tip,
        Point direction,
        Point normal,
        double length,
        double width,
        bool filled = false)
    {
        var basePoint = new Point(tip.X + direction.X * length, tip.Y + direction.Y * length);
        DrawArrowhead(context, pen, tip, basePoint + normal * width, basePoint - normal * width, filled);
    }

    private void DrawArrowhead(DrawingContext context, IPen pen, Point tip, Point left, Point right, bool filled)
    {
        if (filled)
        {
            var bounds = new Rect(tip, left).Normalize().Union(new Rect(tip, right).Normalize());
            if (!new Rect(Bounds.Size).Intersects(bounds)) return;
            var triangle = new StreamGeometry();
            using (var path = triangle.Open())
            {
                path.BeginFigure(tip, true);
                path.LineTo(left);
                path.LineTo(right);
                path.EndFigure(true);
            }
            context.DrawGeometry(pen.Brush, null, triangle);
            return;
        }
        DrawSegment(context, pen, tip, left);
        DrawSegment(context, pen, tip, right);
    }

    private readonly Dictionary<(string, double, Color, double), FormattedText> _annotationCache = [];
    private readonly Dictionary<string, AnnotationLabel> _annotationMetrics = new(StringComparer.Ordinal);
    internal IReadOnlyList<(Rect Bounds, DrawingEntity Entity)> PaintedLabels => _dimensionLabels;

    private static FormattedText FormatAnnotation(string line, double size, IBrush brush) =>
        new(line, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Inter", FontStyle.Normal, FontWeight.SemiBold, FontStretch.Normal), size, brush);

    // Measure at a fixed size so font rounding cannot move the label as the viewport zooms.
    internal static double MeasureAnnotationInEms(string line) =>
        FormatAnnotation(line, 100, Brushes.Black).WidthIncludingTrailingWhitespace / 100;

    private AnnotationLabel MeasureLabel(string label, double height)
    {
        if (!_annotationMetrics.TryGetValue(label, out var ems))
        {
            ems = AnnotationLabel.Measure(label, 1, MeasureAnnotationInEms);
            if (_annotationMetrics.Count >= 512) _annotationMetrics.Clear();
            if (label.Length <= 256) _annotationMetrics[label] = ems;
        }
        return new(ems.Width * height, ems.Height * height);
    }

    private FormattedText AnnotationText(string label, IBrush brush, double size)
    {
        if (brush is not ISolidColorBrush solid || label.Length > 256) return FormatAnnotation(label, size, brush);
        var key = (label, size, solid.Color, solid.Opacity);
        if (_annotationCache.TryGetValue(key, out var cached)) return cached;
        if (_annotationCache.Count >= 512) _annotationCache.Clear();
        return _annotationCache[key] = FormatAnnotation(label, size, new ImmutableSolidColorBrush(solid.Color, solid.Opacity));
    }

    private void DrawDimensionLabel(
        DrawingContext context,
        IBrush brush,
        string label,
        Point midpoint,
        Point normal,
        DrawingEntity? entity,
        bool inline = false,
        bool leader = false)
    {
        var size = LabelSizeAt(EffectiveZoom);
        if (size < MinVisibleFontSize || !MayShowText(midpoint, label, size)) return;
        var mm = PixelsPerMillimeter;
        var bounds = MeasureLabel(label, size);
        var clearance = leader ? bounds.Width / 2 + AnnotationLabel.LeaderGapMm * mm
            : bounds.Clearance(normal.X, normal.Y, mm);
        var center = inline ? midpoint : midpoint + normal * clearance;
        var origin = new Point(center.X - bounds.Width / 2, center.Y - bounds.Height / 2);
        var box = new Rect(origin, new Size(bounds.Width, bounds.Height)).Inflate(AnnotationLabel.PaddingMm * mm);
        if (!new Rect(Bounds.Size).Intersects(box)) return;
        var background = ParseBrush(Layout?.BackgroundColor, "#101419");
        background.Opacity = inline ? 1 : 0.92;
        context.FillRectangle(background, box);
        DrawAnnotationText(context, label, brush, size, origin);
        if (entity is not null) _dimensionLabels.Add((box, entity));
    }

    private void DrawAnnotationText(DrawingContext context, string label, IBrush brush, double size, Point origin)
    {
        // Keep the SVG baseline and let the typeface determine each glyph's advance.
        var baseline = origin.Y + (1 - AnnotationLabel.BaselineFromBottom) * size;
        foreach (var line in label.AsSpan().EnumerateLines())
        {
            if (!line.IsEmpty)
            {
                var content = line.Length == label.Length ? label : line.ToString();
                var text = AnnotationText(content, brush, size);
                context.DrawText(text, new Point(origin.X, baseline - text.Baseline));
            }
            baseline += AnnotationLabel.LineSpacing * size;
        }
    }

    private static SolidColorBrush ParseBrush(string? value, string fallback)
    {
        try { return new SolidColorBrush(Color.Parse(value ?? fallback)); }
        catch (FormatException) { return new SolidColorBrush(Color.Parse(fallback)); }
    }
}
