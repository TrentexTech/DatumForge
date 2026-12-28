using System.Xml.Linq;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Import;

public sealed partial class SvgDrawingImporter
{
    private void Shape(string name, XElement element, Style style, Matrix matrix, DrawingLayer layer)
    {
        double V(string key, double fallback = 0) => Coordinate(element, key, fallback);
        switch (name)
        {
            case "line":
                Line(layer, matrix.Map(new(V("x1"), V("y1"))), matrix.Map(new(V("x2"), V("y2"))));
                break;
            case "rect":
                var x = V("x");
                var y = V("y");
                var w = V("width");
                var h = V("height");
                if (w <= 0 || h <= 0) return;
                var rx = Math.Clamp(V("rx", V("ry")), 0, w / 2);
                var ry = Math.Clamp(V("ry", V("rx")), 0, h / 2);
                if (rx == 0 || ry == 0)
                    Polyline(layer, [matrix.Map(new(x, y)), matrix.Map(new(x + w, y)),
                        matrix.Map(new(x + w, y + h)), matrix.Map(new(x, y + h))], true, true);
                else
                {
                    var corners = new List<CadPoint>();
                    foreach (var (cx, cy, angle) in new[] { (x + w - rx, y + ry, -1), (x + w - rx, y + h - ry, 0),
                        (x + rx, y + h - ry, 1), (x + rx, y + ry, 2) })
                        SampleEllipse(corners, matrix, new(cx, cy), rx, ry, 0, angle * Math.PI / 2, Math.PI / 2);
                    Polyline(layer, corners, true);
                }
                break;
            case "circle":
            case "ellipse":
                var center = new CadPoint(V("cx"), V("cy"));
                var a = name == "circle" ? V("r") : V("rx");
                var b = name == "circle" ? a : V("ry");
                if (a <= 0 || b <= 0) return;
                if (name == "circle" && matrix.Uniform)
                    Add(layer, new() { Kind = EntityKind.Circle, Points = [matrix.Map(center)], Radius = a * matrix.ScaleX });
                else Add(layer, MappedEllipse(matrix, center, a, b, 0));
                break;
            case "polygon":
            case "polyline":
                var input = new Scanner((string?)element.Attribute("points") ?? "");
                var points = new List<CadPoint>();
                while (input.More) Append(points, matrix.Map(new(input.Number(), input.Number())));
                var rectangle = (string?)element.Attribute("data-kind") == "Rectangle" ||
                    _legacy && name == "polygon" && points.Count == 4;
                Polyline(layer, points, name == "polygon", rectangle);
                break;
            case "path":
                var data = (string?)element.Attribute("d") ?? "";
                if ((string?)element.Attribute("data-kind") == "Spline" && ReadSpline(data, matrix) is { } spline)
                    Add(layer, spline);
                else PathData(data, matrix, layer);
                break;
            case "text":
                Text(element, style, matrix, layer);
                break;
        }
    }

    private static DrawingEntity MappedEllipse(Matrix matrix, CadPoint center, double rx, double ry, double rotation)
    {
        var origin = matrix.Map(center);
        var (sin, cos) = Math.SinCos(rotation);
        var ax = (matrix.A * cos + matrix.C * sin) * rx;
        var ay = (matrix.B * cos + matrix.D * sin) * rx;
        var bx = (matrix.C * cos - matrix.A * sin) * ry;
        var by = (matrix.D * cos - matrix.B * sin) * ry;
        var second = double.Hypot(bx, by);
        if (Math.Abs(ax * bx + ay * by) > 1e-12 * double.Hypot(ax, ay) * second)
        {
            // Shear makes the transformed radius vectors oblique. Recover the principal
            // axes from the eigenvectors of M Mᵀ and the two singular values of M.
            var angle = 0.5 * Math.Atan2(2 * (ax * ay + bx * by), ax * ax + bx * bx - ay * ay - by * by);
            var first = (double.Hypot(ax + by, ay - bx) + double.Hypot(ax - by, ay + bx)) / 2;
            second = Math.Abs(ax * by - ay * bx) / first;
            ax = first * Math.Cos(angle);
            ay = first * Math.Sin(angle);
        }
        return new() { Kind = EntityKind.Ellipse, Points = [origin, new(origin.X + ax, origin.Y + ay)], Radius = second };
    }

    private void Text(XElement element, Style style, Matrix matrix, DrawingLayer layer)
    {
        var spans = element.Elements(element.Name.Namespace + "tspan").ToArray();
        var multiline = _native && spans.Length > 0;
        var content = multiline ? string.Join('\n', spans.Select(span => span.Value)) : element.Value;
        if (string.IsNullOrWhiteSpace(content) || style.FontSize <= 0) return;
        if (spans.Length > 0 && !multiline) Warn("Styled text spans were combined.");
        if (!matrix.Uniform || matrix.A * matrix.D > matrix.B * matrix.C)
            Warn("Skewed, stretched or reflected text was simplified.");
        var origin = multiline ? spans[^1] : element;
        var x = Coordinate(origin, "x") + Coordinate(origin, "dx");
        var y = Coordinate(origin, "y") + Coordinate(origin, "dy");
        var horizontal = style.Anchor switch
        {
            "middle" => TextJustification.Center,
            "end" => TextJustification.Right,
            _ => TextJustification.Left
        };
        var width = Length((string?)origin.Attribute("textLength"), TextGeometry.Width(content, style.FontSize));
        x -= TextGeometry.DistanceFromLeft(horizontal, width);
        var entity = new DrawingEntity
        {
            Kind = EntityKind.Text,
            Text = content,
            Points = [matrix.Map(new(x, y + style.FontSize * .2))],
            TextHeight = style.FontSize * matrix.ScaleY,
            TextRotationDegrees = TextGeometry.NormalizeDegrees(Math.Atan2(matrix.B, matrix.A) * 180 / Math.PI)
        };
        var alignment = _native ? element.Attribute("data-vertical-align") : null;
        if (!multiline && width > 0 && (horizontal != TextJustification.Left || alignment is not null))
        {
            var vertical = TextVerticalAlignment.Bottom;
            var lineHeight = 1d;
            if (alignment is not null)
            {
                if (!Enum.TryParse(alignment.Value, out vertical) || !Enum.IsDefined(vertical))
                    throw new InvalidDataException("Invalid vertical text alignment.");
                lineHeight = Length((string?)element.Attribute("data-line-height-em"), 1);
            }
            var widthInEms = width / style.FontSize;
            if (lineHeight <= 0 || !double.IsFinite(lineHeight) || widthInEms <= 0 || !double.IsFinite(widthInEms))
                throw new InvalidDataException("Invalid SVG text metrics.");
            entity.TextPlacement = new(horizontal, vertical, widthInEms, lineHeight);
        }
        if (TextGeometry.Corners(entity).Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y)))
            throw new InvalidDataException("Text bounds out of range.");
        Add(layer, entity);
    }

    private bool NativeDimension(XElement element, Style style, Matrix matrix)
    {
        // For edited SVG groups with arbitrary transforms keep the visible primitives instead.
        if (!matrix.Uniform || matrix.A <= 0 || matrix.D >= 0 || matrix.B != 0 || matrix.C != 0) return false;
        var points = Numbers((string?)element.Attribute("data-references"), 6);
        if (points.Length is not (4 or 6)) return false;
        var dimension = new DrawingEntity
        {
            Kind = EntityKind.Dimension,
            DimensionKind = (string?)element.Attribute("data-dimension") switch
            {
                "Radius" => DimensionKind.Radius,
                "Diameter" => DimensionKind.Diameter,
                "Angular" => DimensionKind.Angular,
                _ => DimensionKind.Linear
            },
            DimensionOffset = Length((string?)element.Attribute("data-offset")) * matrix.Scale,
            DimensionAxisDegrees = element.Attribute("data-axis") is { } axis ? Length(axis.Value) : null,
            Radius = Length((string?)element.Attribute("data-radius")) * matrix.Scale,
            Text = (string?)element.Attribute("data-label")
        };
        for (var i = 0; i < points.Length; i += 2)
            dimension.Points.Add(matrix.Map(new(points[i], points[i + 1])));
        if ((string?)element.Attribute("data-dimension") is "CenterMark" or "Centerline")
        {
            dimension.Kind = (string?)element.Attribute("data-dimension") == "CenterMark" ? EntityKind.CenterMark : EntityKind.Centerline;
            if (EntityGeometry.ValidationProblem(dimension) is not null) return false;
            if (Layer(style, matrix, false) is { } centerLayer) Add(centerLayer, dimension);
            return true;
        }
        if ((string?)element.Attribute("data-dimension") == "Leader")
        {
            dimension.Kind = EntityKind.Leader;
            if (int.TryParse((string?)element.Attribute("data-holes"), out var count)) dimension.HoleCount = count;
            if (!LeaderGeometry.Valid(dimension)) return false;
            if (Layer(style, matrix, false) is { } leaderLayer) Add(leaderLayer, dimension);
            return true;
        }
        if (!DimensionGeometry.TryCreate(dimension, out var geometry)) return false;
        if (dimension.DimensionKind == DimensionKind.Linear) dimension.Radius = geometry.Length;
        if (Layer(style, matrix, false) is { } layer) Add(layer, dimension);
        return true;
    }
}
