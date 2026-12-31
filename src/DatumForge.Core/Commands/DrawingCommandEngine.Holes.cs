using System.Globalization;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private static int DraftSide(string side, bool allowNone = false)
    {
        if (Is(side, "Right")) return 1;
        if (Is(side, "Left")) return -1;
        if (allowNone && Is(side, "None")) return 0;
        throw new ExpressionError(allowNone ? "Choose Left, Right or None for the size note." : "Choose Left or Right.");
    }

    private static string Size(double n) => n.ToString("G12", CultureInfo.InvariantCulture);

    private static double HoleSize(string value, string label)
    {
        try { return DraftNumber(value, true); }
        catch (ExpressionError) { throw new ExpressionError($"Enter a number greater than zero for {label}."); }
    }

    private readonly record struct HoleFeature(string Type, int Side, double Diameter, double Detail, bool CenterMarks);

    private static (string[] Args, bool CenterMarks) ReadHoleOptions(string[] args) =>
        Is(args[^1], "NOMARK") ? (args[..^1], false) : (args, true);

    private DrawingEntity[] ExistingHoles(DrawingEntity[] sources, string operation, string[] arguments)
    {
        var (args, centerMarks) = ReadHoleOptions(arguments);
        if (args.Length != (operation == "THROUGH" ? 2 : 4)) throw new ExpressionError(DraftUsage);
        var feature = ReadHoleFeature(operation, args[^1], args[1..^1], centerMarks);
        var details = Holes(sources, feature);
        if (details.Length == 0)
            throw new ExpressionError("The openings already exist. Choose center marks or a size note to add.");
        return details;
    }

    private static HoleFeature ReadHoleFeature(string type, string side, string[] dimensions, bool centerMarks)
    {
        var noteSide = DraftSide(side, allowNone: true);
        if (type == "THROUGH" && dimensions.Length == 0) return new(type, noteSide, 0, 0, centerMarks);
        if (type is not ("COUNTERBORE" or "COUNTERSINK" or "TAP") || dimensions.Length != 2)
            throw new ExpressionError("Use COUNTERBORE diameter depth, COUNTERSINK diameter angle or TAP diameter pitch.");
        var diameter = HoleSize(dimensions[0], type switch
        {
            "TAP" => "thread diameter",
            "COUNTERSINK" => "mouth diameter",
            _ => "recess diameter"
        });
        var detail = HoleSize(dimensions[1], type switch
        {
            "TAP" => "thread pitch",
            "COUNTERSINK" => "included angle",
            _ => "recess depth"
        });
        if (type == "COUNTERSINK" && detail >= 180) throw new ExpressionError("Enter an included angle between 0° and 180°.");
        if (type == "TAP" && detail >= diameter) throw new ExpressionError("Pitch must be less than the thread diameter.");
        return new(type, noteSide, diameter, detail, centerMarks);
    }

    private DrawingEntity[] Holes(DrawingEntity[] sources, HoleFeature feature)
    {
        if (sources.Length == 0 || sources.Any(e => e.Kind != EntityKind.Circle))
            throw new ExpressionError("Choose one or more circles for the openings, or create a new hole.");
        if (sources.Any(e => Math.Abs(e.Radius - sources[0].Radius) > DistanceTolerance))
            throw new ExpressionError("These circles have different diameters. Choose one size at a time.");
        if (sources.Select(e => e.Points[0]).Distinct().Count() != sources.Length)
            throw new ExpressionError("Choose only one circle at each center.");
        var (operation, side, diameter, detail, centerMarks) = feature;
        var tapped = operation == "TAP";
        var through = operation == "THROUGH";
        var unit = Drawing!.Units.MillimetersPerUnit();
        var scale = sources[0].View?.Scale ?? 1;
        if (sources.Any(s => (s.View?.Scale ?? 1) != scale))
            throw new ExpressionError("Choose holes at one view scale.");
        var r = through ? sources[0].Radius : diameter * scale / (tapped ? unit : 1) / 2;
        if (!through && r <= sources[0].Radius)
        {
            var label = tapped ? "Thread" : operation == "COUNTERBORE" ? "Recess" : "Mouth";
            var symbol = tapped ? "mm" : DimensionGeometry.UnitSymbol(Drawing.Units);
            var minimum = 2 * sources[0].Radius / scale * (tapped ? unit : 1);
            throw new ExpressionError($"{label} diameter must be larger than the opening ({Size(minimum)} {symbol}).");
        }
        List<DrawingEntity> output = [];
        foreach (var source in sources)
        {
            var c = source.Points[0];
            var rim = new CadPoint(c.X + r, c.Y);
            if (!through)
                output.Add(tapped
                    ? new() { Kind = EntityKind.Arc, Points = [rim, new(c.X - r, c.Y), new(c.X, c.Y - r)], Radius = r }
                    : new() { Kind = EntityKind.Circle, Points = [c, rim], Radius = r });
            if (centerMarks)
                output.Add(new() { Kind = EntityKind.CenterMark, Points = [c, new(c.X + r * 1.2, c.Y)] });
        }
        if (side == 0) return [.. output];

        var pilot = $"Ø{Size(2 * sources[0].Radius / scale)} THRU";
        var note = operation switch
        {
            "THROUGH" => pilot,
            "COUNTERBORE" => $"{pilot}  ⌴ Ø{Size(diameter)} ↧{Size(detail)}",
            "COUNTERSINK" => $"{pilot}  ⌵ Ø{Size(diameter)} × {Size(detail)}°",
            _ => $"M{Size(diameter)} × {Size(detail)} THRU"
        };
        var anchor = sources.MaxBy(e => side * e.Points[0].X + e.Points[0].Y)!.Points[0];
        var length = r + 10 / unit;
        var leader = LeaderGeometry.Callout(anchor, tapped ? sources[0].Radius : r, 1,
            new(anchor.X + side * length, anchor.Y + length)) ?? throw new ExpressionError("Invalid leader length.");
        leader.HoleCount = 0;
        var rimSource = (tapped || through ? sources.AsEnumerable() : output).First(e => e.Kind == EntityKind.Circle && e.Points[0] == anchor);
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
