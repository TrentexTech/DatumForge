using System.Text.Json;
using System.Xml.Linq;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Export;

public sealed partial class SvgDrawingExporter
{
    private XElement Hatch(DrawingEntity entity)
    {
        static string Pair(CadPoint p) => $"{N(p.X)} {N(-p.Y)}";
        var hatch = entity.Hatch!;
        var group = new XElement(Svg + "g",
            new XAttribute("data-hatch", hatch.Pattern),
            new XAttribute("data-angle", N(hatch.Angle)),
            new XAttribute("data-spacing", N(hatch.Spacing)),
            new XAttribute("data-associative", hatch.Associative),
            new XAttribute("data-loops", JsonSerializer.Serialize(hatch.Loops)),
            new XAttribute("data-contours", string.Join(' ', entity.Points.Select(Pair))));
        List<string> figures = [];
        foreach (var loop in HatchGeometry.Contours(entity))
        {
            if (loop.Kind == EntityKind.Circle)
            {
                var c = loop.Points[0];
                var radius = loop.Radius;
                var r = N(radius);
                Include(new(c.X - radius, c.Y - radius));
                Include(new(c.X + radius, c.Y + radius));
                var right = Pair(new(c.X + radius, c.Y));
                var left = Pair(new(c.X - radius, c.Y));
                figures.Add($"M {right} A {r} {r} 0 0 1 {left} A {r} {r} 0 0 1 {right} Z");
            }
            else
            {
                foreach (var p in loop.Points) Include(p);
                figures.Add("M " + string.Join(" L ", loop.Points.Select(Pair)) + " Z");
            }
        }
        if (hatch.Pattern == HatchPattern.Solid)
            group.Add(new XElement(Svg + "path", new XAttribute("fill", "currentColor"), new XAttribute("stroke", "none"),
                new XAttribute("fill-rule", "evenodd"), new XAttribute("d", string.Join(' ', figures))));
        else
            foreach (var s in HatchGeometry.Strokes(entity)) group.Add(Line(s.Start, s.End));
        return group;
    }
}
