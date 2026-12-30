using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>A drawn segment has bounds. A construction line extends in both directions.</summary>
internal readonly record struct ConstructionLine(CadPoint Start, CadPoint End, bool Bounded = false)
{
    public bool TryIntersect(ConstructionLine other, out CadPoint intersection)
    {
        intersection = default;
        var dx = End.X - Start.X;
        var dy = End.Y - Start.Y;
        var otherDx = other.End.X - other.Start.X;
        var otherDy = other.End.Y - other.Start.Y;
        var productX = dx * otherDy;
        var productY = dy * otherDx;
        var denominator = productX - productY;
        // A fixed area cutoff discards short segments even at right angles.
        const double epsilon = GeometryTolerance.RelativeIntersection;
        if (Math.Abs(denominator) <= epsilon * (Math.Abs(productX) + Math.Abs(productY))) return false;

        var deltaX = other.Start.X - Start.X;
        var deltaY = other.Start.Y - Start.Y;
        var position = (deltaX * otherDy - deltaY * otherDx) / denominator;
        var otherPosition = (deltaX * dy - deltaY * dx) / denominator;
        if (Bounded && (position < -epsilon || position > 1 + epsilon) ||
            other.Bounded && (otherPosition < -epsilon || otherPosition > 1 + epsilon)) return false;

        intersection = new(Start.X + position * dx, Start.Y + position * dy);
        return double.IsFinite(intersection.X) && double.IsFinite(intersection.Y);
    }

    public bool IntersectsSegment(ConstructionLine other, double tolerance = EntitySplitter.Tolerance)
    {
        bool Touches(ConstructionLine edge, CadPoint p) =>
            EntitySplitter.Near(p, ObjectSnapper.ClosestPoint(edge.Start, edge.End, p), tolerance);

        return TryIntersect(other, out _) || Touches(this, other.Start) || Touches(this, other.End) ||
            Touches(other, Start) || Touches(other, End);
    }

    public CadPoint? Direction()
    {
        var dx = End.X - Start.X;
        var dy = End.Y - Start.Y;
        var length = double.Hypot(dx, dy);
        return length > 0 && double.IsFinite(length) ? new(dx / length, dy / length) : null;
    }
}
