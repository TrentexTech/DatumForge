using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public readonly partial record struct CadEllipse
{
    public bool IsArc => Math.Abs(SweepAngle) < Math.Tau;
    public CadPoint Start => PointAt(StartAngle);
    public CadPoint End => IsArc ? PointAt(StartAngle + SweepAngle) : Start;
    public CadPoint Midpoint => PointAt(StartAngle + SweepAngle / 2);
    public CadEllipse Full => this with { StartAngle = 0, SweepAngle = Math.Tau };

    public bool TryArc(double start, double sweep, out CadEllipse arc)
    {
        arc = default;
        if (!double.IsFinite(start) || !(Math.Abs(sweep) is > 0 and < Math.Tau)) return false;
        var candidate = this with { StartAngle = ArcGeometry.NormalizePositive(start), SweepAngle = sweep };
        if (candidate.Start == candidate.End) return false;
        arc = candidate;
        return true;
    }

    internal double Position(double angle) =>
        ArcGeometry.NormalizePositive(Math.Sign(SweepAngle) * (angle - StartAngle));

    internal bool Covers(double angle) => !IsArc || new CadArc(Center, 1, StartAngle, SweepAngle).ContainsAngle(angle, 1e-11);
    internal bool OnSweep(CadPoint point) => !IsArc || Covers(Parameter(point));

    private CadSelectionBounds ArcBounds()
    {
        var box = CadSelectionBounds.FromPoints(Start, End);
        // Each coordinate is A cos(t) + B sin(t). Only extrema on the sweep contribute.
        var x = Math.Atan2(-RadiusY * Sin, RadiusX * Cos);
        var y = Math.Atan2(RadiusY * Cos, RadiusX * Sin);
        if (Covers(x)) box = box.Include(PointAt(x));
        if (Covers(x + Math.PI)) box = box.Include(PointAt(x + Math.PI));
        if (Covers(y)) box = box.Include(PointAt(y));
        if (Covers(y + Math.PI)) box = box.Include(PointAt(y + Math.PI));
        return box;
    }

    // An interior pick can have a second local minimum on the retained side of the ellipse.
    // Find all stationary distances with the same half-angle substitution used for intersections.
    internal IEnumerable<CadPoint> Normals(CadPoint point)
    {
        var (x, y) = Local(point);
        var scale = Math.Max(Math.Max(RadiusX, RadiusY), Math.Max(Math.Abs(x), Math.Abs(y)));
        var a = RadiusX / scale;
        var b = RadiusY / scale;
        var d = b * b - a * a;
        var u = a * (x / scale);
        var v = b * (y / scale);
        for (var sign = 1; sign >= -1; sign -= 2)
        {
            double[] coefficients = [-sign * v, 2 * (d + sign * u), 0, 2 * (sign * u - d), sign * v];
            foreach (var root in EllipseIntersections.Roots(coefficients))
            {
                var angle = 2 * Math.Atan(root) + (sign < 0 ? Math.PI : 0);
                if (Covers(angle)) yield return PointAt(angle);
            }
        }
    }

    private CadPoint NearestOnArc(CadPoint point)
    {
        var nearest = Full.Nearest(point);
        if (OnSweep(nearest)) return nearest;
        var best = EntityInspection.Distance(point, Start) <= EntityInspection.Distance(point, End) ? Start : End;
        foreach (var normal in Normals(point))
            if (EntityInspection.Distance(point, normal) < EntityInspection.Distance(point, best)) best = normal;
        return best;
    }

    public double Length
    {
        get
        {
            if (!IsArc) return Perimeter;
            var rx = RadiusX;
            var ry = RadiusY;
            double Speed(double t) => double.Hypot(rx * Math.Sin(t), ry * Math.Cos(t));
            double Integrate(double left, double right, double a, double m, double b, int depth)
            {
                var center = (left + right) / 2;
                var p = Speed((left + center) / 2);
                var q = Speed((center + right) / 2);
                var fine = (a + 4 * p + 2 * m + 4 * q + b) / 12;
                var coarse = (a + 4 * m + b) / 6;
                if (depth == 0 || Math.Abs(fine - coarse) <= 1e-10 * fine)
                    return (right - left) * (fine + (fine - coarse) / 15);
                return Integrate(left, center, a, p, m, depth - 1) + Integrate(center, right, m, q, b, depth - 1);
            }
            // Start with short intervals so periodic samples cannot hide variation.
            var count = (int)Math.Ceiling(Math.Abs(SweepAngle) / (Math.PI / 4));
            var length = 0d;
            for (var i = 0; i < count; i++)
            {
                var left = StartAngle + SweepAngle * i / count;
                var right = StartAngle + SweepAngle * (i + 1) / count;
                length += Integrate(left, right, Speed(left), Speed((left + right) / 2), Speed(right), 16);
            }
            return Math.Abs(length);
        }
    }
}
