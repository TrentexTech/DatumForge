using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>A mark stores its center and one arm tip. The second axis is perpendicular.</summary>
public static class CenterGeometry
{
    public static CadPoint[] Tips(CadPoint center, CadPoint tip)
    {
        var dx = tip.X - center.X;
        var dy = tip.Y - center.Y;
        return [tip, new(center.X - dx, center.Y - dy), new(center.X - dy, center.Y + dx), new(center.X + dy, center.Y - dx)];
    }

    internal static DrawingEntity? Mark(DrawingEntity source)
    {
        if (!ObjectSnapper.TryGetCurve(source, out var circle)) return null;
        return new DrawingEntity
        {
            Kind = EntityKind.CenterMark,
            Points = [circle.Center, new(circle.Center.X + 1.2 * circle.Radius, circle.Center.Y)]
        };
    }

    internal static DrawingEntity? Between(DrawingEntity a, DrawingEntity b)
    {
        if (ObjectSnapper.TryGetCurve(a, out var first) && ObjectSnapper.TryGetCurve(b, out var second))
        {
            var distance = EntityInspection.Distance(first.Center, second.Center);
            if (distance < 1e-9) return null;
            var x = (second.Center.X - first.Center.X) / distance;
            var y = (second.Center.Y - first.Center.Y) / distance;
            CadPoint Extend(CadArc arc, double sign) =>
                new(arc.Center.X + sign * x * arc.Radius * 1.2, arc.Center.Y + sign * y * arc.Radius * 1.2);
            return new DrawingEntity { Kind = EntityKind.Centerline, Points = [Extend(first, -1), Extend(second, 1)] };
        }
        if (a.Kind != EntityKind.Line || b.Kind != EntityKind.Line) return null;
        var p = a.Points;
        var q = b.Points;
        var ax = p[1].X - p[0].X;
        var ay = p[1].Y - p[0].Y;
        var bx = q[1].X - q[0].X;
        var by = q[1].Y - q[0].Y;
        var length = double.Hypot(ax, ay);
        if (Math.Abs(ax * by - ay * bx) > 1e-9 * length * double.Hypot(bx, by) ||
            Math.Abs(ax * (q[0].Y - p[0].Y) - ay * (q[0].X - p[0].X)) <= 1e-9 * length) return null;
        var reverse = ax * bx + ay * by < 0;
        CadPoint Mid(int i)
        {
            var other = q[reverse ? 1 - i : i];
            return new(p[i].X / 2 + other.X / 2, p[i].Y / 2 + other.Y / 2);
        }
        return new DrawingEntity { Kind = EntityKind.Centerline, Points = [Mid(0), Mid(1)] };
    }
}
