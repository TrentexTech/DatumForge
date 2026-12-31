using System.Xml;
using System.Xml.Linq;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Import;

public sealed record SvgImportResult(DrawingDocument Drawing, IReadOnlyList<string> Warnings);

/// <summary>Reads local SVG geometry into an isolated drawing. Never runs scripts or resolves external content.</summary>
public sealed partial class SvgDrawingImporter
{
    private const int MaxPoints = 500_000;
    private readonly DrawingDocument _drawing;
    private readonly HashSet<string> _warnings = [];
    private bool _native;
    private bool _legacy;
    private int _points;
    private int _visits;
    private int _samples;
    private long _expandedCharacters;
    private readonly Dictionary<string, XElement> _definitions = new(StringComparer.Ordinal);
    private readonly HashSet<XElement> _expanding = [];

    private SvgDrawingImporter(XElement root)
    {
        _native = Enum.TryParse<DrawingUnits>((string?)root.Attribute("data-datumforge-units"), out var units)
            && Enum.IsDefined(units);
        _drawing = new DrawingDocument
        {
            Units = _native ? units : DrawingUnits.Millimeters,
            LetteringFont = _native && root.Attribute("data-lettering-font") is { } family
                ? family.Value : FontFamilyName.DrawingDefault
        };
    }

    public static Task<SvgImportResult> ReadAsync(string path, DrawingUnits? target = null) => Task.Run(() =>
    {
        using var file = File.OpenRead(path);
        if (file.Length > 32 * 1024 * 1024) throw new InvalidDataException("SVG exceeds the 32 MB import limit.");
        using var reader = XmlReader.Create(file, Settings());
        var result = Read(reader, target);
        result.Drawing.Name = Path.GetFileNameWithoutExtension(path);
        return result;
    });

    public static SvgImportResult Parse(string svg, DrawingUnits? target = null)
    {
        using var reader = XmlReader.Create(new StringReader(svg), Settings());
        return Read(reader, target);
    }

    private static XmlReaderSettings Settings() => new()
    {
        DtdProcessing = DtdProcessing.Ignore,
        XmlResolver = null,
        MaxCharactersInDocument = 16 * 1024 * 1024,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true
    };

    private static SvgImportResult Read(XmlReader reader, DrawingUnits? target)
    {
        try
        {
            var root = XDocument.Load(reader, LoadOptions.SetLineInfo | LoadOptions.PreserveWhitespace).Root;
            if (root is null || root.Name.LocalName != "svg" || root.Name.NamespaceName is not ("" or "http://www.w3.org/2000/svg"))
                throw new InvalidDataException("Choose an SVG drawing.");
            return new SvgDrawingImporter(root).Build(root, target);
        }
        catch (XmlException ex) { throw new InvalidDataException($"Invalid SVG XML at line {ex.LineNumber}.", ex); }
    }

    private SvgImportResult Build(XElement root, DrawingUnits? target)
    {
        var native = _native;
        var units = _drawing.Units;
        // Earlier DatumForge files carry layer IDs but no explicit model unit.
        _legacy = !native && root.Elements().Any(e => e.Attribute("data-layer-id") is not null);
        _native = native || _legacy;
        if (native)
            _drawing.DimensionStyle = new((string?)root.Attribute("data-filled-arrows") == "true",
                (string?)root.Attribute("data-inline-text") == "true", (string?)root.Attribute("data-hide-units") == "true",
                int.TryParse((string?)root.Attribute("data-precision"), out var precision) ? precision : null)
            {
                LabelHeightMm = double.TryParse((string?)root.Attribute("data-label-height-mm"),
                    System.Globalization.CultureInfo.InvariantCulture, out var height) && height is >= 1 and <= 25
                    ? height : DimensionStyle.Classic.LabelHeightMm
            };
        if (target is not null) _drawing.Units = target.Value;
        _drawing.Name = (string?)root.Element(root.Name.Namespace + "title") ?? "SVG";
        if (root.Descendants().Any(e => e.Name.LocalName == "use"))
            foreach (var e in root.Descendants())
                if (e.Attribute("id") is { } id) _definitions.TryAdd(id.Value, e);
        Visit(root, new Style(), Viewport(root, native ? units.MillimetersPerUnit() : null), 0);
        RestoreHatchLinks();
        if (_drawing.Entities.Count == 0) throw new InvalidDataException("No supported visible geometry in this SVG.");
        var used = _drawing.Entities.Select(e => e.LayerId).ToHashSet();
        _drawing.Layers = _layers.Values.Where(layer => used.Contains(layer.Id)).ToList();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var layer in _drawing.Layers)
        {
            var name = layer.Name;
            for (var suffix = 2; !names.Add(layer.Name); suffix++) layer.Name = $"{name} ({suffix})";
        }
        _drawing.ActiveLayerId = _drawing.Layers[0].Id;
        return new(_drawing, _warnings.ToArray());
    }

    private void Warn(string message) => _warnings.Add(message);

    private readonly Dictionary<Guid, DrawingView> _views = [];
    private void Visit(XElement element, Style parent, Matrix transform, int depth)
    {
        var first = _drawing.Entities.Count;
        VisitElement(element, parent, transform, depth);
        if (!_native || _drawing.Entities.Count != first + 1) return;
        var entity = _drawing.Entities[first];
        if (element.Attribute("data-measurement-scale") is { } ratio && entity.Kind is EntityKind.Dimension or EntityKind.Leader)
        {
            var value = Length(ratio.Value);
            if (value <= 0 || !double.IsFinite(value)) throw new InvalidDataException("Invalid measurement scale.");
            entity.MeasurementScale = value;
        }
        if (Guid.TryParse((string?)element.Attribute("data-view-id"), out var id) &&
            (string?)element.Attribute("data-view-name") is { Length: > 0 } name)
        {
            var scale = Length((string?)element.Attribute("data-view-scale"));
            if (scale <= 0 || !double.IsFinite(scale)) throw new InvalidDataException("Invalid view scale.");
            if (!_views.TryGetValue(id, out var view))
            {
                var rotation = element.Attribute("data-view-rotation") is { } r ? Length(r.Value) : 0;
                if (!double.IsFinite(rotation) || string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl))
                    throw new InvalidDataException("Invalid drawing view.");
                _views.Add(id, view = new DrawingView(Guid.NewGuid(), name, scale, rotation)
                { NotToScale = (string?)element.Attribute("data-view-nts") == "true" });
            }
            entity.View = view;
        }
    }

    private void VisitElement(XElement element, Style parent, Matrix transform, int depth)
    {
        if (depth > 64) throw new InvalidDataException("SVG groups are nested too deeply.");
        if (++_visits > 250_000) throw new InvalidDataException("SVG exceeds the element limit.");
        if (_expanding.Count > 0)
        {
            foreach (var attribute in element.Attributes()) _expandedCharacters += attribute.Value.Length;
            foreach (var node in element.Nodes().OfType<XText>()) _expandedCharacters += node.Value.Length;
            if (_expandedCharacters > 16 * 1024 * 1024) throw new InvalidDataException("SVG references expand too far.");
        }
        if (element.Name.NamespaceName is not ("" or "http://www.w3.org/2000/svg")) return;
        var name = element.Name.LocalName;
        if (name is "defs" or "title" or "desc" or "metadata" or "symbol" or "clipPath" or "mask" or "marker" or "pattern") return;
        if (name is "script" or "style" or "image" or "foreignObject" || name == "svg" && depth != 0)
        {
            Warn("Unsupported SVG content was skipped.");
            return;
        }

        try
        {
            if (Cascade(element, parent) is not { } style) return;
            var matrix = transform * Transform((string?)element.Attribute("transform"));
            if (!double.IsFinite(matrix.Scale)) throw new InvalidDataException("Invalid SVG transform.");
            if (matrix.Scale == 0) return;
            if (name == "use")
            {
                var href = (string?)element.Attribute("href") ??
                    (string?)element.Attribute(XName.Get("href", "http://www.w3.org/1999/xlink"));
                if (href is null || !href.StartsWith('#') || !_definitions.TryGetValue(href[1..], out var referenced) ||
                    referenced.Name.LocalName is "symbol" or "svg")
                {
                    Warn("External or unsupported SVG references were skipped.");
                    return;
                }
                if (!_expanding.Add(referenced)) throw new InvalidDataException("Circular SVG reference.");
                var placement = Matrix.Translate(Coordinate(element, "x"), Coordinate(element, "y"));
                Visit(referenced, style, matrix * placement, depth + 1);
                _expanding.Remove(referenced);
                return;
            }
            if (name is "svg" or "g" or "a")
            {
                if (_native && !style.Hidden && element.Attribute("data-hatch") is not null &&
                    NativeHatch(element, style, matrix)) return;
                if (_native && !style.Hidden && element.Attribute("data-references") is not null &&
                    NativeDimension(element, style, matrix)) return;
                foreach (var child in element.Elements()) Visit(child, style, matrix, depth + 1);
                return;
            }
            if (style.Hidden) return;
            if (name is not ("rect" or "circle" or "ellipse" or "line" or "polygon" or "polyline" or "path" or "text"))
            {
                Warn("Unsupported SVG content was skipped.");
                return;
            }
            if (Layer(style, matrix, name == "text") is { } layer)
            {
                var previous = _drawing.Entities.Count;
                Shape(name, element, style, matrix, layer);
                if (_native && _drawing.Entities.Count == previous + 1 &&
                    (string?)element.Attribute("id") is { } id && id.StartsWith("entity-", StringComparison.Ordinal) &&
                    Guid.TryParseExact(id.AsSpan(7), "N", out var source))
                    _boundaryIds.TryAdd(source, _drawing.Entities[previous].Id);
            }
        }
        catch (InvalidDataException ex) when (name is not ("svg" or "g" or "a"))
        {
            throw new InvalidDataException($"SVG {name} at line {((IXmlLineInfo)element).LineNumber}. {ex.Message}", ex);
        }
    }

    private void Add(DrawingLayer layer, DrawingEntity entity)
    {
        _points += entity.Points.Count;
        if (_points > MaxPoints || _drawing.Entities.Count >= 100_000)
            throw new InvalidDataException("SVG exceeds the geometry limit.");
        if (!double.IsFinite(entity.Radius)) throw new InvalidDataException("Size out of range.");
        if (EntityGeometry.ValidationProblem(entity) is { } error) throw new InvalidDataException(error);
        entity.LayerId = layer.Id;
        _drawing.Entities.Add(entity);
    }

    private void Line(DrawingLayer layer, CadPoint a, CadPoint b)
    {
        if (a == b) return;
        Add(layer, new() { Kind = EntityKind.Line, Points = [a, b], Radius = double.Hypot(b.X - a.X, b.Y - a.Y) });
    }

    private void Polyline(DrawingLayer layer, List<CadPoint> points, bool closed, bool rectangle = false)
    {
        if (points.Count < 2) return;
        if (rectangle && points.Count == 4)
        {
            var rect = new DrawingEntity { Kind = EntityKind.Rectangle, Points = points, Radius = EntityGeometry.Distance(points[0], points[2]) };
            if (EntityGeometry.ValidationProblem(rect) is null)
            {
                Add(layer, rect);
                return;
            }
        }
        if (closed && points[^1] != points[0]) points.Add(points[0]);
        Add(layer, new() { Kind = EntityKind.Polyline, Points = points });
    }

    private void Append(List<CadPoint> points, CadPoint point)
    {
        if (points.Count >= MaxPoints || ++_samples > 3 * MaxPoints)
            throw new InvalidDataException("SVG path exceeds the point limit.");
        if (points.Count == 0 || points[^1] != point) points.Add(point);
    }
}
