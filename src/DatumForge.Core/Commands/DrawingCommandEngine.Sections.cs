using System.Globalization;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private static DrawingEntity Hatch(DrawingEntity[] sources, double spacing, double angle,
        HatchPattern pattern = HatchPattern.Parallel, CadPoint? origin = null, bool associative = true) =>
        HatchGeometry.Create(sources, pattern, spacing, angle, origin, associative)
            ?? throw new ExpressionError("Select circles, rectangles, ellipses or closed paths.");

    private DrawingEntity Caption(CadPoint point, string text, double height) =>
        CreateText(point, text, height, 0, TextJustification.Center, TextVerticalAlignment.Middle)
            ?? throw new ExpressionError("Check caption and letter height.");

    private DrawingEntity[] AxialSection(DrawingEntity[] sources, string[] args)
    {
        var length = DraftNumber(args[1], true);
        var depth = DraftNumber(args[2]);
        var oil = DraftNumber(args[3]) / 2;
        var station = DraftNumber(args[4]);
        var gap = DraftNumber(args[5], true);
        var spacing = DraftNumber(args[6], true);
        var letter = args[7].ToUpperInvariant();
        if (letter.Length != 1 || !char.IsAsciiLetter(letter[0])) throw new ExpressionError("Enter one section letter.");
        if (depth < 0 || depth >= length || oil < 0 || oil > 0 && (station <= oil || station + oil >= length))
            throw new ExpressionError("Keep the seat and the full oil passage inside the axial length.");
        var bores = sources.Where(e => e.Kind == EntityKind.Circle).OrderBy(e => e.Radius)
            .Take(depth > 0 ? 2 : 1).ToArray();
        if (bores.Length != (depth > 0 ? 2 : 1) || sources.Length != bores.Length + 1)
            throw new ExpressionError("Select one outer profile, the bore circle and a seat circle for a nonzero seat depth.");
        var bore = bores[0];
        var seat = bores[^1];
        var center = bore.Points[0];
        if (depth > 0 && (EntityGeometry.Distance(center, seat.Points[0]) > DistanceTolerance || seat.Radius <= bore.Radius))
            throw new ExpressionError("Choose concentric circles with a larger seat.");
        var outer = sources.Except(bores).Single();
        if (HatchGeometry.Boundary(outer) is not { } loop || EntityGeometry.SelectionBounds([outer]) is not { } box)
            throw new ExpressionError("Use a closed outer profile.");

        // In the rotated scan frame, horizontal distances are heights in the end view.
        var spans = new HatchGeometry.Profile([loop], 90).Prepare().Spans(-center.X).ToArray();
        if (spans.Length != 1 || spans[0].Left >= center.Y - seat.Radius || spans[0].Right <= center.Y + seat.Radius)
            throw new ExpressionError("The vertical cut must cross one continuous body around the seat.");
        var (bottom, top) = spans[0];
        var x = box.Right + gap;
        var height = Drawing!.DimensionStyle.LabelHeightMm / Drawing.Units.MillimetersPerUnit();
        CadPoint P(double along, double y) => new(x + along, y);
        DrawingEntity Wall(double start, double end, int side)
        {
            var edge = side > 0 ? top : bottom;
            var near = center.Y + side * seat.Radius;
            var far = center.Y + side * bore.Radius;
            List<CadPoint> path = [P(start, edge), P(start, start < depth ? near : far)];
            if (start < depth && depth < end)
            {
                path.Add(P(depth, near));
                path.Add(P(depth, far));
            }
            path.Add(P(end, end <= depth ? near : far));
            path.Add(P(end, edge));
            path.Add(path[0]);
            return new() { Kind = EntityKind.Polyline, Points = path };
        }

        List<DrawingEntity> walls = [Wall(0, length, -1)];
        if (oil > 0)
        {
            walls.Add(Wall(0, station - oil, 1));
            walls.Add(Wall(station + oil, length, 1));
        }
        else walls.Add(Wall(0, length, 1));
        List<DrawingEntity> result = [.. walls, Hatch([.. walls], spacing, 45),
            new() { Kind = EntityKind.Centerline, Points = [P(-height, center.Y), P(length + height, center.Y)] },
            Caption(P(length / 2, bottom - 2 * height), $"SECTION {letter}–{letter}", height)];
        if (oil > 0)
            result.Add(new() { Kind = EntityKind.Centerline, Points = [P(station, center.Y), P(station, top + height)] });
        GroupView(result, $"Section {letter}");

        var low = box.Bottom - 2 * height;
        var high = box.Top + 2 * height;
        result.Add(new() { Kind = EntityKind.Centerline, Points = [new(center.X, low), new(center.X, high)] });
        foreach (var y in new[] { low, high })
        {
            var tip = new CadPoint(center.X, y);
            result.Add(Edge(tip, new(center.X - 2 * height, y)));
            foreach (var sign in new[] { -1, 1 })
                result.Add(Edge(tip, new(center.X - height, y + sign * height / 3)));
            result.Add(Caption(new(center.X - 3 * height, y), letter, height));
        }
        return [.. result];
    }

    private DrawingEntity[] Section(DrawingEntity[] sources, string[] args)
    {
        if (EntityGeometry.SelectionBounds(sources) is not { } box)
            throw new ExpressionError("Select the closed plate profile and through holes.");
        var cut = Is(args[1], "Mid") ? (box.Bottom + box.Top) / 2 : DraftNumber(args[1]);
        var depth = DraftNumber(args[2], true);
        var gap = DraftNumber(args[3], true);
        var spacing = DraftNumber(args[4], true);
        var letter = args[5].ToUpperInvariant();
        if (letter.Length != 1 || !char.IsAsciiLetter(letter[0])) throw new ExpressionError("Enter one section letter.");
        var top = box.Bottom - gap;
        var bottom = top - depth;
        var boundaries = sources.Select(e => HatchGeometry.Boundary(e)
            ?? throw new ExpressionError("Select the closed plate profile and through holes.")).ToArray();
        var spans = new HatchGeometry.Profile(boundaries, 0).Prepare().Spans(cut);
        var material = spans.Select(span => new DrawingEntity
        {
            Kind = EntityKind.Rectangle,
            Points = [.. RectangleGeometry.FromOppositeCorners(new(span.Left, bottom), new(span.Right, top))]
        }).ToArray();
        if (material.Length == 0) throw new ExpressionError("The cut must pass through material.");
        var height = Math.Min(depth / 4, 3.5 / Drawing!.Units.MillimetersPerUnit());
        var left = box.Left - 2 * height;
        var right = box.Right + 2 * height;
        List<DrawingEntity> result = [.. material, Hatch(material, spacing, 45),
            new() { Kind = EntityKind.Centerline, Points = [new(left, cut), new(right, cut)] },
            Caption(new((left + right) / 2, bottom - 2 * height), $"SECTION {letter}–{letter}", height)];
        GroupView(result.Where(e => e.Kind != EntityKind.Centerline), $"Section {letter}");
        foreach (var x in new[] { left, right })
        {
            result.Add(Edge(new(x, cut), new(x, cut + 2 * height)));
            foreach (var sign in new[] { -1, 1 })
                result.Add(Edge(new(x, cut), new(x + sign * height / 3, cut + height)));
            result.Add(Caption(new(x, cut + 3 * height), letter, height));
        }
        return [.. result];
    }
}
