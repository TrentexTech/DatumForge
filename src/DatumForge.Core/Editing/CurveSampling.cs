using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

// The drawing format has straight polyline segments. Keep the actual cut points
// and use at most half a degree between samples for curves without a native result.
internal static class CurveSampling
{
    private const int Steps = 720;

    public static List<CadPoint> Ellipse(CadEllipse ellipse, double start, double sweep,
        CadPoint first, CadPoint last)
    {
        var count = Math.Max(2, (int)Math.Ceiling(Math.Abs(sweep) / Math.Tau * Steps));
        var points = new List<CadPoint>(count + 1) { first };
        for (var i = 1; i < count; i++) points.Add(ellipse.PointAt(start + sweep * i / count));
        points.Add(last);
        return points;
    }

    public static List<CadPoint> Offset(CadEllipse ellipse, double offset, double tolerance)
    {
        // On eccentric ellipses the normal can turn rapidly near an axis tip.
        // Sample the normal angle too, so both parts of the offset stay smooth.
        var samples = new SortedSet<double>();
        for (var i = 0; i < Steps; i++)
        {
            var angle = Math.Tau * i / Steps;
            samples.Add(angle);
            if (i % (Steps / 4) == 0) continue;
            var (sin, cos) = Math.SinCos(angle);
            var t = ArcGeometry.NormalizePositive(Math.Atan2(ellipse.RadiusY * sin, ellipse.RadiusX * cos));
            if (Math.Abs(t * Steps / Math.Tau - Math.Round(t * Steps / Math.Tau)) > 1e-10) samples.Add(t);
        }
        var points = new List<CadPoint>(samples.Count + 1);
        if (ellipse.IsArc)
        {
            points.Add(ellipse.PointAt(ellipse.StartAngle, offset));
            foreach (var t in samples.Where(t => ellipse.Position(t) < Math.Abs(ellipse.SweepAngle)).OrderBy(ellipse.Position))
            {
                var point = ellipse.PointAt(t, offset);
                if (!GeometryTolerance.Near(point, points[^1], tolerance)) points.Add(point);
            }
            var last = ellipse.PointAt(ellipse.StartAngle + ellipse.SweepAngle, offset);
            if (points.Count > 1 && GeometryTolerance.Near(last, points[^1], tolerance)) points[^1] = last;
            else points.Add(last);
            return points;
        }
        foreach (var t in samples) points.Add(ellipse.PointAt(t, offset));
        points.Add(points[0]);
        return points;
    }

    public static List<CadPoint> Arc(CadArc arc, CadPoint start, CadPoint end)
    {
        var count = Math.Max(2, (int)Math.Ceiling(Math.Abs(arc.SweepAngle) / Math.Tau * Steps));
        var points = new List<CadPoint>(count + 1) { start };
        for (var i = 1; i < count; i++) points.Add(arc.PointAt((double)i / count));
        points.Add(end);
        return points;
    }
}
