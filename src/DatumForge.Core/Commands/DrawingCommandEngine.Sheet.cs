using System.Globalization;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private DrawingEntity[] Sheet(string[] args)
    {
        var paper = args[1].ToUpperInvariant();
        var (width, height) = paper switch
        {
            "A4" => (297d, 210d),
            "A3" => (420d, 297d),
            "LETTER" => (279.4, 215.9),
            _ => throw new ExpressionError("Choose A4, A3 or Letter.")
        };
        var printable = Drawing!.Layers.Where(l => l.IsVisible && l.IsPrintable).Select(l => l.Id).ToHashSet();
        var bounds = EntityGeometry.SelectionBounds(Drawing.Entities.Where(e => printable.Contains(e.LayerId))) ?? default;
        var unit = Drawing.Units.MillimetersPerUnit();
        const double inset = 10, block = 32;
        var minimum = unit * Math.Max((bounds.Right - bounds.Left) / (width - 4 * inset),
            (bounds.Top - bounds.Bottom) / (height - 4 * inset - block));
        var scale = Is(args[2], "Auto") ? Math.Max(1, Math.Ceiling(minimum)) : DraftNumber(args[2], true);
        if (minimum > scale) throw new ExpressionError($"Increase the scale denominator to at least {Size(Math.Ceiling(minimum))}.");
        var mm = scale / unit;
        var left = (bounds.Left + bounds.Right - width * mm) / 2;
        var bottom = (bounds.Bottom + bounds.Top - (height + block) * mm) / 2;
        CadPoint P(double x, double y) => new(left + x * mm, bottom + y * mm);
        List<DrawingEntity> result = [];
        void Box(double x, double y, double w, double h) => result.Add(new()
        {
            Kind = EntityKind.Rectangle,
            Points = [.. RectangleGeometry.FromOppositeCorners(P(x, y), P(x + w, y + h))]
        });
        Box(0, 0, width, height);
        Box(inset, inset, width - 2 * inset, height - 2 * inset);
        var x = width - inset - 180;
        result.Add(Edge(P(x, inset), P(x, inset + block)));
        result.Add(Edge(P(x, inset + block), P(x + 180, inset + block)));
        result.Add(Edge(P(x, inset + 16), P(x + 180, inset + 16)));
        Cell(0, 16, 110, "TITLE", args[4]);
        Cell(110, 16, 50, "DRAWING NO.", args[3]);
        Cell(160, 16, 20, "REV", args[6]);
        Cell(0, 0, 90, "MATERIAL", args[5]);
        Cell(90, 0, 35, "SCALE", $"1:{Size(scale)}");
        Cell(125, 0, 25, "UNITS", DimensionGeometry.UnitSymbol(Drawing.Units));
        Cell(150, 0, 30, "SHEET", paper);
        return [.. result];

        void Cell(double offset, double row, double span, string name, string text)
        {
            var start = x + offset;
            var y = inset + row;
            if (offset > 0) result.Add(Edge(P(start, y), P(start, y + 16)));
            if (string.IsNullOrWhiteSpace(text)) throw new ExpressionError($"Enter a value for {name}.");
            var ems = MeasurePlacement(text, TextJustification.Center, TextVerticalAlignment.Middle).WidthInEms;
            var size = Math.Min(4, (span - 4) / ems);
            if (size < 1.8) throw new ExpressionError($"Shorten {name} to fit the title block.");
            result.Add(Caption(P(start + span / 2, y + 12.5), name, 2.2 * mm));
            result.Add(Caption(P(start + span / 2, y + 5.5), text, size * mm));
        }
    }
}
