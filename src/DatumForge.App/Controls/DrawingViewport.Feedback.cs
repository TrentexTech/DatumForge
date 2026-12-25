using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using static DatumForge.Core.Commands.DrawingCommandEngine;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    private static readonly ImmutableSolidColorBrush SnapColor = new(0xFFFFCA72);
    private static readonly ImmutableSolidColorBrush TargetColor = new(0xFF73E7BF);
    private static readonly ImmutableSolidColorBrush ReadoutBackground = new(0xF2151D23);
    private static readonly ImmutableSolidColorBrush ReferenceColor = new(0xFFB5C6D0);
    private static readonly ImmutablePen BorderPen = new(0xFF475B67);
    private static readonly ImmutablePen Outline = new(Brushes.Black, 3.5);
    private static readonly ImmutablePen Guide = new(0xFFA7B9C4, 1, new ImmutableDashStyle([2, 4], 0));

    public string? SnapModeText => _target?.Mode;
    public string? DirectionText => _target?.Direction is { } aim
        ? $"Aim  ·  {aim.Mode}  ({FormatPoint(aim.Point)})"
        : null;

    public string? ReferenceText
    {
        get
        {
            if (Engine.PickingPivotReference && _pivot is { } pivot) return $"Pivot  ({FormatPoint(pivot)})";
            if (_anchor is not { } anchor) return null;
            var label = ActiveTool switch
            {
                _ when _grip is { IsRadius: true } => "Center",
                _ when _grip is not null => "Reference",
                "Circle" or "DimRadius" or "DimDiameter" => "Center",
                "DimAngular" when Engine.PickingAngleLine => "First line",
                "DimAngular" or "DimAngular3P" when Engine.FirstAnglePoint != anchor => "Vertex",
                "Rectangle" => "Corner",
                "Polyline" => $"Vertex {Engine.Vertices.Count}",
                "Text" => "Insertion",
                "Move" or "Copy" => "Base",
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
            if (IsAwaitingTextEntry) return "Enter text in the command bar";
            if (_measurementError is not null && ActiveTool != "Rectangle" && _target?.Distance is null)
            {
                if (CanEnterDirection && MeasurementFields(CommandText) is ("", var angle) &&
                    TryNumber(angle.TrimEnd('°'), out _))
                {
                    return $"{MeasurementLabel}  …    Angle  {angle.TrimEnd('°')}°";
                }
                return $"{CommandText}   ·   {_measurementError}";
            }
            if (_target is not { Point: var point }) return null;
            if (ActiveTool is "DimAngular" or "DimAngular3P")
            {
                if (!Engine.PlacingAngle) return Engine.AngularPrompt;
                return Engine.TryPendingDimension(point, out var angular)
                    ? $"Place  {DimensionGeometry.Label(angular, Drawing!.Units)}    Radius  {Length(angular.AngleArc!.Value.Radius)}"
                    : "Choose a point away from the vertex";
            }
            if (ActiveTool is "DimRadius" or "DimDiameter")
            {
                if (_anchor is null) return Engine.RadialPrompt;
                return Engine.TryPendingRadialDimension(point, out var radial, out _)
                    ? $"Place  {DimensionGeometry.Label(radial, Drawing!.Units)}" : "Choose a point away from the center";
            }
            if (ActiveTool == "Split") return Engine.SplitPrompt;
            if (ActiveTool == "Trim") return _trimPreview is null ? _pathError : "Click to remove the red portion";
            if (ActiveTool == "Extend") return _extendPreview is { } extension
                ? $"Extend {(extension.AtStart ? "start" : "end")} to {FormatPoint(extension.To)}" : _pathError;
            if (_anchor is not { } anchor)
                return ActiveTool switch
                {
                    "Circle" => "Pick center",
                    "Rectangle" => "Pick first corner",
                    "Text" => "Pick insertion point",
                    "Move" or "Copy" => "Pick base point",
                    "Rotate" when Engine.UsesPickedPivot && _pivot is null => "Pick the rotation pivot",
                    "Scale" when Engine.UsesPickedPivot && _pivot is null => "Pick the scaling pivot",
                    "Rotate" or "Scale" when _pivot is null => "Select editable geometry first",
                    "Rotate" or "Scale" => "Pick a reference away from the pivot",
                    "Mirror" => "Pick first axis point",
                    _ => "Pick start point"
                };

            string Length(double value) => DimensionGeometry.FormatLength(value, Drawing!.Units);
            if (Engine.DimensionEnd is not null && Engine.TryPendingDimension(point, out var placed))
                return $"Place  {Length(placed.Length)}    Offset  {Length(placed.Offset)}";
            static string Degrees(double radians) => FormattableString.Invariant($"{radians * 180 / Math.PI:0.##;-0.##;0}°");
            var dx = point.X - anchor.X;
            var dy = point.Y - anchor.Y;
            if (_target.Value is { AngleText: { } rotation, Distance: null })
                return $"Rotation  {rotation}°";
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
                var direction = ActiveTool == "Circle" || _grip?.IsRadius == true ? "" : $"    {Degrees(Math.Atan2(dy, dx))}";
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
                        ? FormattableString.Invariant($"Scale  {factor:0.####}×")
                        : "Choose points away from pivot";
                case "Rotate" or "Scale":
                    return "Select editable geometry";
                case "Move" or "Copy":
                    return Math.Abs(dx) < 1e-9 && Math.Abs(dy) < 1e-9
                        ? "Pick a target away from the base point"
                        : $"{ActiveTool}    ΔX  {Length(dx)}    ΔY  {Length(dy)}";
                case "Dimension":
                    return $"Distance  {Length(distance)}";
                case "DimHorizontal":
                    return dx == 0 ? "Choose a different X" : $"Width  {Length(Math.Abs(dx))}";
                case "DimVertical":
                    return dy == 0 ? "Choose a different Y" : $"Height  {Length(Math.Abs(dy))}";
                case "Polyline" when distance == 0 && Engine.Vertices.Count > 1:
                    return "Next vertex or Enter to finish";
                case "Mirror":
                    return distance < 1e-9 ? "Pick a different second axis point" : $"Axis  {Length(distance)}    {Degrees(Math.Atan2(dy, dx))}";
                default:
                    return distance == 0 ? "Pick next point" : $"Length  {Length(distance)}    {Degrees(Math.Atan2(dy, dx))}";
            }
        }
    }

    private void DrawPointerFeedback(DrawingContext context)
    {
        if (Engine.IsSelectingTargets)
        {
            if (_lastPointerPosition is { } cursor && _lastPanPosition is null && _selectionDrag is null)
                DrawReadout(context, cursor, TargetColor, ActiveTool, ToolHint);
            return;
        }
        if (_pivot is { } pivot) DrawPivotGuides(context, pivot);
        if (_arcStart is { } start) DrawAnchor(context, ToScreen(start));
        if (Engine.DimensionEnd is { } end) DrawAnchor(context, ToScreen(end));
        if (Engine.FirstAnglePoint is { } ray && ray != _anchor) DrawAnchor(context, ToScreen(ray));
        if (_anchor is { } anchor)
        {
            if (ActiveTool is "Move" or "Copy" or "Mirror") DrawFixedPoint(context, ToScreen(anchor));
            else DrawAnchor(context, ToScreen(anchor));
        }
        if (_lastPanPosition is not null) return;

        if (_target is not { } resolved)
        {
            if (_anchor is { } origin)
                DrawReadout(context, ToScreen(origin), SnapColor, _grip is null ? ActiveTool : "Grip", ToolHint);
            return;
        }

        var point = ToScreen(resolved.Point);
        var mouse = _lastPointerPosition ?? point;
        var accent = resolved.ObjectKind is null ? TargetColor : SnapColor;
        var aim = resolved.Direction is { } direction ? ToScreen(direction.Point) : point;
        var separation = double.Hypot(mouse.X - aim.X, mouse.Y - aim.Y);
        if (separation > 18)
            DrawSegment(context, Guide, mouse, aim);
        // Continue the construction line out to the point supplying the angle.
        // When that point is inside the typed length the preview already reaches it.
        if (resolved.Direction is { } source && _anchor is { } startPoint &&
            EntityGeometry.Distance(startPoint, source.Point) > resolved.Distance)
            DrawSegment(context, Guide, point, aim);

        // A dark outline keeps the cursor legible over light backgrounds and grips.
        var sharedTarget = resolved.Direction is not null && double.Hypot(aim.X - point.X, aim.Y - point.Y) < 3;
        void Marker(IPen pen)
        {
            const double arm = 14;
            var gap = resolved.ObjectKind is null && !sharedTarget ? 4 : 10;
            context.DrawLine(pen, point.WithX(point.X - arm), point.WithX(point.X - gap));
            context.DrawLine(pen, point.WithX(point.X + gap), point.WithX(point.X + arm));
            context.DrawLine(pen, point.WithY(point.Y - arm), point.WithY(point.Y - gap));
            context.DrawLine(pen, point.WithY(point.Y + gap), point.WithY(point.Y + arm));
            if (resolved.ObjectKind is { } kind) ObjectSnapIcon.Draw(context, point, kind, pen);
        }
        if (MarkerVisible(point, 16))
        {
            Marker(Outline);
            Marker(new Pen(accent, 1.75));
            context.DrawEllipse(accent, new Pen(Brushes.Black), point, 2.5, 2.5);
        }
        var onScreen = new Rect(Bounds.Size).Contains(point);
        var mode = onScreen ? resolved.Mode : $"{resolved.Mode} (off screen)";
        if (_grip is not null && mode != "Grip") mode = $"Grip · {mode}";
        DrawReadout(context, onScreen ? point : mouse, accent, mode, ToolHint, CursorPositionText,
            resolved.Direction is null ? null : aim);
        if (resolved.Direction is { } snap && MarkerVisible(aim, 10))
            DrawDirectionSnap(context, aim, snap.ObjectKind, sharedTarget);
        var aimVisible = new Rect(Bounds.Size).Contains(aim);
        if (_lastPointerPosition is not null && (separation > 5 || !aimVisible))
        {
            if (separation > 18 || !aimVisible)
                context.DrawEllipse(null, new Pen(Brushes.White), mouse, 6, 6);
            context.DrawEllipse(Brushes.White, new Pen(Brushes.Black, 1.5), mouse, 2.5, 2.5);
        }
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
        var (first, second) = CanEnterDirection ? (_grip?.Measurement.ToLowerInvariant() ?? "length", "angle") : ("width", "height");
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

    private void DrawReadout(DrawingContext context, Point point, IBrush accent, string mode, string? hint,
        string? coordinates = null, Point? aim = null)
    {
        FormattedText Text(string text, IBrush brush, FontWeight weight = FontWeight.Normal) =>
            new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Inter", FontStyle.Normal, weight), 12, brush);

        var title = Text(mode, accent, FontWeight.SemiBold);
        var position = coordinates is null ? null : Text(coordinates, Brushes.White);
        var measure = hint is null ? null : Text(hint, Brushes.White, FontWeight.SemiBold);
        if (HasMeasurementPair && measure is not null && hint is not null && (ActiveTool == "Rectangle" || EditingMeasurement))
        {
            var split = hint.IndexOf("    ", StringComparison.Ordinal);
            if (split > 0)
                measure.SetForegroundBrush(TargetColor, EditingSecondField ? split : 0, EditingSecondField ? hint.Length - split : split);
        }
        var direction = DirectionText is { } source ? Text(source, SnapColor) : null;
        var action = MeasurementLabel switch
        {
            _ when ActiveTool == "Arc" && _arcStart is not null => $"    ·    {Engine.ArcPointPrompt}",
            null => "",
            _ when _grip is not null && _measurementError is not null => "    ·    Esc to cancel",
            _ when HasMeasurementPair => $"    ·    {MeasurementPrompt()}",
            _ when _measurementError is not null => "    ·    Esc to clear",
            _ when EditingMeasurement => "    ·    Enter to set",
            "Rotation" => "    ·    Type angle",
            var label => $"    ·    Type {label.ToLowerInvariant()}"
        };
        var reference = !_zoomWindow && ReferenceText is { } value ? Text(value + action, ReferenceColor) : null;
        var width = Math.Max(title.Width + (position is null ? 0 : 12 + position.Width),
            Math.Max(measure?.Width ?? 0, reference?.Width ?? 0)) + 20;
        var height = 12 + title.Height + (measure?.Height + 4 ?? 0) + (reference?.Height + 4 ?? 0);
        if (direction is not null)
        {
            width = Math.Max(width, direction.Width + 20);
            height += direction.Height + 4;
        }

        var origin = _pivot is { } pivot ? ToScreen(pivot)
            : _anchor is { } anchor ? ToScreen(anchor) : point;
        var box = new Rect(
            ReadoutOffset(point.X, origin.X, width, Bounds.Width),
            ReadoutOffset(point.Y, origin.Y, height, Bounds.Height), width, height);
        bool CoversMarker(Rect rect) =>
            ((_grip is not null || _pivot is not null || ActiveTool is "Move" or "Copy" or "Mirror") && (rect.Inflate(12).Contains(origin) ||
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
        // Slide the readout past the translated outline when an edge forces it back over the preview.
        if (Engine.TranslationSourceBounds is { } bounds && _anchor is not null &&
            _measurementError is null && _target is { } target && point == ToScreen(target.Point))
        {
            var delta = point - origin;
            var preview = new Rect(ToScreen(new(bounds.Left, bounds.Top)) + delta,
                ToScreen(new(bounds.Right, bounds.Bottom)) + delta).Inflate(18);
            if (preview.Contains(point) && preview.Intersects(box))
            {
                var vertical = box.WithY(point.Y < origin.Y ? preview.Top - height : preview.Bottom);
                var horizontal = box.WithX(point.X < origin.X ? preview.Left - width : preview.Right);
                var available = new Rect(Bounds.Size).Deflate(5);
                if (available.Contains(vertical) && !CoversMarker(vertical)) box = vertical;
                else if (available.Contains(horizontal) && !CoversMarker(horizontal)) box = horizontal;
            }
        }
        context.DrawRectangle(ReadoutBackground, BorderPen, box, 5, 5);

        var line = box.TopLeft + new Point(10, 6);
        context.DrawText(title, line);
        if (position is not null) context.DrawText(position, line.WithX(line.X + title.Width + 12));
        line = line.WithY(line.Y + title.Height + 4);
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

    private static double ReadoutOffset(double target, double origin, double size, double available)
    {
        const double gap = 18;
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
