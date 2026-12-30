using System.Globalization;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private static int DraftSide(string side) =>
        Is(side, "Right") ? 1 : Is(side, "Left") ? -1 : throw new ExpressionError("Choose Left or Right.");

    private static string Size(double n) => n.ToString("G12", CultureInfo.InvariantCulture);

    private DrawingEntity[] Holes(DrawingEntity[] sources, string operation, string[] args)
    {
        if (sources.Length == 0 || sources.Any(e => e.Kind != EntityKind.Circle || Math.Abs(e.Radius - sources[0].Radius) > DistanceTolerance)
            || sources.Select(e => e.Points[0]).Distinct().Count() != sources.Length)
            throw new ExpressionError("Select equal pilot circles at distinct centers.");
        var diameter = DraftNumber(args[1], true);
        var detail = DraftNumber(args[2], true);
        var side = DraftSide(args[3]);
        var tapped = operation == "TAP";
        var unit = Drawing!.Units.MillimetersPerUnit();
        var scale = sources[0].View?.Scale ?? 1;
        if (sources.Any(s => (s.View?.Scale ?? 1) != scale))
            throw new ExpressionError("Choose holes at one view scale.");
        var r = diameter * scale / (tapped ? unit : 1) / 2;
        if (r <= sources[0].Radius) throw new ExpressionError("Outer diameter must exceed the pilot diameter.");
        if (operation == "COUNTERSINK" && detail >= 180) throw new ExpressionError("Enter an included angle below 180°.");
        if (tapped && detail >= diameter) throw new ExpressionError("Pitch must be less than the nominal diameter.");
        var pilot = $"Ø{Size(2 * sources[0].Radius / scale)} THRU";
        var note = operation switch
        {
            "COUNTERBORE" => $"{pilot}  ⌴ Ø{Size(diameter)} ↧{Size(detail)}",
            "COUNTERSINK" => $"{pilot}  ⌵ Ø{Size(diameter)} × {Size(detail)}°",
            _ => $"M{Size(diameter)} × {Size(detail)} THRU"
        };
        List<DrawingEntity> output = [];
        foreach (var source in sources)
        {
            var c = source.Points[0];
            var rim = new CadPoint(c.X + r, c.Y);
            output.Add(tapped
                ? new() { Kind = EntityKind.Arc, Points = [rim, new(c.X - r, c.Y), new(c.X, c.Y - r)], Radius = r }
                : new() { Kind = EntityKind.Circle, Points = [c, rim], Radius = r });
            output.Add(new() { Kind = EntityKind.CenterMark, Points = [c, new(c.X + r * 1.2, c.Y)] });
        }
        var anchor = sources.MaxBy(e => side * e.Points[0].X + e.Points[0].Y)!.Points[0];
        var length = r + 10 / unit;
        var leader = LeaderGeometry.Callout(anchor, tapped ? sources[0].Radius : r, 1,
            new(anchor.X + side * length, anchor.Y + length)) ?? throw new ExpressionError("Invalid leader length.");
        leader.HoleCount = 0;
        var rimSource = (tapped ? sources.AsEnumerable() : output).First(e => e.Kind == EntityKind.Circle && e.Points[0] == anchor);
        leader.Attachment = LeaderGeometry.HoleLink(rimSource, [rimSource]);
        leader.Radius = 0;
        leader.Text = sources.Length == 1 ? note : $"{sources.Length} × {note}";
        output.Add(leader);
        return [.. output];
    }

    private DrawingEntity[] EdgeSymbol(DrawingEntity[] sources, string operation, string[] args)
    {
        if (sources is not [{ Kind: EntityKind.Line } line]) throw new ExpressionError("Select one straight edge.");
        var (a, b) = (line.Points[0], line.Points[1]);
        var distance = EntityInspection.Distance(a, b);
        var h = Drawing!.DimensionStyle.LabelHeightMm / Drawing.Units.MillimetersPerUnit();
        var side = DraftSide(args[2]);
        var nx = side * (b.Y - a.Y) / distance;
        var ny = -side * (b.X - a.X) / distance;
        CadPoint P(double along, double normal) => new((a.X + b.X) / 2 + h * (along * ny + normal * nx),
            (a.Y + b.Y) / 2 + h * (normal * ny - along * nx));
        if (operation == "DATUM")
        {
            var letter = args[1].ToUpperInvariant();
            if (letter.Length != 1 || !char.IsAsciiLetter(letter[0])) throw new ExpressionError("Choose a datum letter.");
            return [Edge(P(-0.5, 0), P(0.5, 0)), Edge(P(-0.5, 0), P(0, 0.8)), Edge(P(0, 0.8), P(0.5, 0)),
                Edge(P(0, 0.8), P(0, 2)), new() { Kind = EntityKind.Rectangle,
                    Points = [P(-1, 2), P(1, 2), P(1, 4), P(-1, 4)] }, Caption(P(0, 3), letter, h)];
        }
        var roughness = Size(DraftNumber(args[1], true));
        var text = $"Ra {roughness}";
        var width = MeasurePlacement(text, TextJustification.Center, TextVerticalAlignment.Middle).WidthInEms + 1;
        var label = CreateText(P(1.5 + width / 2, 3.35), text, h,
            TextGeometry.NormalizeDegrees(Math.Atan2(-nx, ny) * 180 / Math.PI), TextJustification.Center, TextVerticalAlignment.Middle)
            ?? throw new ExpressionError("Invalid surface label.");
        return [Edge(P(-0.75, 1.3), P(0, 0)), Edge(P(0, 0), P(1.5, 2.6)),
            Edge(P(-0.75, 1.3), P(0.75, 1.3)), Edge(P(1.5, 2.6), P(1.5 + width, 2.6)), label];
    }
}
