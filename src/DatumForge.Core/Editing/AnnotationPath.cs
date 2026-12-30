using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>Visible annotation strokes in drawing units, independent of the stored grip and snap points.</summary>
public sealed record AnnotationPath((CadPoint Start, CadPoint End)[] Lines, AnnotationArrow Arrow,
    AnnotationArrow? OppositeArrow = null, CadArc? Arc = null, CadPoint? Elbow = null)
{
    public static AnnotationPath? Create(DrawingEntity entity, DrawingUnits units)
    {
        if (entity.Kind == EntityKind.Leader && LeaderGeometry.Valid(entity))
        {
            var tip = entity.Points[0];
            var landing = entity.Points[1];
            var distance = double.Hypot(landing.X - tip.X, landing.Y - tip.Y);
            var mm = 1 / units.MillimetersPerUnit();
            var length = AnnotationArrowhead.LeaderLength(distance, mm);
            var elbow = ElbowEnd(tip, landing, mm);
            return new([(tip, landing), (landing, elbow)], AnnotationArrow.Create(tip, landing, length), Elbow: elbow);
        }
        return entity.Kind == EntityKind.Dimension && DimensionGeometry.TryCreate(entity, out var dimension)
            ? ForDimension(dimension, entity.Points[0], entity.Points[1], units)
            : null;
    }

    public static AnnotationPath ForDimension(CadDimension dimension, CadPoint firstReference, CadPoint secondReference,
        DrawingUnits units)
    {
        var (start, end) = (dimension.Start, dimension.End);
        var mm = 1 / units.MillimetersPerUnit();
        var length = AnnotationArrowhead.DimensionLength(dimension.Length, mm);
        if (dimension.AngleArc is { } arc)
        {
            var overshoot = DimensionGeometry.ExtensionOvershootMm * mm;
            (CadPoint End, AnnotationArrow Arrow) Arm(CadPoint point, CadPoint tip, double angle, int sign)
            {
                var (sin, cos) = Math.SinCos(angle);
                var outer = new CadPoint(point.X + cos * overshoot, point.Y + sin * overshoot);
                return (outer, AnnotationArrow.FromDirection(tip, -sign * sin, sign * cos, length));
            }
            var first = Arm(start, arc.Start, arc.StartAngle, 1);
            var second = Arm(end, arc.End, arc.StartAngle + arc.SweepAngle, -1);
            return new([(arc.Center, first.End), (arc.Center, second.End)], first.Arrow, second.Arrow, arc);
        }
        if (dimension.Kind == DimensionKind.Linear)
        {
            var first = DimensionGeometry.ExtensionLine(dimension, firstReference, start, units);
            var second = DimensionGeometry.ExtensionLine(dimension, secondReference, end, units);
            return new([(start, end), first, second],
                AnnotationArrow.Create(start, end, length), AnnotationArrow.Create(end, start, length));
        }

        var landing = secondReference;
        var extension = ((landing.X - end.X) * (end.X - start.X) +
            (landing.Y - end.Y) * (end.Y - start.Y)) / dimension.Length;
        var diameter = dimension.Kind == DimensionKind.Diameter;
        var arrow = AnnotationArrow.Create(end, !diameter && extension > length ? landing : start, length);
        AnnotationArrow? opposite = diameter ? AnnotationArrow.Create(start, end, length) : null;
        (CadPoint Start, CadPoint End)[] lines = diameter ? [(start, end)] : [(start, end), .. RadiusCross(start, mm)];
        if (extension < 0) return new(lines, arrow, opposite);
        var elbow = ElbowEnd(start, landing, mm);
        return new(end == landing ? [.. lines, (landing, elbow)] : [.. lines, (end, landing), (landing, elbow)],
            arrow, opposite, Elbow: elbow);
    }

    public static (CadPoint Start, CadPoint End)[] RadiusCross(CadPoint center, double mm) =>
    [
        (new(center.X - mm, center.Y), new(center.X + mm, center.Y)),
        (new(center.X, center.Y - mm), new(center.X, center.Y + mm))
    ];

    private static CadPoint ElbowEnd(CadPoint start, CadPoint landing, double mm) =>
        new(landing.X + (landing.X < start.X ? -1 : 1) * AnnotationLabel.ElbowMm * mm, landing.Y);

    public CadSelectionBounds IncludeIn(CadSelectionBounds bounds)
    {
        if (Arc is { } arc)
            foreach (var point in ArcGeometry.BoundsPoints(arc)) bounds = bounds.Include(point);
        // Open and filled arrows share the same vertices.
        foreach (var (a, b) in Segments(filled: false))
            bounds = bounds.Include(a).Include(b);
        return bounds;
    }

    internal IEnumerable<(CadPoint Start, CadPoint End)> Segments(bool filled)
    {
        foreach (var line in Lines) yield return line;
        yield return (Arrow.Tip, Arrow.Left);
        yield return (Arrow.Tip, Arrow.Right);
        if (filled) yield return (Arrow.Left, Arrow.Right);
        if (OppositeArrow is not { } other) yield break;
        yield return (other.Tip, other.Left);
        yield return (other.Tip, other.Right);
        if (filled) yield return (other.Left, other.Right);
    }

    internal bool ContainsFill(CadPoint point) => Arrow.Contains(point) || OppositeArrow?.Contains(point) == true;
}

public readonly record struct AnnotationArrow(CadPoint Tip, CadPoint Left, CadPoint Right)
{
    internal static AnnotationArrow Create(CadPoint tip, CadPoint toward, double length)
    {
        var distance = double.Hypot(toward.X - tip.X, toward.Y - tip.Y);
        return FromDirection(tip, (toward.X - tip.X) / distance, (toward.Y - tip.Y) / distance, length);
    }

    internal static AnnotationArrow FromDirection(CadPoint tip, double dx, double dy, double length)
    {
        var width = AnnotationArrowhead.HalfWidth(length);
        var x = tip.X + dx * length;
        var y = tip.Y + dy * length;
        return new(tip, new(x - dy * width, y + dx * width), new(x + dy * width, y - dx * width));
    }

    internal bool Contains(CadPoint point)
    {
        // Vertices run clockwise. Edges are tested separately as segments.
        bool Inside(CadPoint a, CadPoint b) => (b.X - a.X) * (point.Y - a.Y) < (b.Y - a.Y) * (point.X - a.X);
        return Inside(Tip, Left) && Inside(Left, Right) && Inside(Right, Tip);
    }
}
