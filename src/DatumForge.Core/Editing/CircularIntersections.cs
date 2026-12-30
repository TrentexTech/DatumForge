using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

// A full turn represents a circle. Clip each solution to the actual sweeps.
internal static class CircularIntersections
{
    private const double RelativeTolerance = GeometryTolerance.RelativeIntersection;

    public static IEnumerable<CadPoint> WithSegment(CadArc curve, CadPoint start, CadPoint end, bool bounded = true)
    {
        var length = double.Hypot(end.X - start.X, end.Y - start.Y);
        if (length == 0) yield break;

        // Work from the foot of the perpendicular so long segments don't bury
        // a small circle's radius in the quadratic discriminant.
        var ux = (end.X - start.X) / length;
        var uy = (end.Y - start.Y) / length;
        var dx = curve.Center.X - start.X;
        var dy = curve.Center.Y - start.Y;
        var along = dx * ux + dy * uy;
        var perpendicular = dx * uy - dy * ux;
        var gap = curve.Radius - Math.Abs(perpendicular);
        var epsilon = RelativeTolerance * curve.Radius;
        if (gap < -epsilon) yield break;

        var halfChord = gap <= epsilon ? 0 : Math.Sqrt(gap * (curve.Radius + Math.Abs(perpendicular)));
        var foot = new CadPoint(curve.Center.X - perpendicular * uy, curve.Center.Y + perpendicular * ux);
        for (var sign = -1; sign <= 1; sign += 2)
        {
            if (sign == 1 && halfChord == 0) yield break;
            var offset = sign * halfChord;
            var position = along + offset;
            if (bounded && (position < -epsilon || position > length + epsilon)) continue;
            var point = new CadPoint(foot.X + offset * ux, foot.Y + offset * uy);
            if (OnSweep(curve, point)) yield return point;
        }
    }

    public static IEnumerable<CadPoint> Between(CadArc first, CadArc second)
    {
        // Compute the chord from the smaller circle to retain both roots when
        // its diameter is tiny compared with the other circle's radius.
        if (first.Radius > second.Radius) (first, second) = (second, first);
        var dx = second.Center.X - first.Center.X;
        var dy = second.Center.Y - first.Center.Y;
        var distance = double.Hypot(dx, dy);
        var sum = first.Radius + second.Radius;
        var difference = first.Radius - second.Radius;
        var epsilon = RelativeTolerance * sum;
        if (distance == 0 || distance > sum + epsilon || distance < Math.Abs(difference) - epsilon)
            yield break;

        // The common chord is perpendicular to the line joining the centers.
        var ux = dx / distance;
        var uy = dy / distance;
        var along = distance > second.Radius / 2
            ? ((distance - second.Radius) * (distance + second.Radius) + first.Radius * first.Radius) / (2 * distance)
            : (distance + difference * sum / distance) / 2;
        var midpoint = new CadPoint(first.Center.X + along * ux, first.Center.Y + along * uy);
        var halfChord = first.Radius - Math.Abs(along) <= epsilon
            ? 0
            : Math.Sqrt((first.Radius - along) * (first.Radius + along));
        for (var sign = -1; sign <= 1; sign += 2)
        {
            if (sign == 1 && halfChord == 0) yield break;
            var offset = sign * halfChord;
            var point = new CadPoint(midpoint.X - offset * uy, midpoint.Y + offset * ux);
            if (OnSweep(first, point) && OnSweep(second, point)) yield return point;
        }
    }

    private static bool OnSweep(CadArc curve, CadPoint point) =>
        Math.Abs(curve.SweepAngle) >= Math.Tau ||
        curve.ContainsAngle(Math.Atan2(point.Y - curve.Center.Y, point.X - curve.Center.X));
}
