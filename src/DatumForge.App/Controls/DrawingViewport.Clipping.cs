using Avalonia;
using Avalonia.Media;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    // Keep caps and antialiasing just outside the final viewport clip.
    private Rect StrokeBounds(IPen pen) => new Rect(Bounds.Size).Inflate(pen.Thickness / 2 + 2);

    private bool MarkerVisible(Point point, double size) => new Rect(Bounds.Size).Inflate(size).Contains(point);

    // A generous envelope avoids shaping distant labels. Use measured bounds near the viewport.
    private static double TextEnvelope(string text, double fontSize) => 8 * fontSize * (text.Length + 1);

    private bool MayShowText(Point point, string text, double fontSize) =>
        MarkerVisible(point, TextEnvelope(text, fontSize));

    private (double World, double Pixels) RenderPadding(DrawingEntity entity)
    {
        // The index survives zoom changes. Include lettering, elbows and padding in drawing units.
        if (entity.Kind == EntityKind.Text)
            return (TextEnvelope(TextContent(entity), TextGeometry.Height(entity)), 0);
        if (Drawing is null || entity.Kind is not (EntityKind.Leader or EntityKind.Dimension)) return default;
        var mm = UnitsPerMillimeter;
        if (entity.Kind == EntityKind.Leader)
            return (TextEnvelope(LeaderGeometry.Label(entity, Drawing.Units, Drawing.DimensionStyle), LabelHeight) +
                (AnnotationLabel.ElbowMm + AnnotationLabel.LeaderGapMm + AnnotationLabel.PaddingMm) * mm, 0);
        if (DimensionGeometry.TryCreate(entity, out var dimension))
            return (TextEnvelope(DimensionLabel(dimension, entity.DimensionLabel, entity.MeasurementScale), LabelHeight) +
                (AnnotationLabel.ElbowMm + AnnotationLabel.DimensionGapMm + AnnotationLabel.PaddingMm) * mm, 0);
        return default;
    }

    private bool MayBeVisible(DrawingEntity entity, double thickness)
    {
        // Arcs can bulge past all three picks. Text and dimension labels have their own bounds.
        if (entity.Kind is EntityKind.Hatch or EntityKind.CenterMark or EntityKind.Bezier or EntityKind.Spline or EntityKind.Arc or EntityKind.Ellipse or EntityKind.EllipticalArc or EntityKind.Text or EntityKind.Leader or EntityKind.Dimension) return true;
        var margin = thickness / 2 + 5; // includes selection grips and hover strokes
        if (entity.Kind == EntityKind.Circle)
            return MarkerVisible(ToScreen(entity.Points[0]), margin + entity.Radius * (Layout?.Zoom ?? 1));

        // A segment can cross the viewport even with every vertex outside it.
        var clip = new Rect(Bounds.Size).Inflate(margin);
        var left = true;
        var right = true;
        var above = true;
        var below = true;
        foreach (var vertex in entity.Points)
        {
            var point = ToScreen(vertex);
            left &= point.X < clip.Left;
            right &= point.X > clip.Right;
            above &= point.Y < clip.Top;
            below &= point.Y > clip.Bottom;
            if (!left && !right && !above && !below) return true;
        }
        return false;
    }

    private static IPen AdvanceDashes(IPen pen, double distance)
    {
        if (distance == 0 || !double.IsFinite(distance) || pen.DashStyle is not { Dashes: { Count: > 0 } dashes } style)
            return pen;
        // Avalonia expresses both the offset and the dash pattern in pen widths.
        var offset = (style.Offset + distance / pen.Thickness) % dashes.Sum();
        return new Pen(pen.Brush, pen.Thickness, new DashStyle(dashes, offset), pen.LineCap, pen.LineJoin, pen.MiterLimit);
    }

    private void DrawSegment(DrawingContext context, IPen pen, Point first, Point last, double offset = 0)
    {
        var original = first;
        if (!ViewportClip.Segment(StrokeBounds(pen), ref first, ref last)) return;
        if (pen.DashStyle is not null && original != first)
            offset += double.Hypot(first.X - original.X, first.Y - original.Y);
        context.DrawLine(AdvanceDashes(pen, offset), first, last);
    }

    private void DrawFrame(DrawingContext context, IPen pen, Rect frame, IBrush? fill = null)
    {
        var clip = StrokeBounds(pen);
        if (!clip.Intersects(frame)) return;
        if (clip.Contains(frame))
        {
            context.DrawRectangle(fill, pen, frame);
            return;
        }

        // Intersect the fill independently so clipping never adds a border along a viewport edge.
        if (fill is not null) context.FillRectangle(fill, clip.Intersect(frame));
        DrawSegment(context, pen, frame.TopLeft, frame.TopRight);
        DrawSegment(context, pen, frame.TopRight, frame.BottomRight, frame.Width);
        DrawSegment(context, pen, frame.BottomRight, frame.BottomLeft, frame.Width + frame.Height);
        DrawSegment(context, pen, frame.BottomLeft, frame.TopLeft, 2 * frame.Width + frame.Height);
    }

    private void DrawArc(DrawingContext context, IPen pen, CadArc arc) =>
        DrawCurve(context, pen, ToScreen(arc.Center), arc.Radius * (Layout?.Zoom ?? 1), -arc.StartAngle, -arc.SweepAngle);

    private void DrawCurve(DrawingContext context, IPen pen, Point center, double radius,
        double start = 0, double sweep = Math.Tau)
    {
        var clip = StrokeBounds(pen);
        Span<ViewportClip.ArcSection> sections = stackalloc ViewportClip.ArcSection[ViewportClip.MaxArcSections];
        var count = ViewportClip.ArcSections(clip, center, radius, start, sweep, sections);
        if (count == 0) return;
        if (sweep == Math.Tau && sections[0].Length == Math.Tau)
        {
            context.DrawEllipse(null, pen, center, radius, radius);
            return;
        }

        // Join solid circles across angle zero. Dashed circles restart their pattern there.
        if (sweep == Math.Tau && pen.DashStyle is null && count > 1 && sections[0].Offset == 0 &&
            sections[count - 1].Offset + sections[count - 1].Length == Math.Tau)
        {
            var tail = sections[--count];
            sections[0] = new(tail.Offset, tail.Length + sections[0].Length);
        }

        var sign = Math.Sign(sweep);
        foreach (var section in sections[..count])
        {
            var angle = start + sign * section.Offset;
            var delta = sign * section.Length;
            var first = ViewportClip.CirclePoint(center, radius, angle);
            var last = ViewportClip.CirclePoint(center, radius, angle + delta);
            var geometry = new StreamGeometry();
            using (var path = geometry.Open())
            {
                path.BeginFigure(first, false);
                if (section.Length <= 0.5)
                {
                    // A short circular span is subpixel-accurate as a single cubic. Its control
                    // points stay local even when a nearly straight arc has a huge radius.
                    var handle = radius * (4d / 3 * Math.Tan(delta / 4));
                    var (sin1, cos1) = Math.SinCos(angle);
                    var (sin2, cos2) = Math.SinCos(angle + delta);
                    path.CubicBezierTo(first + new Vector(-sin1, cos1) * handle,
                        last - new Vector(-sin2, cos2) * handle, last);
                }
                else
                {
                    var direction = delta > 0 ? SweepDirection.Clockwise : SweepDirection.CounterClockwise;
                    path.ArcTo(last, new Size(radius, radius), 0, section.Length > Math.PI, direction);
                }
                path.EndFigure(false);
            }
            context.DrawGeometry(null, AdvanceDashes(pen, radius * section.Offset), geometry);
        }
    }
}
