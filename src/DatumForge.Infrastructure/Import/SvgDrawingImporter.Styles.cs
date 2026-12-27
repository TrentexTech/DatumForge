using System.Globalization;
using System.Xml.Linq;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Import;

public sealed partial class SvgDrawingImporter
{
    private sealed record Style(string Layer = "SVG", string? Stroke = null, string? Fill = null, string Color = "#000000",
        double Width = 1, double Opacity = 1, double StrokeOpacity = 1, double FillOpacity = 1, string? Dashes = null,
        double FontSize = 16, string Anchor = "start", bool Hidden = false);

    private Style? Cascade(XElement element, Style parent)
    {
        var declarations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (element.Attribute("style") is { } inline)
            foreach (var item in inline.Value.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var i = item.IndexOf(':');
                if (i > 0) declarations[item[..i].Trim()] = item[(i + 1)..].Trim();
            }
        string? Value(string key)
        {
            var value = declarations.GetValueOrDefault(key) ?? (string?)element.Attribute(key);
            return value == "inherit" ? null : value;
        }
        if (Value("display") == "none") return null;
        if (Value("clip-path") is not null || Value("mask") is not null || Value("filter") is not null)
            Warn("Clipping, masks and filters are ignored.");
        var opacity = parent.Opacity * Alpha(Value("opacity"), 1);
        if (opacity <= 0) return null;
        var name = (string?)element.Attribute("data-layer") ??
            (string?)element.Attribute(XName.Get("label", "http://www.inkscape.org/namespaces/inkscape"));
        if (name is null && element.Name.LocalName == "g" && element.Attribute("data-dimension") is null)
            name = (string?)element.Attribute("id");
        return new Style(
            string.IsNullOrWhiteSpace(name) ? parent.Layer : name.Trim(),
            Value("stroke") ?? parent.Stroke, Value("fill") ?? parent.Fill, Value("color") ?? parent.Color,
            Length(Value("stroke-width"), parent.Width), opacity, Alpha(Value("stroke-opacity"), parent.StrokeOpacity),
            Alpha(Value("fill-opacity"), parent.FillOpacity), Value("stroke-dasharray") ?? parent.Dashes,
            Length(Value("font-size"), parent.FontSize), Value("text-anchor") ?? parent.Anchor,
            Value("visibility") is { } visibility ? visibility is "hidden" or "collapse" : parent.Hidden);
    }

    private static double Alpha(string? value, double fallback)
    {
        if (value is null) return fallback;
        var percent = value.EndsWith('%');
        return Math.Clamp(Length(percent ? value[..^1] : value) / (percent ? 100 : 1), 0, 1);
    }

    private readonly record struct Pen(string Name, string Color, double Width, double Opacity, CadLineType LineType);
    private readonly Dictionary<Pen, DrawingLayer> _layers = [];

    private DrawingLayer? Layer(Style style, Matrix matrix, bool text)
    {
        var stroke = style.Stroke is not (null or "none" or "transparent") && style.Width > 0;
        var fill = style.Fill is not ("none" or "transparent");
        if (!stroke && !fill) return null;
        var useStroke = stroke && (!text || !fill);
        var paint = useStroke ? style.Stroke : style.Fill;
        if (paint == "currentColor") paint = style.Color;
        var opacity = style.Opacity * (useStroke ? style.StrokeOpacity : style.FillOpacity);
        var color = Color(paint, ref opacity);
        if (opacity <= 0) return null;
        if (fill && !text && style.Fill is not null) Warn("Filled shapes are imported as outlines.");
        var width = (stroke || _native) && style.Width > 0 ? style.Width * matrix.Scale * _drawing.Units.MillimetersPerUnit() : .25;
        // Avoid splitting a layer because a rotation changed the last bit of the scale.
        if (width > 1e-8) width = Math.Round(width, 12);
        if (width <= 0 || !float.IsFinite((float)(width * 3 * ViewportNavigation.MaximumZoom)))
            throw new InvalidDataException("Invalid SVG stroke width.");
        var type = DashType(style.Dashes, style.Width);
        var key = new Pen(style.Layer, color, width, opacity, type);
        if (_layers.TryGetValue(key, out var existing)) return existing;
        if (_layers.Count >= 512) throw new InvalidDataException("Too many distinct SVG layer styles.");
        var layer = new DrawingLayer
        {
            Name = key.Name,
            Color = key.Color,
            LineWeightMm = key.Width,
            Opacity = key.Opacity,
            LineType = type
        };
        _layers.Add(key, layer);
        return layer;
    }

    private static CadLineType DashType(string? dash, double width)
    {
        if (dash is null or "none" || width <= 0) return CadLineType.Continuous;
        var parts = dash.Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return CadLineType.Continuous;
        var first = Length(parts[0]);
        if (parts.Length >= 4) return first / width >= 10 ? CadLineType.Center : CadLineType.DashDot;
        return first <= 1.5 * width ? CadLineType.Dotted : CadLineType.Dashed;
    }

    private string Color(string? value, ref double opacity)
    {
        if (value is null) return "#E8EDF2";
        var text = value.Trim();
        if (text.StartsWith('#') && text.Length is 4 or 5 or 7 or 9 && text.Skip(1).All(char.IsAsciiHexDigit))
        {
            if (text.Length <= 5) text = "#" + string.Concat(text.Skip(1).Select(c => new string(c, 2)));
            if (text.Length == 9) opacity *= Convert.ToByte(text[7..], 16) / 255d;
            return text[..7].ToUpperInvariant();
        }
        if ((text.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase) || text.StartsWith("rgba(", StringComparison.OrdinalIgnoreCase))
            && text.EndsWith(')'))
        {
            var parts = text[(text.IndexOf('(') + 1)..^1].Split([',', ' ', '/'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length is 3 or 4)
            {
                if (parts.Length == 4) opacity *= Alpha(parts[3], 1);
                static string Channel(string s)
                {
                    var n = s.EndsWith('%') ? Alpha(s, 1) * 255 : Length(s);
                    return ((byte)Math.Round(Math.Clamp(n, 0, 255))).ToString("X2", CultureInfo.InvariantCulture);
                }
                return "#" + Channel(parts[0]) + Channel(parts[1]) + Channel(parts[2]);
            }
        }
        var named = System.Drawing.Color.FromName(text);
        if (named.IsKnownColor && !named.IsSystemColor) return $"#{named.R:X2}{named.G:X2}{named.B:X2}";
        Warn("Unsupported paints use the default layer color.");
        return "#E8EDF2";
    }
}
