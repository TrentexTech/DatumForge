using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

internal static class DirectionalSnaps
{
    private const double RelativeTolerance = GeometryTolerance.RelativeIntersection;

    public static CadPoint? PerpendicularFoot(CadPoint start, CadPoint end, CadPoint origin)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        var length = double.Hypot(dx, dy);
        if (length == 0 || !double.IsFinite(length)) return null;

        var ux = dx / length;
        var uy = dy / length;
        var x = origin.X - start.X;
        var y = origin.Y - start.Y;
        var along = x * ux + y * uy;
        // A clamped projection beyond the segment would be an endpoint snap.
        if (along < 0 || along > length) return null;
        var normal = x * uy - y * ux;
        if (Math.Abs(normal) <= RelativeTolerance * (Math.Abs(x * uy) + Math.Abs(y * ux))) return null;
        // Project from the closer base to avoid losing small coordinates
        // when the reference is distant or the segment is very long.
        if (along < Math.Abs(normal))
            return new CadPoint(start.X + along * ux, start.Y + along * uy);
        return new CadPoint(origin.X - normal * uy, origin.Y + normal * ux);
    }

    public static IEnumerable<(CadPoint Point, ObjectSnapKind Kind)> OnCurve(
        CadArc curve, CadPoint origin, ObjectSnapMode modes)
    {
        var dx = origin.X - curve.Center.X;
        var dy = origin.Y - curve.Center.Y;
        var distance = double.Hypot(dx, dy);
        if (distance == 0 || !double.IsFinite(distance)) yield break;

        var ux = dx / distance;
        var uy = dy / distance;
        var radius = curve.Radius;
        var gap = distance - radius;
        var epsilon = RelativeTolerance * radius;
        if (modes.HasFlag(ObjectSnapMode.Perpendicular))
        {
            // Both radial intersections are normal to the curve. Skip the origin itself.
            if (Math.Abs(gap) > epsilon && Contact(radius, 0) is { } near)
                yield return (near, ObjectSnapKind.Perpendicular);
            if (Contact(-radius, 0) is { } far)
                yield return (far, ObjectSnapKind.Perpendicular);
        }

        if (!modes.HasFlag(ObjectSnapMode.Tangent) || gap <= epsilon) yield break;

        // The radius and the tangent form a right triangle. Factor the
        // difference of squares to retain both contacts near the circle.
        var ratio = radius / distance;
        var along = radius * ratio;
        var offset = radius * Math.Sqrt(gap / distance * (1 + ratio));
        if (Contact(along, offset) is { } left) yield return (left, ObjectSnapKind.Tangent);
        if (Contact(along, -offset) is { } right) yield return (right, ObjectSnapKind.Tangent);

        CadPoint? Contact(double radial, double transverse)
        {
            var x = radial * ux - transverse * uy;
            var y = radial * uy + transverse * ux;
            if (Math.Abs(curve.SweepAngle) < Math.Tau && !curve.ContainsAngle(Math.Atan2(y, x), RelativeTolerance))
                return null;
            return new CadPoint(curve.Center.X + x, curve.Center.Y + y);
        }
    }
}
