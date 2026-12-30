using System.Xml.Linq;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Export;

public sealed partial class SvgDrawingExporter
{
    private XElement Text(CadPoint origin, string content, double height, double rotation, bool dimension = false,
        TextPlacement? placement = null)
    {
        var lines = content.ReplaceLineEndings("\n").Split('\n');
        var angle = TextGeometry.NormalizeDegrees(rotation);
        var (sin, cos) = double.SinCosPi(angle / 180);
        var text = new XElement(Svg + "text", new XAttribute("fill", "currentColor"), new XAttribute("stroke", "none"),
            new XAttribute("font-size", N(height)), new XAttribute(XNamespace.Xml + "space", "preserve"));
        if (angle != 0) text.SetAttributeValue("transform", $"rotate({N(-angle)} {N(origin.X)} {N(-origin.Y)})");
        if (lines.Length > 1) placement = null;
        if (placement is not null)
        {
            text.SetAttributeValue("text-anchor", placement.Horizontal switch
            {
                TextJustification.Center => "middle",
                TextJustification.Right => "end",
                _ => "start"
            });
            // SVG uses a font baseline. Preserve the editable CAD line box separately.
            text.SetAttributeValue("data-vertical-align", placement.Vertical);
            text.SetAttributeValue("data-line-height-em", N(placement.HeightInEms));
        }

        // Match the model's text box across font substitutions. Include space for accents and descenders.
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.Length == 0) continue;
            var baseline = ((lines.Length - 1 - i) * 1.2 + .2) * height;
            var width = placement?.WidthInEms * height ??
                (!dimension && _textWidths.TryGetValue(line, out var ems) && ems > 0 && double.IsFinite(ems)
                    ? ems * height : TextGeometry.Width(line, height));
            var run = lines.Length == 1 ? text : new XElement(Svg + "tspan");
            run.SetAttributeValue("x", N(origin.X + TextGeometry.DistanceFromLeft(placement?.Horizontal ?? TextJustification.Left, width)));
            run.SetAttributeValue("y", N(-origin.Y - baseline));
            run.SetAttributeValue("textLength", N(width));
            run.SetAttributeValue("lengthAdjust", "spacingAndGlyphs");
            run.Value = line;
            if (run != text) text.Add(run);
            foreach (var x in new[] { -.1 * height, width + .1 * height })
                foreach (var y in new[] { baseline - .35 * height, baseline + 1.1 * height })
                    Include(new(origin.X + x * cos - y * sin, origin.Y + x * sin + y * cos));
        }
        return text;
    }

    private XElement CenterAnnotation(DrawingEntity entity, DrawingLayer layer)
    {
        var p = entity.Points;
        var group = new XElement(Svg + "g", new XAttribute("data-dimension", entity.Kind),
            new XAttribute("data-references", $"{N(p[0].X)},{N(-p[0].Y)} {N(p[1].X)},{N(-p[1].Y)}"));
        if (entity.Kind == EntityKind.CenterMark)
        {
            var tips = CenterGeometry.Tips(p[0], p[1]);
            foreach (var i in new[] { 0, 2 })
            {
                var arm = Line(tips[i], tips[i + 1]);
                arm.SetAttributeValue("stroke-dasharray", "none");
                group.Add(arm);
            }
        }
        else
        {
            var line = Line(p[0], p[1]);
            var pattern = LinePatterns.Dashes(CadLineType.Center);
            var width = layer.LineWeightMm / _mmPerUnit;
            line.SetAttributeValue("stroke-dasharray", string.Join(' ', pattern.Select(d => N(d * width))));
            line.SetAttributeValue("stroke-dashoffset", N(pattern[0] * width / 2 - EntityGeometry.Distance(p[0], p[1]) / 2));
            group.Add(line);
        }
        return group;
    }

    private XElement Leader(DrawingEntity entity)
    {
        var tip = entity.Points[0];
        var landing = entity.Points[1];
        var mm = 1 / _mmPerUnit;
        var distance = EntityGeometry.Distance(tip, landing);
        var direction = new CadPoint((landing.X - tip.X) / distance, (landing.Y - tip.Y) / distance);
        var side = new CadPoint(direction.X < 0 ? -1 : 1, 0);
        var end = Offset(landing, side, 3 * mm);
        var group = new XElement(Svg + "g", new XAttribute("data-dimension", "Leader"),
            new XAttribute("data-references", $"{N(tip.X)},{N(-tip.Y)} {N(landing.X)},{N(-landing.Y)}"),
            Line(tip, landing), Line(landing, end), Arrowhead(tip, direction, AnnotationArrowhead.LeaderLength(distance, mm)));
        if (entity.HoleCount > 0)
        {
            group.SetAttributeValue("data-holes", entity.HoleCount);
            group.SetAttributeValue("data-radius", N(entity.Radius));
        }
        else group.SetAttributeValue("data-label", entity.Text);
        var label = LeaderGeometry.Label(entity, _units, _style);
        var height = _style.LabelHeightMm * mm;
        var x = end.X + side.X * mm - (side.X < 0 ? TextGeometry.Width(label, height) : 0);
        group.Add(Text(new(x, end.Y - height / 2), label, height, 0, true));
        return group;
    }

    private XElement Arrowhead(CadPoint tip, CadPoint direction, double length)
    {
        var back = Offset(tip, direction, length);
        var side = new CadPoint(-direction.Y, direction.X);
        var halfWidth = AnnotationArrowhead.HalfWidth(length);
        var head = Polyline([Offset(back, side, halfWidth), tip, Offset(back, side, -halfWidth)], _style.FilledArrows);
        if (_style.FilledArrows)
        {
            head.SetAttributeValue("fill", "currentColor");
            head.SetAttributeValue("stroke", "none");
        }
        return head;
    }

    // Dimension decorations are sized on paper, independently of zoom and drawing units.
    private XElement Dimension(DrawingEntity entity, CadDimension dimension)
    {
        var group = new XElement(Svg + "g", new XAttribute("data-dimension", DimensionGeometry.Mode(entity)));
        if (entity.IsReference) group.SetAttributeValue("data-reference", "true");
        // Keep the construction references alongside the visible SVG primitives for editable reimport.
        group.SetAttributeValue("data-references", string.Join(' ', entity.Points.Select(p => $"{N(p.X)},{N(-p.Y)}")));
        group.SetAttributeValue("data-offset", N(entity.DimensionOffset));
        if (entity.DimensionAxisDegrees is { } axis) group.SetAttributeValue("data-axis", N(axis));
        if (entity.DimensionKind != DimensionKind.Linear) group.SetAttributeValue("data-radius", N(entity.Radius));
        if (!string.IsNullOrWhiteSpace(entity.Text)) group.SetAttributeValue("data-label", entity.Text);
        var mm = 1 / _mmPerUnit;
        var length = AnnotationArrowhead.DimensionLength(dimension.Length, mm);
        var first = dimension.Start;
        var second = dimension.End;
        var anchor = dimension.Midpoint;
        CadPoint normal;
        var inline = false;
        var label = DimensionGeometry.DisplayLabel(dimension, _units, _style, entity.DimensionLabel, entity.MeasurementScale);
        var height = _style.LabelHeightMm * mm;
        var lines = label.ReplaceLineEndings("\n").Split('\n');
        var width = lines.Max(line => TextGeometry.Width(line, height));
        var blockHeight = height * (1 + 1.2 * (lines.Length - 1));


        void Arrow(CadPoint tip, CadPoint direction) => group.Add(Arrowhead(tip, direction, length));

        void Witness(CadPoint reference, CadPoint point, CadPoint perpendicular)
        {
            var gap = Projection(point, reference, perpendicular);
            var sign = gap < 0 ? -1 : 1;
            var start = Math.Abs(gap) > 2 * mm ? Offset(reference, perpendicular, sign * mm)
                : Offset(point, perpendicular, -sign * 1.5 * mm);
            group.Add(Line(start, Offset(point, perpendicular, sign * 1.5 * mm)));
        }

        if (dimension.AngleArc is { } arc)
        {
            static CadPoint Radial(double angle) => new(Math.Cos(angle), Math.Sin(angle));
            void Arm(CadPoint end, CadPoint tip, double angle, int sign)
            {
                var radial = Radial(angle);
                group.Add(Line(arc.Center, Offset(end, radial, 1.5 * mm)));
                Arrow(tip, new(-sign * radial.Y, sign * radial.X));
            }
            group.Add(Arc(arc, arc.Start, arc.End));
            Arm(first, arc.Start, arc.StartAngle, 1);
            Arm(second, arc.End, arc.StartAngle + arc.SweepAngle, -1);
            normal = Radial(arc.StartAngle + arc.SweepAngle / 2);
        }
        else
        {
            var direction = new CadPoint((second.X - first.X) / dimension.Length, (second.Y - first.Y) / dimension.Length);
            normal = new(direction.Y, -direction.X);
            var gap = Math.Abs(direction.X) * width + Math.Abs(direction.Y) * blockHeight + 2 * mm;
            inline = _style.InlineText && dimension.Kind == DimensionKind.Linear && gap + 2 * length <= dimension.Length;
            if (inline)
            {
                group.Add(Line(first, Offset(anchor, direction, -gap / 2)));
                group.Add(Line(Offset(anchor, direction, gap / 2), second));
            }
            else group.Add(Line(first, second));
            if (dimension.Kind == DimensionKind.Linear)
            {
                Witness(entity.Points[0], first, normal);
                Witness(entity.Points[1], second, normal);
                Arrow(first, direction);
                Arrow(second, Reverse(direction));
                var outward = Projection(first, entity.Points[0], normal) + Projection(second, entity.Points[1], normal);
                if (outward < 0 || outward == 0 && PointsDownOrRight(normal)) normal = Reverse(normal);
            }
            else
            {
                if (dimension.Kind == DimensionKind.Diameter) Arrow(first, direction);
                else
                {
                    group.Add(Line(new(first.X - mm, first.Y), new(first.X + mm, first.Y)));
                    group.Add(Line(new(first.X, first.Y - mm), new(first.X, first.Y + mm)));
                }
                anchor = entity.Points[1];
                var extension = Projection(anchor, second, direction);
                Arrow(second, dimension.Kind == DimensionKind.Radius && extension > length ? direction : Reverse(direction));
                if (extension >= 0)
                {
                    if (extension > 0) group.Add(Line(second, anchor));
                    normal = new(direction.X < 0 ? -1 : 1, 0);
                    var elbow = Offset(anchor, normal, 3 * mm);
                    group.Add(Line(anchor, elbow));
                    anchor = elbow;
                }
                else if (PointsDownOrRight(normal)) normal = Reverse(normal);
            }
        }

        var clearance = (Math.Abs(normal.X) * width + Math.Abs(normal.Y) * blockHeight) / 2 + 1.5 * mm;
        var center = inline ? anchor : Offset(anchor, normal, clearance);
        var text = Text(new(center.X - width / 2, center.Y - blockHeight / 2), label, height, 0, dimension: true);
        text.SetAttributeValue("font-weight", "600");
        group.Add(text);
        return group;
    }

    private static CadPoint Offset(CadPoint p, CadPoint direction, double distance) =>
        new(p.X + direction.X * distance, p.Y + direction.Y * distance);

    private static double Projection(CadPoint p, CadPoint origin, CadPoint direction) =>
        (p.X - origin.X) * direction.X + (p.Y - origin.Y) * direction.Y;

    private static CadPoint Reverse(CadPoint direction) => new(-direction.X, -direction.Y);
    private static bool PointsDownOrRight(CadPoint direction) =>
        direction.Y < 0 || Math.Abs(direction.Y) < 1e-9 && direction.X > 0;
}
