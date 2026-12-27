using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

// Map one ellipse to a unit circle, then solve for the parameter of the other curve.
internal static class EllipseIntersections
{
    internal static IEnumerable<CadPoint> Between(CadEllipse ellipse, CadArc arc)
    {
        if (!ellipse.Bounds.Intersects(CadSelectionBounds.Around(arc.Center, arc.Radius))) yield break;
        foreach (var angle in Angles(ellipse, arc.Center, new(arc.Radius, 0), new(0, arc.Radius)))
        {
            if (!arc.ContainsAngle(angle)) continue;
            var (sin, cos) = Math.SinCos(angle);
            var hit = new CadPoint(arc.Center.X + arc.Radius * cos, arc.Center.Y + arc.Radius * sin);
            if (ellipse.OnSweep(hit)) yield return hit;
        }
    }

    internal static IEnumerable<CadPoint> Between(CadEllipse first, CadEllipse second)
    {
        if (!first.Bounds.Intersects(second.Bounds)) yield break;
        if (Math.Min(first.RadiusX, first.RadiusY) < Math.Min(second.RadiusX, second.RadiusY))
            (first, second) = (second, first);
        var x = new CadPoint(second.Cos * second.RadiusX, second.Sin * second.RadiusX);
        var y = new CadPoint(-second.Sin * second.RadiusY, second.Cos * second.RadiusY);
        foreach (var angle in Angles(first, second.Center, x, y))
        {
            var hit = second.PointAt(angle);
            if (second.Covers(angle) && first.OnSweep(hit)) yield return hit;
        }
    }

    private static IEnumerable<double> Angles(CadEllipse frame, CadPoint center, CadPoint xAxis, CadPoint yAxis)
    {
        CadPoint Map(CadPoint v) => new((v.X * frame.Cos + v.Y * frame.Sin) / frame.RadiusX,
            (v.Y * frame.Cos - v.X * frame.Sin) / frame.RadiusY);
        static double Dot(CadPoint a, CadPoint b) => a.X * b.X + a.Y * b.Y;

        var p = Map(new(center.X - frame.Center.X, center.Y - frame.Center.Y));
        var x = Map(xAxis);
        var y = Map(yAxis);
        var xx = Dot(x, x);
        var yy = Dot(y, y);
        var xy = Dot(x, y);
        var px = Dot(p, x);
        var py = Dot(p, y);
        var constant = Dot(p, p) - 1;

        // t = tan(angle / 2). Solve each half separately so |t| <= 1, including
        // the point opposite the parameter origin. Coincident curves have no unique hit.
        foreach (var sign in new[] { 1, -1 })
        {
            double[] coefficients =
            [
                constant + xx + 2 * sign * px,
                4 * (sign * py + xy),
                2 * (constant - xx) + 4 * yy,
                4 * (sign * py - xy),
                constant + xx - 2 * sign * px
            ];
            var scale = coefficients.Max(Math.Abs);
            if (!double.IsFinite(scale) || scale < 1e-14) yield break;
            for (var i = 0; i < coefficients.Length; i++) coefficients[i] /= scale;
            foreach (var t in Roots(coefficients))
            {
                if (sign < 0 && Math.Abs(t) == 1) continue;
                yield return 2 * Math.Atan(t) + (sign < 0 ? Math.PI : 0);
            }
        }
    }

    // Derivative roots separate monotone intervals. Test the separators themselves
    // for tangencies, which would otherwise be missed by sign-change tests.
    internal static IEnumerable<double> Roots(double[] coefficients)
    {
        var degree = coefficients.Length - 1;
        if (degree == 0) yield break;
        double Evaluate(double t)
        {
            var value = coefficients[degree];
            for (var i = degree - 1; i >= 0; i--) value = value * t + coefficients[i];
            return value;
        }

        var derivative = new double[degree];
        for (var i = 1; i <= degree; i++) derivative[i - 1] = i * coefficients[i];
        const double epsilon = 2e-14;
        var left = -1d;
        var previous = Evaluate(left);
        if (Math.Abs(previous) <= epsilon) yield return left;
        foreach (var right in Roots(derivative).Where(t => t > -1 && t < 1).Append(1d))
        {
            var value = Evaluate(right);
            if (Math.Abs(value) <= epsilon) yield return right;
            else if (Math.Abs(previous) > epsilon && (previous < 0) != (value < 0))
            {
                var low = left;
                var high = right;
                for (var i = 0; i < 56; i++)
                {
                    var mid = (low + high) / 2;
                    if ((Evaluate(mid) < 0) == (previous < 0)) low = mid;
                    else high = mid;
                }
                yield return (low + high) / 2;
            }
            left = right;
            previous = value;
        }
    }
}
