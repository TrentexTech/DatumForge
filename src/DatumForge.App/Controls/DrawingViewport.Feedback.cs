using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using static DatumForge.Core.Commands.DrawingCommandEngine;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    public DrawingViewport()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    private T ReadoutResource<T>(string key, T fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is T resource ? resource : fallback;

    public string? SnapModeText => _target?.Mode;
    public string? DirectionText => _target?.Direction is { } aim
        ? $"Aim  ·  {aim.Mode}  ({FormatPoint(aim.Point)})"
        : null;

    public string? ReferenceText
    {
        get
        {
            if (ActiveTool == "Chamfer" && !Engine.IsSelectingTargets && EditingMeasurement)
                return Engine.Selection.Count == 1 ? "Incoming / outgoing" : "First / second line";
            if (Engine.PickingPivotReference && _pivot is { } pivot) return $"Pivot  ({FormatPoint(pivot)})";
            if (_anchor is not { } anchor) return null;
            var label = ActiveTool switch
            {
                _ when _grip is { IsRadius: true } => "Center",
                _ when _grip is not null => "Reference",
                "Gear" or "CenterMark" or "Circle" or "Ellipse" or "EllipticalArc" or "DimRadius" or "DimDiameter" => "Center",
                "Polygon" => Engine.Polygon.Mode == PolygonMode.Edge ? "Edge start" : "Center",
                "DimAngular" when Engine.PickingAngleLine => "First line",
                "DimAngular" or "DimAngular3P" when Engine.FirstAnglePoint != anchor => "Vertex",
                "Rectangle" => "Corner",
                "Bezier" => Engine.Vertices.Count == 1 ? "Start" : $"Handle {Engine.Vertices.Count - 1}",
                "Spline" => $"Fit point {Engine.Vertices.Count}",
                "Polyline" => $"Vertex {Engine.Vertices.Count}",
                "Text" => "Insertion",
                "Move" or "Copy" or "Stretch" or "Array" => "Base",
                "Rotate" or "Scale" => "Reference",
                "Mirror" => "Axis start",
                "Split" => "First cut",
                "Arc" when _arcStart is not null => ArcOrder == ArcPointOrder.StartEndMid ? "End" : "Mid",
                _ => "Start"
            };
            return $"{label}  ({FormatPoint(anchor)})";
        }
    }

    public string? ToolHint
    {
        get
        {
            if (Engine.IsSelectingTargets) return Engine.TargetPrompt;
            if (_gripError is not null) return _gripError;
            if (NeedsEditableLayer) return NoLayerMessage;
            if (ActiveTool is "Move" or "Copy" && Engine.TranslationSourceBounds is null)
                return "Select editable geometry first";
            if (ActiveTool == "Mirror" && Engine.MirrorSourceCenter is null) return "Select editable geometry first";
            if (ActiveTool == "Leader" && !IsAwaitingTextEntry) return Engine.LeaderPrompt;
            if (IsAwaitingTextEntry) return "Type a label · Enter to place · Esc to cancel";
            if (_measurementError is not null && ActiveTool != "Rectangle" && _target?.Distance is null)
            {
                if (CanEnterDirection && MeasurementFields(CommandText) is ("", var angle) &&
                    TryNumber(angle.TrimEnd('°'), out _))
                {
                    return $"{MeasurementLabel}  …    Angle  {angle.TrimEnd('°')}°";
                }
                return $"{CommandText}   ·   {_measurementError}";
            }
            if (Engine.IsPlacingDraft)
            {
                if (_constructionError is not null) return _constructionError;
                if (_anchor is null) return HasPlacementInput ? $"Center  {CommandText}" :
                    Engine.IsPlacingHole ? HolePrompt : Engine.GearPrompt;
                return PendingGear is { } gear ? $"First tooth  {gear.Degrees:0.##}°" : Engine.GearPrompt;
            }
            if (_target is not { Point: var point }) return null;
            if (ActiveTool == "Stretch" && _pathError is not null) return _pathError;
            if (ActiveTool == "Polygon" && (_constructionError is not null || _anchor is null))
                return _constructionError ?? Engine.PolygonPrompt;
            if (ActiveTool == "Array" && (_pathError is not null || _anchor is null))
                return _pathError ?? Engine.ArrayPrompt;
            if (ActiveTool is "DimAngular" or "DimAngular3P")
            {
                if (!Engine.PlacingAngle) return _constructionError ?? Engine.AngularPrompt;
                return Engine.TryPendingDimension(point, out var angular)
                    ? $"Place  {DimensionGeometry.Label(angular, Drawing!.Units, Drawing.DimensionStyle)}    Radius  {Length(angular.AngleArc!.Value.Radius)}"
                    : "Choose a point away from the vertex";
            }
            if (ActiveTool is "DimRadius" or "DimDiameter")
            {
                if (_anchor is null) return Engine.RadialPrompt;
                return Engine.TryPendingRadialDimension(point, out var radial, out _)
                    ? $"Place  {DimensionLabel(radial, null, Engine.PendingMeasurementScale(point))}" : "Choose a point away from the center";
            }
            if (ActiveTool == "Split") return _pathError ?? Engine.SplitPrompt;
            if (ActiveTool == "Chamfer")
            {
                if (ChamferInput is { Valid: true } size)
                    return $"D1  {Length(size.First)}    D2  {Length(size.Second)} · " +
                        (_chamferPreview is null ? _pathError : "Click to bevel corner");
                if (!EditingMeasurement) return _pathError ?? Engine.ChamferPrompt;
                var fields = MeasurementFields(CommandText);
                return $"D1  {fields.First}    D2  {fields.Second} · Enter positive distances";
            }
            if (ActiveTool == "Fillet") return SideMeasurement is { } filletRadius && filletRadius > 0
                ? $"Radius  {Length(filletRadius)} · {(_filletPreview is null ? _pathError : "Click to round corner")}"
                : _pathError ?? Engine.FilletPrompt;
            if (ActiveTool == "Offset") return SideMeasurement is { } spacing && spacing > 0
                ? $"Offset  {Length(spacing)} · {(_offsetPreview is null ? _pathError :
                    Engine.EditingEllipse ? "Click to place approximate polyline" : "Click to place copy")}"
                : _pathError ?? Engine.OffsetPrompt;
            if (ActiveTool == "Trim") return _trimPreview is null ? _pathError :
                Engine.EditingEllipse ? "Keep the remaining elliptical arc" : "Click to remove the red portion";
            if (ActiveTool == "Extend") return _extendPreview is { } extension
                ? $"Extend {(extension.AtStart ? "start" : "end")} to {FormatPoint(extension.To)}" : _pathError;
            if (_anchor is not { } anchor)
                return ActiveTool switch
                {
                    "Circle" => "Pick center",
                    "Spline" => "Pick first fit point",
                    "Bezier" => Engine.BezierPrompt,
                    "Ellipse" or "EllipticalArc" => Engine.EllipsePrompt,
                    "Rectangle" => "Pick first corner",
                    "CenterMark" => "Pick the center",
                    "Centerline" => "Pick the centerline start",
                    "Text" => "Pick insertion point",
                    "Move" or "Copy" or "Stretch" => "Pick base point",
                    "Rotate" when Engine.UsesPickedPivot && _pivot is null => "Pick the rotation pivot",
                    "Scale" when Engine.UsesPickedPivot && _pivot is null => "Pick the scaling pivot",
                    "Rotate" or "Scale" when _pivot is null => "Select editable geometry first",
                    "Rotate" or "Scale" => "Pick a reference away from the pivot",
                    "Mirror" => "Pick first axis point",
                    _ => "Pick start point"
                };

            string Length(double value) => DimensionGeometry.FormatLength(value, Drawing!.Units);
            if (Engine.ContinuingDimension && Engine.TryPendingDimension(point, out var span))
                return $"Chain  {Length(span.Length / Engine.PendingMeasurementScale(point))} · Enter to finish";
            if (Engine.DimensionEnd is not null && Engine.TryPendingDimension(point, out var placed))
                return $"Place  {Length(placed.Length / Engine.PendingMeasurementScale(point))}    Offset  {Length(placed.Offset)}";
            static string Degrees(double radians) => DraftingNumbers.Compact(radians * 180 / Math.PI, 2) + "°";
            var dx = point.X - anchor.X;
            var dy = point.Y - anchor.Y;
            if (_target.Value is { AngleText: { } rotation, Distance: null })
                return $"Rotation  {rotation}°";
            if (Engine.ArcEllipse is { } oval)
            {
                if (_constructionError is not null) return _constructionError;
                if (Engine.EllipseStart is null) return $"Start  {Degrees(oval.Parameter(point))} · {Engine.EllipsePrompt}";
                return Engine.TryPendingEllipticalArc(point, _target.Value.Distance, out var portion)
                    ? $"Sweep  {Degrees(portion.SweepAngle)} · {Engine.EllipsePrompt}" : Engine.EllipsePrompt;
            }
            if (_target.Value.Distance is { } typedDistance)
            {
                var input = CommandText!.Trim();
                var separator = input.IndexOf('<');
                if (separator >= 0 || _target.Value.AngleText is not null)
                {
                    var length = separator > 0
                        ? $"{input[..separator]} {DimensionGeometry.UnitSymbol(Drawing!.Units)}"
                        : Length(typedDistance);
                    var angleHint = _target.Value.AngleText is { } angleText
                        ? $"Angle  {angleText}°"
                        : $"Enter angle  {input[(separator + 1)..]}…";
                    return $"{MeasurementLabel}  {length}    {angleHint}";
                }
                var direction = ActiveTool == "Circle" || Engine.EllipseAxis is not null || _grip?.IsRadius == true
                    ? "" : $"    {Degrees(Math.Atan2(dy, dx))}";
                return $"{MeasurementLabel}  {input} {DimensionGeometry.UnitSymbol(Drawing!.Units)}{direction}";
            }
            var distance = EntityGeometry.Distance(anchor, point);
            if (_grip is { } grip)
            {
                if (point == grip.Grip.Position) return "Drag or click to place · Esc to cancel";
                if (_gripPreview is { Kind: EntityKind.Rectangle, Points: var corners })
                    return $"W  {Length(EntityGeometry.Distance(corners[0], corners[1]))}    H  {Length(EntityGeometry.Distance(corners[0], corners[3]))}";
                return grip.IsRadius ? $"Radius  {Length(distance)}" :
                    $"{grip.Measurement}  {Length(distance)}    {Degrees(Math.Atan2(dy, dx))}";
            }
            switch (ActiveTool)
            {
                case "Polygon":
                    return $"{Engine.Polygon.Sides} sides    {MeasurementLabel}  {Length(distance)}    {Degrees(Math.Atan2(dy, dx))}";
                case "EllipticalArc":
                case "Ellipse":
                    if (_constructionError is not null) return _constructionError;
                    return Engine.TryPendingEllipse(point, null, out var ellipse)
                        ? $"First radius  {Length(ellipse.RadiusX)}    Second radius  {Length(ellipse.RadiusY)}"
                        : $"First radius  {Length(distance)}    {Degrees(Math.Atan2(dy, dx))}";
                case "Circle":
                    return $"Radius  {Length(distance)}";
                case "Rectangle":
                    if (EditingMeasurement)
                    {
                        var (width, height) = MeasurementFields(CommandText);
                        string Side(string text, double delta) => text.Length == 0
                            ? Length(Math.Abs(delta)) : $"{text} {DimensionGeometry.UnitSymbol(Drawing!.Units)}";
                        return $"W  {Side(width, dx)}    H  {Side(height, dy)}";
                    }
                    return $"W  {Length(Math.Abs(dx))}    H  {Length(Math.Abs(dy))}";
                case "Arc" when _arcStart is null:
                    return Engine.ArcPointPrompt;
                case "Arc":
                    return Engine.TryPendingArc(point, out var arc, out _)
                        ? $"Radius  {Length(arc.Radius)}    {Degrees(arc.SweepAngle)}"
                        : "Move off the line between the points";
                case "Rotate" when _pivot is { } pivot:
                    if (EntityGeometry.Distance(pivot, anchor) < 1e-9) return "Press Esc and pick a reference away from the pivot";
                    var angle = EntityGeometry.AngleBetween(pivot, anchor, point);
                    return double.IsFinite(angle) ? $"Rotation  {Degrees(angle)}" : "Choose points away from pivot";
                case "Scale" when _pivot is { } pivot:
                    if (EntityGeometry.Distance(pivot, anchor) < 1e-9) return "Press Esc and pick a reference away from the pivot";
                    var factor = EntityGeometry.ScaleBetween(pivot, anchor, point);
                    return double.IsFinite(factor) && factor > 0
                        ? $"Scale  {DraftingNumbers.Compact(factor, 4)}×"
                        : "Choose points away from pivot";
                case "Rotate" or "Scale":
                    return "Select editable geometry";
                case "Move" or "Copy" or "Stretch" or "Array":
                    return Math.Abs(dx) < 1e-9 && Math.Abs(dy) < 1e-9
                        ? "Pick a target away from the base point"
                        : $"{ActiveTool}    ΔX  {Length(dx)}    ΔY  {Length(dy)}";
                case "Dimension":
                    return $"Distance  {Length(distance)}";
                case "DimHorizontal":
                    return dx == 0 ? "Choose a different X" : $"Width  {Length(Math.Abs(dx))}";
                case "DimVertical":
                    return dy == 0 ? "Choose a different Y" : $"Height  {Length(Math.Abs(dy))}";
                case "Bezier":
                    return Engine.BezierPrompt;
                case "Spline":
                    return Engine.Vertices.Count >= 3
                        ? "Next fit point · Enter to finish · Ctrl+Enter to close"
                        : $"Fit point {Engine.Vertices.Count + 1} of 3 minimum · Chord  {Length(distance)}";
                case "Polyline" when distance == 0 && Engine.Vertices.Count > 1:
                    return "Next vertex or Enter to finish";
                case "Mirror":
                    return distance < 1e-9 ? "Pick a different second axis point" : $"Axis  {Length(distance)}    {Degrees(Math.Atan2(dy, dx))}";
                default:
                    return distance == 0 ? "Pick next point" : $"Length  {Length(distance)}    {Degrees(Math.Atan2(dy, dx))}";
            }
        }
    }

    private void DrawCommandAnchors(DrawingContext context)
    {
        if (_pivot is { } pivot) DrawPivotGuides(context, pivot);
        if (_arcStart is { } start) DrawAnchor(context, ToScreen(start));
        if (Engine.EllipseAxis is { } axis) DrawAnchor(context, ToScreen(axis));
        if (Engine.DimensionEnd is { } end) DrawAnchor(context, ToScreen(end));
        if (Engine.FirstAnglePoint is { } ray && ray != _anchor) DrawAnchor(context, ToScreen(ray));
        if (_anchor is { } anchor)
        {
            if (ActiveTool is "Move" or "Copy" or "Stretch" or "Array" or "Mirror") DrawFixedPoint(context, ToScreen(anchor));
            else DrawAnchor(context, ToScreen(anchor));
        }
    }

    private void DrawTargetReadout(DrawingContext context, Point point, Point mouse, bool snapped, string targetMode, Point? aim)
    {
        var onScreen = new Rect(Bounds.Size).Contains(point);
        var mode = onScreen ? targetMode : $"{targetMode} (off screen)";
        if (_grip is not null && mode != "Grip") mode = $"Grip · {mode}";
        DrawReadout(context, onScreen ? point : mouse, snapped, mode, ToolHint, CursorPositionText, aim);
    }

    private void DrawAnchor(DrawingContext context, Point point)
    {
        if (!MarkerVisible(point, 11)) return;
        var pen = new Pen(SnapColor, 1.5);
        context.DrawEllipse(null, Outline, point, 6, 6);
        context.DrawEllipse(null, pen, point, 6, 6);
        context.DrawLine(pen, point.WithX(point.X - 9), point.WithX(point.X + 9));
        context.DrawLine(pen, point.WithY(point.Y - 9), point.WithY(point.Y + 9));
    }

    private string MeasurementPrompt()
    {
        var (first, second) = CanEnterDirection ? (_grip?.Measurement.ToLowerInvariant() ?? "length", "angle")
            : ActiveTool == "Chamfer" ? ("D1", "D2") : ("width", "height");
        var (current, next) = EditingSecondField ? (second, first) : (first, second);
        var fields = MeasurementFields(EditingMeasurement ? CommandText : null);
        if (_measurementError is not null)
        {
            if (!CanEnterDirection || _target?.AngleText is not null) return _measurementError;
            if (fields.First.Length == 0 && !EditingSecondField) return $"Type {first} or Tab for {second}";
            return $"Tab for {next} or Esc to clear";
        }
        if ((EditingSecondField ? fields.Second : fields.First).Length == 0)
            return $"Type {current} or Tab for {next}";
        var flat = ActiveTool == "Rectangle" && (_target?.Point.X == _anchor?.X || _target?.Point.Y == _anchor?.Y);
        return flat ? $"Tab for {next} or move mouse" : $"Tab for {next} or Enter to set";
    }

    private void DrawReadout(DrawingContext context, Point point, bool snapped, string mode, string? hint,
        string? coordinates = null, Point? aim = null)
    {
        var maxWidth = Math.Max(1, Bounds.Width - 30); // Two 5 px margins and 10 px padding per side.
        var fontSize = ReadoutResource("DfDetailSize", 12d);
        var uiFont = TextElement.GetFontFamily(this);
        var normal = ReadoutResource<IBrush>("DfText", Brushes.White);
        var targetText = ReadoutResource<IBrush>("DfAccentText", TargetColor);
        var snap = ReadoutResource<IBrush>("DfWarning", SnapColor);
        FormattedText Text(string text, IBrush brush, FontWeight weight = FontWeight.Normal, FontFamily? font = null) =>
            new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(font ?? uiFont, FontStyle.Normal, weight), fontSize, brush)
            { MaxTextWidth = maxWidth };

        var title = Text(mode, snapped ? snap : targetText, FontWeight.SemiBold);
        var position = coordinates is null ? null : Text(coordinates, normal, font: ReadoutResource("DfCodeFont", uiFont));
        var measure = hint is null ? null : Text(hint, normal, FontWeight.SemiBold);
        if (HasMeasurementPair && measure is not null && hint is not null && (ActiveTool == "Rectangle" || EditingMeasurement))
        {
            var split = hint.IndexOf("    ", StringComparison.Ordinal);
            if (split > 0)
                measure.SetForegroundBrush(targetText, EditingSecondField ? split : 0, EditingSecondField ? hint.Length - split : split);
        }
        var direction = DirectionText is { } source ? Text(source, snap) : null;
        var action = MeasurementLabel switch
        {
            _ when ActiveTool == "Arc" && _arcStart is not null => $"    ·    {Engine.ArcPointPrompt}",
            null => "",
            _ when (Engine.IsPlacingGear || _grip is not null) && _measurementError is not null => "    ·    Esc to cancel",
            _ when HasMeasurementPair => $"    ·    {MeasurementPrompt()}",
            _ when _measurementError is not null => "    ·    Esc to clear",
            _ when EditingMeasurement => "    ·    Enter to set",
            "Rotation" => "    ·    Type angle",
            var label => $"    ·    Type {label.ToLowerInvariant()}"
        };
        var reference = !_zoomWindow && ReferenceText is { } value
            ? Text(value + action, ReadoutResource("DfSecondary", normal)) : null;
        var stacked = position is not null && title.Width + 12 + position.Width > maxWidth;
        var headingWidth = position is null ? title.Width : stacked
            ? Math.Max(title.Width, position.Width) : title.Width + 12 + position.Width;
        var headingHeight = stacked ? title.Height + 4 + position!.Height : Math.Max(title.Height, position?.Height ?? 0);
        var width = Math.Max(Math.Max(headingWidth, direction?.Width ?? 0),
            Math.Max(measure?.Width ?? 0, reference?.Width ?? 0)) + 20;
        var height = 12 + headingHeight + (measure?.Height + 4 ?? 0) + (direction?.Height + 4 ?? 0) + (reference?.Height + 4 ?? 0);

        var origin = _chamferPreview is { } chamfer
            ? new Rect(ToScreen(chamfer.Bevel.Points[0]), ToScreen(chamfer.Bevel.Points[1])).Center
            : _filletPreview is { } fillet ? ToScreen(fillet.Arc.Points[1])
            : _pivot is { } pivot ? ToScreen(pivot)
            : _anchor is { } anchor ? ToScreen(anchor) : point;
        var box = new Rect(
            ReadoutOffset(point.X, origin.X, width, Bounds.Width),
            ReadoutOffset(point.Y, origin.Y, height, Bounds.Height), width, height);
        bool CoversMarker(Rect rect) =>
            (_chamferPreview is { } cut && (rect.Inflate(8).Contains(origin) ||
                cut.Bevel.Points.Any(p => rect.Inflate(8).Contains(ToScreen(p))))) ||
            (_filletPreview is { } corner && corner.Arc.Points.Any(p => rect.Inflate(8).Contains(ToScreen(p)))) ||
            ((_grip is not null || _pivot is not null || ActiveTool is "Move" or "Copy" or "Stretch" or "Array" or "Mirror") && (rect.Inflate(12).Contains(origin) ||
                (_anchor is { } referencePoint && rect.Inflate(10).Contains(ToScreen(referencePoint))))) ||
            (_lastPointerPosition is { } mouse && rect.Inflate(8).Contains(mouse)) ||
            (aim is { } marker && rect.Inflate(10).Contains(marker));

        if (CoversMarker(box))
        {
            var aboveOrBelow = box.WithY(ReadoutOffset(point.Y, box.Center.Y, height, Bounds.Height));
            var leftOrRight = box.WithX(ReadoutOffset(point.X, box.Center.X, width, Bounds.Width));
            if (!CoversMarker(aboveOrBelow)) box = aboveOrBelow;
            else if (!CoversMarker(leftOrRight)) box = leftOrRight;
            else box = aboveOrBelow.WithX(leftOrRight.X);
        }
        // Keep the outline visible while picking its center or aiming a tooth.
        if (PendingGear is { } gear)
        {
            var center = ToScreen(gear.Center);
            AvoidPreview(new Rect(center, center).Inflate(gear.TipRadius * EffectiveZoom + 12), box.Center, center);
        }
        else if (Engine.TranslationSourceBounds is { } bounds && _anchor is not null &&
            _measurementError is null && _target is { } target && point == ToScreen(target.Point))
        {
            var delta = point - origin;
            var preview = new Rect(ToScreen(new(bounds.Left, bounds.Top)) + delta,
                ToScreen(new(bounds.Right, bounds.Bottom)) + delta).Inflate(18);
            if (preview.Contains(point)) AvoidPreview(preview, point, origin);
        }

        void AvoidPreview(Rect preview, Point cursor, Point referencePoint)
        {
            if (!preview.Intersects(box)) return;
            var vertical = box.WithY(cursor.Y < referencePoint.Y ? preview.Top - height : preview.Bottom);
            var horizontal = box.WithX(cursor.X < referencePoint.X ? preview.Left - width : preview.Right);
            var available = new Rect(Bounds.Size).Deflate(5);
            if (available.Contains(vertical) && !CoversMarker(vertical)) box = vertical;
            else if (available.Contains(horizontal) && !CoversMarker(horizontal)) box = horizontal;
        }

        var background = ReadoutResource<IBrush>("DfOverlay", Brushes.Black);
        var border = ReadoutResource<IBrush>("DfStrongBorder", Brushes.Gray);
        context.DrawRectangle(background, new Pen(border), box, 5, 5);

        var line = box.TopLeft + new Point(10, 6);
        context.DrawText(title, line);
        if (position is not null)
            context.DrawText(position, stacked ? line.WithY(line.Y + title.Height + 4) : line.WithX(line.X + title.Width + 12));
        line = line.WithY(line.Y + headingHeight + 4);
        if (measure is not null)
        {
            context.DrawText(measure, line);
            line = line.WithY(line.Y + measure.Height + 4);
        }
        if (direction is not null)
        {
            context.DrawText(direction, line);
            line = line.WithY(line.Y + direction.Height + 4);
        }
        if (reference is not null) context.DrawText(reference, line);
    }

    private double ReadoutOffset(double target, double origin, double size, double available)
    {
        var gap = _zoomWindow || HasPointBadge ? BadgeClearance : 18;
        const double margin = 5;
        var before = target - gap - size;
        var after = target + gap;
        var limit = Math.Max(margin, available - size - margin);
        // Prefer the outside of the pending shape. Flip near an edge, then clamp
        // for narrow viewports where neither side can fit the full readout.
        if (before >= margin && (target < origin || after > limit)) return before;
        return Math.Clamp(after, margin, limit);
    }
}
