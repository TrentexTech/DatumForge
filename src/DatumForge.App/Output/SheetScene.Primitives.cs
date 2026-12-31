using System.Globalization;
using System.Xml.Linq;
using DatumForge.Core.Models;
using SkiaSharp;

namespace DatumForge.App.Output;

internal sealed partial class SheetScene
{
    private static SKTypeface TypefaceFor(string family)
    {
        if (family == FontFamilyName.DrawingDefault)
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Fonts", "osifont-lgpl3fe.ttf");
            if (File.Exists(path) && SKTypeface.FromFile(path) is { } face) return face;
        }
        return SKTypeface.FromFamilyName(family) ?? SKTypeface.FromFamilyName("sans-serif");
    }

    private static double[] Numbers(string text) => text.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)
        .Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray();

    private static float Number(XElement element, string key, float fallback = 0) =>
        element.Attribute(key) is { } a ? float.Parse(a.Value, CultureInfo.InvariantCulture) : fallback;

    private static SKColor Ink(XElement group, PaperColor color)
    {
        var ink = SKColor.Parse(group.Attribute("color")!.Value);
        var gray = (byte)Math.Round(.2126 * ink.Red + .7152 * ink.Green + .0722 * ink.Blue);
        var result = color switch
        {
            PaperColor.Monochrome => SKColors.Black,
            PaperColor.Grayscale => new SKColor(gray, gray, gray),
            _ => ink
        };
        return result.WithAlpha((byte)Math.Round(255 * Number(group, "stroke-opacity", 1)));
    }

    // Only the closed set of primitives generated in memory by SvgDrawingExporter is accepted.
    private static void DrawGroup(SKCanvas canvas, XElement group, SKTypeface face, PaperColor color, float weightFactor)
    {
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Color = Ink(group, color),
            StrokeJoin = SKStrokeJoin.Round,
            StrokeWidth = Number(group, "stroke-width") * weightFactor
        };
        foreach (var shape in group.Descendants().Where(e => e.Name.LocalName is not ("g" or "tspan")))
        {
            using var state = new SKAutoCanvasRestore(canvas);
            if (shape.Attribute("transform") is { } transform)
            {
                var rotate = Numbers(transform.Value[7..^1]);
                canvas.RotateDegrees((float)rotate[0], (float)rotate[1], (float)rotate[2]);
            }
            paint.IsStroke = shape.Attribute("stroke")?.Value != "none";
            var dash = (shape.Attribute("stroke-dasharray") ?? group.Attribute("stroke-dasharray"))?.Value;
            using var effect = paint.IsStroke && dash is not (null or "none")
                ? SKPathEffect.CreateDash(Numbers(dash).Select(n => (float)n * weightFactor).ToArray(),
                    Number(shape, "stroke-dashoffset") * weightFactor) : null;
            paint.PathEffect = effect;
            float N(string key) => Number(shape, key);
            switch (shape.Name.LocalName)
            {
                case "text":
                    DrawText(canvas, shape, face, paint);
                    break;
                case "line":
                    canvas.DrawLine(N("x1"), N("y1"), N("x2"), N("y2"), paint);
                    break;
                case "ellipse":
                    canvas.DrawOval(N("cx"), N("cy"), N("rx"), N("ry"), paint);
                    break;
                case "circle":
                    canvas.DrawCircle(N("cx"), N("cy"), N("r"), paint);
                    break;
                case "polyline":
                case "polygon":
                    var points = Numbers(shape.Attribute("points")!.Value);
                    using (var poly = new SKPath())
                    {
                        poly.MoveTo((float)points[0], (float)points[1]);
                        for (var i = 2; i < points.Length; i += 2) poly.LineTo((float)points[i], (float)points[i + 1]);
                        if (shape.Name.LocalName == "polygon") poly.Close();
                        canvas.DrawPath(poly, paint);
                    }
                    break;
                case "path":
                    using (var path = SKPath.ParseSvgPathData(shape.Attribute("d")!.Value)
                        ?? throw new InvalidDataException("A curve could not be drawn."))
                    {
                        if (shape.Attribute("fill-rule")?.Value == "evenodd") path.FillType = SKPathFillType.EvenOdd;
                        canvas.DrawPath(path, paint);
                    }
                    break;
                default: throw new InvalidDataException($"Unsupported sheet primitive {shape.Name.LocalName}.");
            }
        }
        paint.PathEffect = null;
    }

    private static void DrawText(SKCanvas canvas, XElement text, SKTypeface face, SKPaint paint)
    {
        var align = text.Attribute("text-anchor")?.Value switch
        {
            "middle" => SKTextAlign.Center,
            "end" => SKTextAlign.Right,
            _ => SKTextAlign.Left
        };
        using var font = new SKFont(face, Number(text, "font-size")) { LinearMetrics = true, Subpixel = true };
        foreach (var run in text.HasElements ? text.Elements() : [text])
        {
            if (run.Value.Length == 0) continue;
            using var state = new SKAutoCanvasRestore(canvas);
            canvas.Translate(Number(run, "x"), Number(run, "y"));
            if (Number(run, "textLength") is > 0 and var width && font.MeasureText(run.Value) is > 0 and var measured)
                canvas.Scale(width / measured, 1);
            canvas.DrawText(run.Value, 0, 0, align, font, paint);
        }
    }
}
