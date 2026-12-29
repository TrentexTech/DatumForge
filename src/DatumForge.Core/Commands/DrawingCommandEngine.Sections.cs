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
