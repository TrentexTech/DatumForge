using System.Globalization;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private sealed class Profile(DrawingEntity[] sources, double degrees)
    {
        private readonly (double Sin, double Cos) _axis = double.SinCosPi(degrees / 180);
        private readonly List<(CadPoint A, CadPoint B)> _segments = [];
        private readonly List<(CadPoint Center, double Radius)> _circles = [];
        private double _low = double.PositiveInfinity;
        private double _high = double.NegativeInfinity;

        private CadPoint Local(CadPoint p) => new(p.X * _axis.Cos + p.Y * _axis.Sin, p.Y * _axis.Cos - p.X * _axis.Sin);
        private CadPoint World(double x, double y) => new(x * _axis.Cos - y * _axis.Sin, x * _axis.Sin + y * _axis.Cos);

        public Profile Prepare()
        {
            foreach (var source in sources)
            {
                if (source.Kind == EntityKind.Circle)
                {
                    var c = Local(source.Points[0]);
                    _circles.Add((c, source.Radius));
                    _low = Math.Min(_low, c.Y - source.Radius);
                    _high = Math.Max(_high, c.Y + source.Radius);
                    continue;
                }
                var points = source.Kind switch
                {
                    EntityKind.Rectangle => RectangleGeometry.Corners(source.Points),
                    EntityKind.Polyline when source.Points.Count >= 4 && source.Points[0] == source.Points[^1]
                        => source.Points.Skip(1).ToArray(),
                    _ => throw new ExpressionError("Select closed polylines, rectangles or circles.")
                };
                var a = Local(points[^1]);
                foreach (var p in points)
                {
                    var b = Local(p);
                    _low = Math.Min(_low, b.Y);
                    _high = Math.Max(_high, b.Y);
                    if (a.Y != b.Y) _segments.Add(a.Y < b.Y ? (a, b) : (b, a));
                    a = b;
                }
            }
            return this;
        }

        public IEnumerable<(double Left, double Right)> Spans(double y)
        {
            List<double> cuts = [];
            // Count a vertex once when crossing, twice or zero times at an extremum.
            foreach (var (a, b) in _segments)
                if (a.Y <= y && y < b.Y)
                    cuts.Add(a.X + (b.X - a.X) * ((y - a.Y) / (b.Y - a.Y)));
            foreach (var (center, radius) in _circles)
            {
                var t = (y - center.Y) / radius;
                if (Math.Abs(t) >= 1) continue;
                var dx = radius * Math.Sqrt(1 - t * t);
                cuts.Add(center.X - dx);
                cuts.Add(center.X + dx);
            }
            cuts.Sort();
            for (var i = 1; i < cuts.Count; i += 2)
                if (cuts[i] - cuts[i - 1] > 1e-9) yield return (cuts[i - 1], cuts[i]);
        }

        public DrawingEntity[] Strokes(double spacing)
        {
            var count = Math.Ceiling((_high - _low) / spacing);
            if (!double.IsFinite(count) || count > 10000 || count * (_segments.Count + _circles.Count) > 4000000)
                throw new ExpressionError("Select closed profiles and increase hatch spacing or reduce complexity.");
            var start = _low + ((_high - _low) - (count - 1) * spacing) / 2;
            List<DrawingEntity> result = [];
            for (var i = 0; i < count; i++)
            {
                var y = start + i * spacing;
                foreach (var (left, right) in Spans(y))
                {
                    if (result.Count >= 10000) throw new ExpressionError("Increase hatch spacing.");
                    result.Add(Edge(World(left, y), World(right, y)));
                }
            }
            return [.. result];
        }
    }

    private static DrawingEntity[] Hatch(DrawingEntity[] sources, double spacing, double angle) =>
        new Profile(sources, angle).Prepare().Strokes(spacing);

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
        var spans = new Profile(sources, 0).Prepare().Spans(cut);
        var material = spans.Select(span => new DrawingEntity
        {
            Kind = EntityKind.Rectangle,
            Points = [.. RectangleGeometry.FromOppositeCorners(new(span.Left, bottom), new(span.Right, top))]
        }).ToArray();
        if (material.Length == 0) throw new ExpressionError("The cut must pass through material.");
        var height = Math.Min(depth / 4, 3.5 / Drawing!.Units.MillimetersPerUnit());
        var left = box.Left - 2 * height;
        var right = box.Right + 2 * height;
        List<DrawingEntity> result = [.. material, .. Hatch(material, spacing, 45),
            new() { Kind = EntityKind.Centerline, Points = [new(left, cut), new(right, cut)] },
            Caption(new((left + right) / 2, bottom - 2 * height), $"SECTION {letter}–{letter}", height)];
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
