using System.Globalization;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private DrawingEntity[] TitleRow(DrawingEntity[] selection, string[] args)
    {
        if (selection.Length == 0) throw new ExpressionError("Select the title block or its top horizontal edge.");
        var horizontal = selection.Where(e => e.Kind == EntityKind.Line && e.Points.Count == 2 &&
            Math.Abs(e.Points[0].Y - e.Points[1].Y) < DistanceTolerance).OrderByDescending(e => e.Points[0].Y).FirstOrDefault();
        var reference = horizontal ?? (selection.Length == 1 && selection[0].Kind == EntityKind.Rectangle ? selection[0] : null);
        if (reference == null || EntityGeometry.SelectionBounds([reference]) is not { } box)
            throw new ExpressionError("Select a horizontal line, rectangle or generated title block.");
        var width = box.Right - box.Left;
        var height = Is(args[3], "Auto") ? width / 18 : DraftNumber(args[3], true);
        if (width <= 0 || height > width / 3) throw new ExpressionError("Choose a shorter row height.");
        var split = box.Left + width * .28;
        var top = box.Top + height;
        var mid = box.Top + height / 2;
        DrawingEntity Cell(double left, double right, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new ExpressionError("Enter both field name and value.");
            var placement = MeasurePlacement(text, TextJustification.Center, TextVerticalAlignment.Middle);
            var size = Math.Min(height * .4, (right - left - height * .5) / placement.WidthInEms);
            if (size < height * .18) throw new ExpressionError("Shorten the text to keep the row readable.");
            return Caption(new((left + right) / 2, mid), text, size);
        }
        DrawingEntity[] row =
        [
            Edge(new(box.Left, box.Top), new(box.Left, top)), Edge(new(box.Left, top), new(box.Right, top)),
            Edge(new(box.Right, box.Top), new(box.Right, top)), Edge(new(split, box.Top), new(split, top)),
            Cell(box.Left, split, args[1]), Cell(split, box.Right, args[2])
        ];
        foreach (var item in row) item.View = reference.View;
        return row;
    }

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
        var bounds = EntityGeometry.SelectionBounds(Drawing.Entities.Where(e => e.IsViewVisible && printable.Contains(e.LayerId))) ?? default;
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
        result.AddRange(TitleBlock(P(width - inset - 180, inset), mm, paper, args[4], args[3], args[6],
            args[5], $"1:{Size(scale)}", DimensionGeometry.UnitSymbol(Drawing.Units)));
        return [.. result];
    }

    public DrawingEntity[] TitleBlock(CadPoint origin, double mm, string paper, string title, string number,
        string revision, string material, string scale, string units)
    {
        CadPoint P(double x, double y) => new(origin.X + x * mm, origin.Y + y * mm);
        List<DrawingEntity> result = [Edge(P(0, 0), P(0, 32)), Edge(P(0, 32), P(180, 32)), Edge(P(0, 16), P(180, 16))];
        Cell(0, 16, 110, "TITLE", title);
        Cell(110, 16, 50, "DRAWING NO.", number);
        Cell(160, 16, 20, "REV", revision);
        Cell(0, 0, 90, "MATERIAL", material);
        Cell(90, 0, 35, "SCALE", scale);
        Cell(125, 0, 25, "UNITS", units);
        Cell(150, 0, 30, "SHEET", paper);
        return [.. result];

        void Cell(double offset, double row, double span, string name, string text)
        {
            var start = offset;
            var y = row;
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
