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
            foreach (var t in PolynomialRoots.InInterval(coefficients))
            {
                if (sign < 0 && Math.Abs(t) == 1) continue;
                yield return 2 * Math.Atan(t) + (sign < 0 ? Math.PI : 0);
            }
        }
    }
}
