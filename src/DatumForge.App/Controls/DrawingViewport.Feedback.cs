using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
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

    public string? ReferenceText
    {
        get
        {
            if (_anchor is not { } anchor) return null;
            var label = ActiveTool switch
            {
                "Circle" => "Center",
                "Rectangle" => "Corner",
                "Polyline" => $"Vertex {_polyline.Vertices.Count}",
                "Text" => "Insertion",
                "Move" or "Copy" => "Base",
                "Rotate" or "Scale" => "Reference",
                "Mirror" => "Axis start",
                "Arc" when _arcThrough is not null => "Through",
                _ => "Start"
            };
            return $"{label}  ({FormatPoint(anchor)})";
        }
    }

    public string? ToolHint
    {
        get
        {
            if (IsAwaitingTextEntry) return "Enter text in the command bar";
            if (_target is not { Point: var point }) return null;
            if (_anchor is not { } anchor)
                return ActiveTool switch
                {
                    "Circle" => "Pick center",
                    "Rectangle" => "Pick first corner",
                    "Text" => "Pick insertion point",
                    "Move" or "Copy" => "Pick base point",
                    "Rotate" or "Scale" => "Pick reference point",
                    "Mirror" => "Pick first axis point",
                    _ => "Pick start point"
                };

            string Length(double value) => DimensionGeometry.FormatLength(value, Drawing!.Units);
            static string Degrees(double radians) => FormattableString.Invariant($"{radians * 180 / Math.PI:0.##;-0.##;0}°");
            var dx = point.X - anchor.X;
            var dy = point.Y - anchor.Y;
            var distance = EntityGeometry.Distance(anchor, point);
            switch (ActiveTool)
            {
                case "Circle":
                    return $"Radius  {Length(distance)}";
                case "Rectangle":
                    return $"W  {Length(Math.Abs(dx))}    H  {Length(Math.Abs(dy))}";
                case "Arc" when _arcThrough is null:
                    return "Pick a point on the arc";
                case "Arc":
                    return _arcStart is { } start && ArcGeometry.TryCreate(start, anchor, point, out var arc)
                        ? $"Radius  {Length(arc.Radius)}    {Degrees(arc.SweepAngle)}"
                        : "Pick a non-collinear end point";
                case "Rotate" when _pivot is { } pivot:
                    var angle = EntityGeometry.AngleBetween(pivot, anchor, point);
                    return double.IsFinite(angle) ? $"Rotation  {Degrees(angle)}" : "Choose points away from pivot";
                case "Scale" when _pivot is { } pivot:
                    var factor = EntityGeometry.ScaleBetween(pivot, anchor, point);
                    return double.IsFinite(factor) && factor > 0
                        ? FormattableString.Invariant($"Scale  {factor:0.####}×")
                        : "Choose points away from pivot";
                case "Rotate" or "Scale":
                    return "Select editable geometry";
                case "Move" or "Copy":
                    return $"ΔX  {Length(dx)}    ΔY  {Length(dy)}";
                case "Dimension":
                    return $"Distance  {Length(distance)}";
                case "Polyline" when distance == 0 && _polyline.CanComplete:
                    return "Next vertex or Enter to finish";
                default:
                    var label = ActiveTool == "Mirror" ? "Axis" : "Length";
                    return distance == 0 ? "Pick next point" : $"{label}  {Length(distance)}    {Degrees(Math.Atan2(dy, dx))}";
            }
        }
    }

    private void DrawPointerFeedback(DrawingContext context)
    {
        if (_pivot is { } pivot)
        {
            var center = ToScreen(pivot);
            if (_anchor is { } reference) context.DrawLine(Guide, center, ToScreen(reference));
            if (_target is { } target) context.DrawLine(Guide, center, ToScreen(target.Point));
            DrawAnchor(context, center);
        }
        if (_arcThrough is not null && _arcStart is { } start) DrawAnchor(context, ToScreen(start));
        if (_anchor is { } anchor) DrawAnchor(context, ToScreen(anchor));
        if (_lastPanPosition is not null) return;

        if (_target is not { } resolved || _lastPointerPosition is not { } mouse)
        {
            if (_anchor is { } origin)
                DrawReadout(context, ToScreen(origin), SnapColor, ActiveTool, IsAwaitingTextEntry ? ToolHint : null);
            return;
        }

        var point = ToScreen(resolved.Point);
        var accent = resolved.ObjectKind is null ? TargetColor : SnapColor;
        var offset = mouse - point;
        var separation = offset.X * offset.X + offset.Y * offset.Y;
        if (separation > 18 * 18)
            context.DrawLine(Guide, mouse, point);

        // A dark outline keeps the cursor legible over light backgrounds and grips.
        void Marker(IPen pen)
        {
            const double arm = 14;
            var gap = resolved.ObjectKind is null ? 4 : 10;
            context.DrawLine(pen, point.WithX(point.X - arm), point.WithX(point.X - gap));
            context.DrawLine(pen, point.WithX(point.X + gap), point.WithX(point.X + arm));
            context.DrawLine(pen, point.WithY(point.Y - arm), point.WithY(point.Y - gap));
            context.DrawLine(pen, point.WithY(point.Y + gap), point.WithY(point.Y + arm));
            if (resolved.ObjectKind is { } kind) DrawObjectSnapMarker(context, point, kind, pen);
        }
        Marker(Outline);
        Marker(new Pen(accent, 1.75));
        context.DrawEllipse(accent, new Pen(Brushes.Black), point, 2.5, 2.5);
        var onScreen = new Rect(Bounds.Size).Contains(point);
        var mode = onScreen ? resolved.Mode : $"{resolved.Mode} (off screen)";
        DrawReadout(context, onScreen ? point : mouse, accent, mode, ToolHint, CursorPositionText);
        if (!onScreen || separation > 25)
        {
            if (!onScreen || separation > 18 * 18)
                context.DrawEllipse(null, new Pen(Brushes.White), mouse, 6, 6);
            context.DrawEllipse(Brushes.White, new Pen(Brushes.Black, 1.5), mouse, 2.5, 2.5);
        }
    }

    private static void DrawAnchor(DrawingContext context, Point point)
    {
        var pen = new Pen(SnapColor, 1.5);
        context.DrawEllipse(null, Outline, point, 6, 6);
        context.DrawEllipse(null, pen, point, 6, 6);
        context.DrawLine(pen, point.WithX(point.X - 9), point.WithX(point.X + 9));
        context.DrawLine(pen, point.WithY(point.Y - 9), point.WithY(point.Y + 9));
    }

    private void DrawReadout(DrawingContext context, Point point, IBrush accent, string mode, string? hint, string? coordinates = null)
    {
        FormattedText Text(string text, IBrush brush, FontWeight weight = FontWeight.Normal) =>
            new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Inter", FontStyle.Normal, weight), 12, brush);

        var title = Text(mode, accent, FontWeight.SemiBold);
        var position = coordinates is null ? null : Text(coordinates, Brushes.White);
        var measure = hint is null ? null : Text(hint, Brushes.White, FontWeight.SemiBold);
        var reference = ReferenceText is { } value ? Text(value, ReferenceColor) : null;
        var width = Math.Max(title.Width + (position is null ? 0 : 12 + position.Width),
            Math.Max(measure?.Width ?? 0, reference?.Width ?? 0)) + 20;
        var height = 12 + title.Height + (measure?.Height + 4 ?? 0) + (reference?.Height + 4 ?? 0);

        var origin = _anchor is { } anchor ? ToScreen(anchor) : point;
        var box = new Rect(
            ReadoutOffset(point.X, origin.X, width, Bounds.Width),
            ReadoutOffset(point.Y, origin.Y, height, Bounds.Height), width, height);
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
