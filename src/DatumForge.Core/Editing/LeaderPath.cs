using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>Visible leader strokes in drawing units, independent of the stored grip and snap points.</summary>
public readonly record struct LeaderPath(CadPoint Start, CadPoint End, CadPoint Landing, CadPoint? Elbow,
    LeaderArrow Arrow, LeaderArrow? OppositeArrow = null)
{
    public int Side => HorizontalDirection(Start, Landing);

    public static bool TryCreate(DrawingEntity entity, DrawingUnits units, out LeaderPath path)
    {
        if (entity.Kind == EntityKind.Leader && LeaderGeometry.Valid(entity))
        {
            var tip = entity.Points[0];
            var landing = entity.Points[1];
            var distance = double.Hypot(landing.X - tip.X, landing.Y - tip.Y);
            var mm = 1 / units.MillimetersPerUnit();
            var length = AnnotationArrowhead.LeaderLength(distance, mm);
            path = new(tip, landing, landing, ElbowEnd(tip, landing, mm),
                LeaderArrow.Create(tip, landing, length));
            return true;
        }
        if (entity.Kind == EntityKind.Dimension && entity.DimensionKind is DimensionKind.Radius or DimensionKind.Diameter &&
            DimensionGeometry.TryCreate(entity, out var dimension))
        {
            path = Radial(dimension, entity.Points[1], 1 / units.MillimetersPerUnit());
            return true;
        }
        path = default;
        return false;
    }

    public static LeaderPath Radial(CadDimension dimension, CadPoint landing, double mm)
    {
        var (start, end) = (dimension.Start, dimension.End);
        var length = AnnotationArrowhead.DimensionLength(dimension.Length, mm);
        var extension = ((landing.X - end.X) * (end.X - start.X) +
            (landing.Y - end.Y) * (end.Y - start.Y)) / dimension.Length;
        var diameter = dimension.Kind == DimensionKind.Diameter;
        var arrow = LeaderArrow.Create(end, !diameter && extension > length ? landing : start, length);
        return new(start, end, landing, extension >= 0 ? ElbowEnd(start, landing, mm) : null,
            arrow, diameter ? LeaderArrow.Create(start, end, length) : null);
    }

    private static int HorizontalDirection(CadPoint start, CadPoint landing) => landing.X < start.X ? -1 : 1;

    private static CadPoint ElbowEnd(CadPoint start, CadPoint landing, double mm) =>
        new(landing.X + HorizontalDirection(start, landing) * AnnotationLabel.ElbowMm * mm, landing.Y);

    internal IEnumerable<(CadPoint Start, CadPoint End)> Segments(bool filled)
    {
        yield return (Start, End);
        if (Elbow is { } elbow)
        {
            if (End != Landing) yield return (End, Landing);
            yield return (Landing, elbow);
        }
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

public readonly record struct LeaderArrow(CadPoint Tip, CadPoint Left, CadPoint Right)
{
    internal static LeaderArrow Create(CadPoint tip, CadPoint toward, double length)
    {
        var distance = double.Hypot(toward.X - tip.X, toward.Y - tip.Y);
        var dx = (toward.X - tip.X) / distance;
        var dy = (toward.Y - tip.Y) / distance;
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
