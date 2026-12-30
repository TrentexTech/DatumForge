using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public enum ArcPointOrder
{
    StartEndMid,
    StartMidEnd
}

public readonly record struct CadArc(CadPoint Center, double Radius, double StartAngle, double SweepAngle)
{
    public CadPoint Start => PointAt(0);
    public CadPoint End => PointAt(1);

    public CadPoint PointAt(double fraction)
    {
        var angle = StartAngle + SweepAngle * fraction;
        return new CadPoint(
            Center.X + Radius * Math.Cos(angle),
            Center.Y + Radius * Math.Sin(angle));
    }

    public bool ContainsAngle(double angle, double tolerance = GeometryTolerance.AngleRadians)
    {
        var distance = SweepAngle >= 0
            ? ArcGeometry.NormalizePositive(angle - StartAngle)
            : ArcGeometry.NormalizePositive(StartAngle - angle);
        return distance <= Math.Abs(SweepAngle) + tolerance || Math.Tau - distance <= tolerance;
    }
}

public static class ArcGeometry
{
    private const double FullTurn = Math.PI * 2;

    public static bool TryCreate(CadPoint start, CadPoint through, CadPoint end, out CadArc arc)
    {
        arc = default;
        var throughX = through.X - start.X;
        var throughY = through.Y - start.Y;
        var endX = end.X - start.X;
        var endY = end.Y - start.Y;
        // Normalize by a power of two. Both the determinant and its error bound
        // then scale together, without squaring huge or tiny drawing coordinates.
        var scale = Math.Max(Math.Max(Math.Abs(throughX), Math.Abs(throughY)), Math.Max(Math.Abs(endX), Math.Abs(endY)));
        if (!double.IsFinite(scale) || scale == 0) return false;
        var exponent = Math.ILogB(scale);
        throughX = Math.ScaleB(throughX, -exponent);
        throughY = Math.ScaleB(throughY, -exponent);
        endX = Math.ScaleB(endX, -exponent);
        endY = Math.ScaleB(endY, -exponent);
        var throughSquared = throughX * throughX + throughY * throughY;
        var endSquared = endX * endX + endY * endY;
        var determinant = 2 * (throughX * endY - throughY * endX);
        var determinantTolerance = Math.Max(throughSquared, endSquared) * GeometryTolerance.RelativeDegeneracy;
        if (Math.Abs(determinant) <= determinantTolerance) return false;

        var center = new CadPoint(
            start.X + Math.ScaleB((throughSquared * endY - endSquared * throughY) / determinant, exponent),
            start.Y + Math.ScaleB((endSquared * throughX - throughSquared * endX) / determinant, exponent));
        var radius = Distance(center, start);
        if (!double.IsFinite(radius) || radius == 0) return false;

        var startAngle = Angle(center, start);
        var endAngle = Angle(center, end);
        var counterClockwiseSweep = NormalizePositive(endAngle - startAngle);
        var sweep = determinant > 0 ? counterClockwiseSweep : counterClockwiseSweep - FullTurn;
        if (Math.Abs(sweep) < GeometryTolerance.AngleRadians || Math.Abs(sweep) >= FullTurn) return false;

        arc = new CadArc(center, radius, startAngle, sweep);
        return true;
    }

    public static CadPoint NearestPoint(CadArc arc, CadPoint point)
    {
        if (Distance(arc.Center, point) <= arc.Radius * GeometryTolerance.RelativeDegeneracy)
            return arc.Start;

        var angle = Angle(arc.Center, point);
        if (arc.ContainsAngle(angle))
            return new CadPoint(
                arc.Center.X + arc.Radius * Math.Cos(angle),
                arc.Center.Y + arc.Radius * Math.Sin(angle));

        var startDistance = Distance(point, arc.Start);
        var endDistance = Distance(point, arc.End);
        var tieTolerance = Math.Max(startDistance, endDistance) * GeometryTolerance.RelativeDegeneracy;
        return startDistance <= endDistance + tieTolerance ? arc.Start : arc.End;
    }

    public static double DistanceTo(CadArc arc, CadPoint point) => Distance(point, NearestPoint(arc, point));

    public static IEnumerable<CadPoint> Quadrants(CadArc arc)
    {
        foreach (var angle in new[] { 0d, Math.PI / 2, Math.PI, Math.PI * 1.5 })
            if (arc.ContainsAngle(angle))
                yield return new CadPoint(
                    arc.Center.X + arc.Radius * Math.Cos(angle),
                    arc.Center.Y + arc.Radius * Math.Sin(angle));
    }

    public static IEnumerable<CadPoint> BoundsPoints(CadArc arc)
    {
        yield return arc.Start;
        yield return arc.End;
        foreach (var quadrant in Quadrants(arc)) yield return quadrant;
    }

    public static IEnumerable<CadPoint> Sample(CadArc arc, int segmentCount)
    {
        segmentCount = Math.Max(1, segmentCount);
        for (var index = 0; index <= segmentCount; index++)
            yield return arc.PointAt((double)index / segmentCount);
    }

    internal static double NormalizePositive(double angle)
    {
        angle %= FullTurn;
        return angle < 0 ? angle + FullTurn : angle;
    }

    private static double Angle(CadPoint center, CadPoint point) =>
        Math.Atan2(point.Y - center.Y, point.X - center.X);

    private static double Distance(CadPoint first, CadPoint second) =>
        EntityGeometry.Distance(first, second);
}
