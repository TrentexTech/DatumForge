using System.Globalization;
using System.Text;
using System.Xml.Linq;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Export;

/// <summary>Exports the printable model at 1:1 scale, independent of the current view.</summary>
public sealed partial class SvgDrawingExporter
{
    public const string Extension = ".svg";
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private readonly DrawingUnits _units;
    private DimensionStyle _style = DimensionStyle.Classic;
    private readonly double _mmPerUnit;
    private readonly Dictionary<string, double> _textWidths = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _annotationWidths = new(StringComparer.Ordinal);
    private CadSelectionBounds? _bounds;
    private double _maxStroke;

    private SvgDrawingExporter(DrawingUnits units)
    {
        _units = units;
        _mmPerUnit = units.MillimetersPerUnit();
    }

    public static XDocument Create(DrawingDocument drawing) => new SvgDrawingExporter(drawing.Units).Build(drawing);

    public static XDocument Create(DrawingDocument drawing, Func<string, double> measureTextInEms) =>
        new SvgDrawingExporter(drawing.Units) { _measure = measureTextInEms }.Build(drawing);

    private Func<string, double>? _measure;

    private static bool Printable(DrawingLayer layer) => layer.IsVisible && layer.IsPrintable && layer.Opacity > 0;

    public static bool HasPrintableGeometry(DrawingDocument drawing)
    {
        var layers = drawing.Layers.Where(Printable).Select(layer => layer.Id).ToHashSet();
        return drawing.Entities.Any(entity => entity.IsViewVisible && layers.Contains(entity.LayerId));
    }

    public static Task SaveAsync(string path, DrawingDocument drawing, Func<string, double>? measureTextInEms = null,
        Func<string, double>? measureDimensionInEms = null)
    {
        if (!path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a file name ending in .svg.", nameof(path));

        // Copy on the caller's thread. Edits can continue while the XML is written.
        var snapshot = new DrawingDocument
        {
            Name = drawing.Name,
            Units = drawing.Units,
            LetteringFont = drawing.LetteringFont,
            DimensionStyle = drawing.DimensionStyle,
            Layers = drawing.Layers.Select(layer => layer.Clone()).ToList(),
            Entities = drawing.Entities.Select(entity => entity.Clone()).ToList()
        };
        // Font metrics belong to the desktop thread. Cache each distinct line per measurement provider.
        var exporter = new SvgDrawingExporter(snapshot.Units);
        if (measureTextInEms is not null || measureDimensionInEms is not null)
        {
            var layers = snapshot.Layers.Where(Printable).Select(layer => layer.Id).ToHashSet();
            foreach (var entity in snapshot.Entities)
            {
                if (!entity.IsViewVisible || !layers.Contains(entity.LayerId)) continue;
                var annotation = entity.Kind is EntityKind.Dimension or EntityKind.Leader;
                var measure = annotation ? measureDimensionInEms ?? measureTextInEms : measureTextInEms;
                if (measure is null) continue;
                var content = entity.Kind switch
                {
                    EntityKind.Text when entity.TextPlacement is null || entity.Text.AsSpan().ContainsAny('\r', '\n') => entity.Text,
                    EntityKind.Leader when LeaderGeometry.Valid(entity) =>
                        LeaderGeometry.Label(entity, snapshot.Units, snapshot.DimensionStyle),
                    EntityKind.Dimension when DimensionGeometry.TryCreate(entity, out var dimension) =>
                        DimensionGeometry.DisplayLabel(dimension, snapshot.Units, snapshot.DimensionStyle,
                            entity.DimensionLabel, entity.MeasurementScale),
                    _ => null
                };
                if (content is null) continue;
                var widths = annotation ? exporter._annotationWidths : exporter._textWidths;
                foreach (var line in content.ReplaceLineEndings("\n").Split('\n'))
                    if (line.Length > 0 && !widths.ContainsKey(line))
                        widths.Add(line, measure(line));
            }
        }
        var destination = Path.GetFullPath(path);
        return Task.Run(() =>
        {
            var document = exporter.Build(snapshot);
            var temporary = Path.Combine(Path.GetDirectoryName(destination)!, $"{Guid.NewGuid():N}.tmp");
            try
            {
                document.Save(temporary);
                File.Move(temporary, destination, overwrite: true);
            }
            finally { File.Delete(temporary); }
        });
    }

    private XDocument Build(DrawingDocument drawing)
    {
        var fonts = drawing.LetteringFont switch
        {
            FontFamilyName.DrawingDefault => "osifont, Inter, sans-serif",
            "Inter" => "Inter, sans-serif",
            var family => $"\"{family}\", osifont, Inter, sans-serif"
        };
        var root = new XElement(Svg + "svg", new XAttribute("fill", "none"), new XAttribute("stroke-linejoin", "round"),
            new XAttribute("data-datumforge-units", _units),
            new XAttribute("font-family", fonts), new XElement(Svg + "title", drawing.Name));
        if (drawing.LetteringFont != FontFamilyName.DrawingDefault)
            root.SetAttributeValue("data-lettering-font", drawing.LetteringFont);
        _style = drawing.DimensionStyle;
        root.SetAttributeValue("data-label-height-mm", N(_style.LabelHeightMm));
        if (_style.FilledArrows) root.SetAttributeValue("data-filled-arrows", "true");
        if (_style.InlineText) root.SetAttributeValue("data-inline-text", "true");
        if (_style.HideUnits) root.SetAttributeValue("data-hide-units", "true");
        if (_style.Precision is { } precision) root.SetAttributeValue("data-precision", precision);
        var layers = drawing.Layers.ToDictionary(layer => layer.Id);
        DrawingLayer? current = null;
        XElement? group = null;
        foreach (var entity in HatchGeometry.PaintOrder(drawing.Entities))
        {
            if (!layers.TryGetValue(entity.LayerId, out var layer))
                throw new InvalidDataException($"Missing layer for {entity.Kind} {entity.Id}.");
            if (!entity.IsViewVisible || !Printable(layer)) continue;
            if (EntityGeometry.ValidationProblem(entity) is { } problem)
                throw new InvalidDataException($"{entity.Kind} on layer '{layer.Name}' is invalid. {problem}.");

            // Group consecutive runs only. Regrouping interleaved layers changes which strokes cover others.
            if (current != layer)
            {
                current = layer;
                group = LayerGroup(layer);
                root.Add(group);
            }
            var shape = Shape(entity, layer);
            shape.SetAttributeValue("id", $"entity-{entity.Id:N}");
            if (entity.Kind == EntityKind.Rectangle) shape.SetAttributeValue("data-kind", "Rectangle");
            if (entity.MeasurementScale != 1) shape.SetAttributeValue("data-measurement-scale", N(entity.MeasurementScale));
            if (entity.View is { } view)
            {
                shape.SetAttributeValue("data-view-id", view.Id);
                shape.SetAttributeValue("data-view-name", view.Name);
                shape.SetAttributeValue("data-view-scale", N(view.Scale));
                if (view.NotToScale) shape.SetAttributeValue("data-view-nts", "true");
                shape.SetAttributeValue("data-view-rotation", N(view.RotationDegrees));
            }
            group!.Add(shape);
        }
        if (_bounds is not { } extents)
            throw new InvalidOperationException("No geometry on visible, printable layers to export.");

        // One millimeter of clear space outside the widest stroke, even for a single horizontal line.
        var page = extents.Inflate(_maxStroke / 2 + 1 / _mmPerUnit);
        var width = page.Right - page.Left;
        var height = page.Top - page.Bottom;
        if (!(width > 0 && height > 0)) throw new InvalidDataException("Drawing extents are out of range.");
        root.SetAttributeValue("viewBox", $"{N(page.Left)} {N(-page.Top)} {N(width)} {N(height)}");
        root.SetAttributeValue("width", N(width * _mmPerUnit) + "mm");
        root.SetAttributeValue("height", N(height * _mmPerUnit) + "mm");
        return new XDocument(root);
    }

    private XElement LayerGroup(DrawingLayer layer)
    {
        var width = layer.LineWeightMm / _mmPerUnit;
        if (!(width > 0)) throw new InvalidDataException($"Invalid line weight on layer '{layer.Name}'.");
        _maxStroke = Math.Max(_maxStroke, width);
        // Only allow literal colors in paint attributes. Legacy Avalonia colors can include a leading alpha byte.
        var color = layer.Color.Trim();
        var opacity = Math.Clamp(layer.Opacity, 0, 1);
        if (color.Length is not (7 or 9) || color[0] != '#' || !color.Skip(1).All(char.IsAsciiHexDigit))
            color = "#E8EDF2";
        if (color.Length == 9)
        {
            opacity *= Convert.ToByte(color[1..3], 16) / 255d;
            color = "#" + color[3..];
        }
        var group = new XElement(Svg + "g", new XAttribute("data-layer", layer.Name),
            new XAttribute("data-layer-id", layer.Id), new XAttribute("color", color),
            new XAttribute("stroke", color), new XAttribute("stroke-width", N(width)));
        if (opacity != 1)
        {
            group.SetAttributeValue("stroke-opacity", N(opacity));
            group.SetAttributeValue("fill-opacity", N(opacity));
        }
        var pattern = LinePatterns.Dashes(layer.LineType);
        if (pattern.Count > 0)
            group.SetAttributeValue("stroke-dasharray", string.Join(' ', pattern.Select(d => N(d * width))));
        return group;
    }

    // Reflect coordinates individually to keep text upright. Positive CAD sweeps become SVG sweep flag 0.
    private XElement Shape(DrawingEntity entity, DrawingLayer layer)
    {
        var p = entity.Points;
        switch (entity.Kind)
        {
            case EntityKind.Hatch:
                return Hatch(entity);
            case EntityKind.Line:
                return Line(p[0], p[1]);
            case EntityKind.Spline:
            case EntityKind.Bezier:
                return CubicCurve(entity);
            case EntityKind.Polyline:
                var closed = p.Count >= 4 && p[0] == p[^1];
                return Polyline(closed ? p.Take(p.Count - 1) : p, closed);
            case EntityKind.Rectangle:
                return Polyline(RectangleGeometry.Corners(p), true);
            case EntityKind.EllipticalArc when CadEllipse.TryCreate(entity, out var oval):
                _bounds = _bounds?.Union(oval.Bounds) ?? oval.Bounds;
                var start = oval.Start;
                var end = oval.End;
                var data = $"M {N(start.X)} {N(-start.Y)} A {N(oval.RadiusX)} {N(oval.RadiusY)} " +
                    $"{N(-oval.Angle * 180 / Math.PI)} {(Math.Abs(oval.SweepAngle) > Math.PI ? 1 : 0)} " +
                    $"{(oval.SweepAngle < 0 ? 1 : 0)} {N(end.X)} {N(-end.Y)}";
                return new XElement(Svg + "path", new XAttribute("d", data));
            case EntityKind.Ellipse when CadEllipse.TryCreate(entity, out var ellipse):
                _bounds = _bounds?.Union(ellipse.Bounds) ?? ellipse.Bounds;
                var cx = N(ellipse.Center.X);
                var cy = N(-ellipse.Center.Y);
                return new XElement(Svg + "ellipse", new XAttribute("cx", cx), new XAttribute("cy", cy),
                    new XAttribute("rx", N(ellipse.RadiusX)), new XAttribute("ry", N(ellipse.RadiusY)),
                    new XAttribute("transform", $"rotate({N(-ellipse.Angle * 180 / Math.PI)} {cx} {cy})"));
            case EntityKind.Circle:
                var circle = CadSelectionBounds.Around(p[0], entity.Radius);
                _bounds = _bounds?.Union(circle) ?? circle;
                return new XElement(Svg + "circle", new XAttribute("cx", N(p[0].X)), new XAttribute("cy", N(-p[0].Y)),
                    new XAttribute("r", N(entity.Radius)));
            case EntityKind.Arc when ArcGeometry.TryCreate(p[0], p[1], p[2], out var arc):
                return Arc(arc, p[0], p[2]);
            case EntityKind.Centerline:
            case EntityKind.CenterMark:
                return CenterAnnotation(entity, layer);
            case EntityKind.Leader when LeaderGeometry.Valid(entity):
                return Leader(entity);
            case EntityKind.Text:
                return Text(p[0], entity.Text!, TextGeometry.Height(entity), entity.TextRotationDegrees, placement: entity.TextPlacement);
            case EntityKind.Dimension when DimensionGeometry.TryCreate(entity, out var dimension):
                return Dimension(entity, dimension);
            default:
                throw new InvalidDataException($"Cannot export {entity.Kind}.");
        }
    }

    private void Include(CadPoint point) => _bounds = _bounds?.Include(point) ?? CadSelectionBounds.Around(point, 0);

    private XElement Line(CadPoint a, CadPoint b)
    {
        Include(a);
        Include(b);
        return new XElement(Svg + "line", new XAttribute("x1", N(a.X)), new XAttribute("y1", N(-a.Y)),
            new XAttribute("x2", N(b.X)), new XAttribute("y2", N(-b.Y)));
    }

    private XElement CubicCurve(DrawingEntity entity)
    {
        var points = entity.Points;
        static string Pair(CadPoint p) => $"{N(p.X)} {N(-p.Y)}";
        var data = new StringBuilder($"M {Pair(points[0])}");
        foreach (var span in CubicPath.Spans(entity))
        {
            var bounds = span.Bounds;
            _bounds = _bounds?.Union(bounds) ?? bounds;
            data.Append($" C {Pair(span.First)} {Pair(span.Second)} {Pair(span.End)}");
        }
        if (CubicPath.Closed(points)) data.Append(" Z");
        return new XElement(Svg + "path", new XAttribute("data-kind", entity.Kind.ToString()), new XAttribute("d", data));
    }

    private XElement Polyline(IEnumerable<CadPoint> points, bool closed)
    {
        var coordinates = points.Select(p =>
        {
            Include(p);
            return $"{N(p.X)},{N(-p.Y)}";
        });
        return new XElement(Svg + (closed ? "polygon" : "polyline"), new XAttribute("points", string.Join(' ', coordinates)));
    }

    private XElement Arc(CadArc arc, CadPoint start, CadPoint end)
    {
        Include(start);
        Include(end);
        foreach (var point in ArcGeometry.Quadrants(arc)) Include(point);
        var r = N(arc.Radius);
        var large = Math.Abs(arc.SweepAngle) > Math.PI ? 1 : 0;
        var sweep = arc.SweepAngle < 0 ? 1 : 0;
        var data = $"M {N(start.X)} {N(-start.Y)} A {r} {r} 0 {large} {sweep} {N(end.X)} {N(-end.Y)}";
        return new XElement(Svg + "path", new XAttribute("d", data));
    }

    private static string N(double value)
    {
        if (!double.IsFinite(value)) throw new InvalidDataException("Drawing coordinates are out of range.");
        return value == 0 ? "0" : value.ToString("R", CultureInfo.InvariantCulture);
    }
}
