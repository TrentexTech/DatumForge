using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>One cubic Bézier segment of a fit-point spline, with parameter from zero to one.</summary>
public readonly record struct CubicSpan(CadPoint Start, CadPoint First, CadPoint Second, CadPoint End)
{
    internal CadSelectionBounds ControlBounds => CadSelectionBounds.FromPoints(Start, End).Include(First).Include(Second);

    private static CadPoint Mix(CadPoint a, CadPoint b, double t) =>
        new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    public CadPoint PointAt(double t)
    {
        if (t == 0) return Start;
        if (t == 1) return End;
        var middle = Mix(First, Second, t);
        return Mix(Mix(Mix(Start, First, t), middle, t), Mix(middle, Mix(Second, End, t), t), t);
    }

    private static CadPoint Difference(CadPoint a, CadPoint b) => new(a.X - b.X, a.Y - b.Y);
    private static double Dot(CadPoint a, CadPoint b) => a.X * b.X + a.Y * b.Y;
    private static double Cross(CadPoint a, CadPoint b) => a.X * b.Y - a.Y * b.X;

    // Expand relative to the query point, avoiding cancellation far from the origin.
    private CadPoint[] Coefficients(CadPoint origin)
    {
        var a = Difference(First, Start);
        var b = Difference(Second, First);
        var c = Difference(End, Second);
        return [Difference(Start, origin), new(3 * a.X, 3 * a.Y),
            new(3 * (b.X - a.X), 3 * (b.Y - a.Y)), new(c.X - 2 * b.X + a.X, c.Y - 2 * b.Y + a.Y)];
    }

    private static IEnumerable<double> Roots(double[] coefficients)
    {
        var scale = coefficients.Max(Math.Abs);
        if (scale == 0 || !double.IsFinite(scale)) return [];
        for (var i = 0; i < coefficients.Length; i++) coefficients[i] /= scale;
        return PolynomialRoots.InInterval(coefficients, 0);
    }

    public CadSelectionBounds Bounds
    {
        get
        {
            var box = CadSelectionBounds.FromPoints(Start, End);
            var p = Coefficients(Start);
            foreach (var t in Roots([p[1].X, 2 * p[2].X, 3 * p[3].X])) box = box.Include(PointAt(t));
            foreach (var t in Roots([p[1].Y, 2 * p[2].Y, 3 * p[3].Y])) box = box.Include(PointAt(t));
            return box;
        }
    }

    internal IEnumerable<CadPoint> ContactPoints(CadPoint reference, bool tangent)
    {
        // For a normal, (P - reference) dot P' vanishes. For a tangent use the cross product.
        var p = Coefficients(reference);
        var coefficients = new double[6];
        for (var i = 0; i <= 3; i++)
            for (var j = 1; j <= 3; j++)
                coefficients[i + j - 1] += j * (tangent ? Cross(p[i], p[j]) : Dot(p[i], p[j]));
        foreach (var t in Roots(coefficients))
        {
            var hit = PointAt(t);
            if (!tangent || hit != reference) yield return hit;
        }
    }

    internal IEnumerable<CadPoint> Intersections(CadPoint start, CadPoint end, bool bounded = true)
    {
        var direction = Difference(end, start);
        var equation = Coefficients(start).Select(p => Cross(p, direction)).ToArray();
        foreach (var t in Roots(equation))
        {
            var hit = PointAt(t);
            if (!bounded || CadSelectionBounds.FromPoints(start, end).Contains(hit)) yield return hit;
        }
    }

    internal IEnumerable<CadPoint> Intersections(CadArc circle)
    {
        var p = Coefficients(circle.Center);
        foreach (var t in RadiusRoots(p, circle.Radius))
        {
            var hit = PointAt(t);
            if (circle.ContainsAngle(Math.Atan2(hit.Y - circle.Center.Y, hit.X - circle.Center.X))) yield return hit;
        }
    }

    internal IEnumerable<CadPoint> Intersections(CadEllipse ellipse)
    {
        var p = Coefficients(ellipse.Center);
        for (var i = 0; i < p.Length; i++)
        {
            var (x, y) = p[i];
            p[i] = new((x * ellipse.Cos + y * ellipse.Sin) / ellipse.RadiusX,
                (y * ellipse.Cos - x * ellipse.Sin) / ellipse.RadiusY);
        }
        foreach (var t in RadiusRoots(p, 1))
        {
            var hit = PointAt(t);
            if (ellipse.OnSweep(hit)) yield return hit;
        }
    }

    private static IEnumerable<double> RadiusRoots(CadPoint[] p, double radius)
    {
        var equation = new double[7];
        equation[0] = -radius * radius;
        for (var i = 0; i <= 3; i++)
            for (var j = 0; j <= 3; j++)
                equation[i + j] += Dot(p[i], p[j]);
        return Roots(equation);
    }

    internal double SignedArea(CadPoint origin)
    {
        // Integrate (x dy - y dx) / 2 exactly over this span.
        var p = Coefficients(origin);
        var area = 0d;
        for (var i = 0; i <= 3; i++)
            for (var j = 1; j <= 3; j++)
                area += Cross(p[i], p[j]) * j / (i + j);
        return area / 2;
    }

    public double Length
    {
        get
        {
            var p = Coefficients(Start);
            double Speed(double t) => double.Hypot(p[1].X + t * (2 * p[2].X + t * 3 * p[3].X),
                p[1].Y + t * (2 * p[2].Y + t * 3 * p[3].Y));

            return CurveLength.Integrate(Speed, 0, 1);
        }
    }

    internal void AppendFlattened(List<CadPoint> points, double tolerance, int depth = 0)
    {
        var a = Start;
        var d = End;
        double Gap(CadPoint p) => EntityInspection.Distance(p, ObjectSnapper.ClosestPoint(a, d, p));
        if (depth == 10 || Math.Max(Gap(First), Gap(Second)) <= tolerance)
        {
            if (points[^1] != End) points.Add(End);
            return;
        }
        var ab = Mix(Start, First, .5);
        var bc = Mix(First, Second, .5);
        var cd = Mix(Second, End, .5);
        var mid = PointAt(.5);
        new CubicSpan(Start, ab, Mix(ab, bc, .5), mid).AppendFlattened(points, tolerance, depth + 1);
        new CubicSpan(mid, Mix(bc, cd, .5), cd, End).AppendFlattened(points, tolerance, depth + 1);
    }
}
