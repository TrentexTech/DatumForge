using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public readonly partial record struct CubicSpan
{
    internal IEnumerable<CadPoint> Intersections(CubicSpan other, double tolerance)
    {
        if (!ControlBounds.Intersects(other.ControlBounds) || this == other ||
            this == new CubicSpan(other.End, other.Second, other.First, other.Start)) yield break;

        // Eliminate u from Q(u) - P(t) = 0. With the origin at Q(0), only the constant
        // coefficient in u depends on t. The Bézout determinant has degree at most nine.
        var p = Coefficients(other.Start);
        var q = other.Coefficients(other.Start);
        var scale = q.Max(v => double.Hypot(v.X, v.Y));
        if (!(scale > 0) || !double.IsFinite(scale)) yield break;
        for (var i = 0; i < 4; i++)
        {
            p[i] = new(p[i].X / scale, p[i].Y / scale);
            q[i] = new(q[i].X / scale, q[i].Y / scale);
        }
        var equation = Resultant(p, q);
        foreach (var t in Roots(equation))
        {
            // The implicit curve also includes Q outside the bounded parameter range.
            var hit = PointAt(t);
            if (!other.ControlBounds.Contains(hit)) continue;
            var nearest = CubicPath.Nearest(other.Start, [other], hit);
            if (GeometryTolerance.Near(nearest.Point, hit, tolerance)) yield return hit;
        }
    }

    private static double[] Resultant(CadPoint[] p, CadPoint[] q)
    {
        double[] Column(int index) => p.Select(point => Cross(q[index], point)).ToArray();
        var g = Cross(q[1], q[2]);
        var h = Cross(q[1], q[3]);
        var k = Cross(q[2], q[3]);
        // A straight span may still have nonuniform parameter speed.
        const double epsilon = GeometryTolerance.RelativeIntersection;
        if (Math.Max(Math.Abs(g), Math.Max(Math.Abs(h), Math.Abs(k))) < epsilon)
            return Column(Enumerable.Range(1, 3).MaxBy(i => Dot(q[i], q[i])));

        var d = Column(1);
        var e = Column(2);
        if (double.Hypot(q[3].X, q[3].Y) < epsilon)
        {
            // Degree-elevated quadratic, e.g. SVG Q or T.
            var quadratic = new double[7];
            Accumulate(quadratic, g, d, [1]);
            Accumulate(quadratic, -1, e, e);
            return quadratic;
        }

        // Symmetric Bézout matrix [d e f; e f+g h; f h k].
        var f = Column(3);
        var middle = (double[])f.Clone();
        middle[0] += g;
        var cubic = new double[10];
        Accumulate(cubic, k, d, middle);
        Accumulate(cubic, -h * h, d, [1]);
        Accumulate(cubic, -k, e, e);
        Accumulate(cubic, 2 * h, e, f);
        var square = new double[7];
        Accumulate(square, 1, f, f);
        Accumulate(cubic, -1, square, middle);
        return cubic;
    }

    private static void Accumulate(double[] sum, double factor, double[] a, double[] b)
    {
        for (var i = 0; i < a.Length; i++)
            for (var j = 0; j < b.Length; j++)
                sum[i + j] += factor * a[i] * b[j];
    }
}
