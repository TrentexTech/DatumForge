using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>Local X follows the first radius. The perpendicular radius can be longer or shorter.</summary>
public readonly partial record struct CadEllipse
{
    public CadPoint Center { get; }
    public double RadiusX { get; }
    public double RadiusY { get; }
    public double Cos { get; }
    public double Sin { get; }
    public double StartAngle { get; private init; }
    public double SweepAngle { get; private init; } = Math.Tau;
    public double Angle => Math.Atan2(Sin, Cos);
    public double Area => Math.PI * RadiusX * RadiusY;

    private CadEllipse(CadPoint center, CadPoint axis, double rx, double ry)
    {
        Center = center;
        RadiusX = rx;
        RadiusY = ry;
        Cos = (axis.X - center.X) / rx;
        Sin = (axis.Y - center.Y) / rx;
    }

    public static DrawingEntity FromMappedAxes(CadPoint origin, double ax, double ay, double bx, double by)
    {
        var second = double.Hypot(bx, by);
        if (Math.Abs(ax * bx + ay * by) > 1e-12 * double.Hypot(ax, ay) * second)
        {
            // Shear makes the transformed radius vectors oblique. Recover the principal
            // axes from the eigenvectors of M Mᵀ and the two singular values of M.
            var angle = 0.5 * Math.Atan2(2 * (ax * ay + bx * by), ax * ax + bx * bx - ay * ay - by * by);
            var first = (double.Hypot(ax + by, ay - bx) + double.Hypot(ax - by, ay + bx)) / 2;
            second = Math.Abs(ax * by - ay * bx) / first;
            ax = first * Math.Cos(angle);
            ay = first * Math.Sin(angle);
        }
        return new() { Kind = EntityKind.Ellipse, Points = [origin, new(origin.X + ax, origin.Y + ay)], Radius = second };
    }
    public static bool TryCreate(DrawingEntity entity, out CadEllipse ellipse)
    {
        ellipse = default;
        if (entity.Kind is not (EntityKind.Ellipse or EntityKind.EllipticalArc) || entity.Points.Count != 2 ||
            !TryCreate(entity.Points[0], entity.Points[1], entity.Radius, out var full)) return false;
        if (entity.Kind == EntityKind.EllipticalArc)
            return full.TryArc(entity.EllipseStart, entity.EllipseSweep, out ellipse);
        ellipse = full;
        return true;
    }

    public static bool TryCreate(CadPoint center, CadPoint axis, double ry, out CadEllipse ellipse)
    {
        ellipse = default;
        var rx = double.Hypot(axis.X - center.X, axis.Y - center.Y);
        if (!(rx > 0 && ry > 0) || !double.IsFinite(rx + ry)) return false;
        var candidate = new CadEllipse(center, axis, rx, ry);
        var bounds = candidate.Bounds;
        if (!double.IsFinite(bounds.Left) || !double.IsFinite(bounds.Right) ||
            !double.IsFinite(bounds.Bottom) || !double.IsFinite(bounds.Top) ||
            bounds.Left == bounds.Right || bounds.Bottom == bounds.Top) return false;
        ellipse = candidate;
        return true;
    }

    public CadSelectionBounds Bounds
    {
        get
        {
            if (IsArc) return ArcBounds();
            var dx = double.Hypot(RadiusX * Cos, RadiusY * Sin);
            var dy = double.Hypot(RadiusX * Sin, RadiusY * Cos);
            return new(Center.X - dx, Center.Y - dy, Center.X + dx, Center.Y + dy);
        }
    }

    public CadPoint Local(CadPoint point)
    {
        var dx = point.X - Center.X;
        var dy = point.Y - Center.Y;
        return new(dx * Cos + dy * Sin, dy * Cos - dx * Sin);
    }

    public CadPoint World(double x, double y) =>
        new(Center.X + (x * Cos - y * Sin), Center.Y + (x * Sin + y * Cos));

    public CadPoint Quadrant(int index) => index switch
    {
        0 => World(RadiusX, 0),
        1 => World(0, RadiusY),
        2 => World(-RadiusX, 0),
        3 => World(0, -RadiusY),
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };

    // In the pointer's quadrant the squared distance has one minimum. Its derivative
    // changes sign there, including for points inside a highly eccentric ellipse.
    public CadPoint Nearest(CadPoint point)
    {
        if (IsArc) return NearestOnArc(point);
        var (x, y) = Local(point);
        if (x == 0 && y == 0) return Quadrant(RadiusX <= RadiusY ? 0 : 1);
        var scale = Math.Max(Math.Max(RadiusX, RadiusY), Math.Max(Math.Abs(x), Math.Abs(y)));
        var a = RadiusX / scale;
        var b = RadiusY / scale;
        var u = Math.Abs(x) / scale;
        var v = Math.Abs(y) / scale;
        if (y == 0 && a * u >= a * a - b * b) return Quadrant(x > 0 ? 0 : 2);
        if (x == 0 && b * v >= b * b - a * a) return Quadrant(y > 0 ? 1 : 3);
        double low = 0, high = 0.5;
        for (var i = 0; i < 54; i++)
        {
            var mid = (low + high) / 2;
            var (sin, cos) = double.SinCosPi(mid);
            var derivative = (b * b - a * a) * sin * cos + a * u * sin - b * v * cos;
            if (derivative > 0) high = mid;
            else low = mid;
        }
        var (s, c) = double.SinCosPi((low + high) / 2);
        return World(Math.CopySign(RadiusX * c, x), Math.CopySign(RadiusY * s, y));
    }

    private CadPoint Unit(CadPoint point)
    {
        var local = Local(point);
        return new(local.X / RadiusX, local.Y / RadiusY);
    }

    public double Parameter(CadPoint point)
    {
        var unit = Unit(point);
        return ArcGeometry.NormalizePositive(Math.Atan2(unit.Y, unit.X));
    }

    internal bool Contains(CadPoint point)
    {
        var unit = Unit(point);
        return double.Hypot(unit.X, unit.Y) < 1;
    }

    public CadPoint PointAt(double angle, double offset = 0)
    {
        var (sin, cos) = double.SinCosPi(angle / Math.PI);
        var x = RadiusX * cos;
        var y = RadiusY * sin;
        if (offset == 0) return World(x, y);
        // A parallel curve follows the unit normal, not a ray from the center.
        var nx = RadiusY * cos;
        var ny = RadiusX * sin;
        var length = double.Hypot(nx, ny);
        return World(x + offset * (nx / length), y + offset * (ny / length));
    }

    public IEnumerable<CadPoint> Intersections(CadPoint start, CadPoint end, bool bounded = true)
    {
        // In normalized coordinates the ellipse is a unit circle.
        var a = Unit(start);
        var b = Unit(end);
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var length = double.Hypot(dx, dy);
        if (length == 0 || !double.IsFinite(length)) yield break;
        dx /= length;
        dy /= length;
        var offset = a.X * dy - a.Y * dx;
        var along = -(a.X * dx + a.Y * dy);
        if (Math.Abs(offset) > 1 + 1e-12) yield break;
        var half = Math.Abs(offset) >= 1 - 1e-14 ? 0 : Math.Sqrt(1 - offset * offset);
        if (!bounded || along - half >= -1e-10 && along - half <= length + 1e-10)
        {
            var hit = World((offset * dy - half * dx) * RadiusX, (-offset * dx - half * dy) * RadiusY);
            if (OnSweep(hit)) yield return hit;
        }
        if (half > 0 && (!bounded || along + half >= -1e-10 && along + half <= length + 1e-10))
        {
            var hit = World((offset * dy + half * dx) * RadiusX, (-offset * dx + half * dy) * RadiusY);
            if (OnSweep(hit)) yield return hit;
        }
    }

    public IEnumerable<CadPoint> Tangencies(CadPoint reference)
    {
        var p = Unit(reference);
        var distance = double.Hypot(p.X, p.Y);
        if (distance <= 1) yield break;
        var angle = Math.Atan2(p.Y, p.X);
        var delta = Math.Acos(1 / distance);
        if (Covers(angle + delta)) yield return PointAt(angle + delta);
        if (Covers(angle - delta)) yield return PointAt(angle - delta);
    }

    // Complete elliptic integral of the second kind via the arithmetic-geometric mean.
    public double Perimeter
    {
        get
        {
            var major = Math.Max(RadiusX, RadiusY);
            var b = Math.Min(RadiusX, RadiusY) / major;
            if (b < 1e-8) return 4 * major;
            var a = 1d;
            var sum = (1 + b * b) / 2;
            for (var weight = 1; weight <= 65536 && a - b > 1e-16; weight *= 2)
            {
                var c = (a - b) / 2;
                sum -= weight * c * c;
                (a, b) = ((a + b) / 2, Math.Sqrt(a * b));
            }
            return 2 * Math.PI * major * sum / a;
        }
    }
}
