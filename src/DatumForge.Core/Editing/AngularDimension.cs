using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>Two fixed rays from three points, or two lines with four possible sectors.</summary>
internal readonly record struct AngularDimension(CadPoint First, CadPoint Vertex, CadPoint Second, bool FromLines = false)
{
    private const double MinAngle = 1e-10;

    public static bool TryFromLines(DrawingEntity first, DrawingEntity second, out AngularDimension rays)
    {
        rays = default;
        var a = new ConstructionLine(first.Points[0], first.Points[1]);
        var b = new ConstructionLine(second.Points[0], second.Points[1]);
        if (!a.TryIntersect(b, out var vertex)) return false;
        CadPoint FarEnd(ConstructionLine line) =>
            EntityInspection.Distance(line.Start, vertex) > EntityInspection.Distance(line.End, vertex) ? line.Start : line.End;
        rays = new(FarEnd(a), vertex, FarEnd(b), true);
        return rays.TryPlace(null, null, out _, out _);
    }

    public bool TryPlace(CadPoint? pick, double? requestedRadius, out CadDimension dimension, out AngularDimension placed)
    {
        dimension = default;
        placed = default;
        var a = EntityInspection.Distance(Vertex, First);
        var b = EntityInspection.Distance(Vertex, Second);
        var distance = pick is { } p ? EntityInspection.Distance(Vertex, p) : Math.Min(a, b) * .6;
        var radius = requestedRadius ?? distance;
        if (distance < 1e-9) pick = null;
        if (!double.IsFinite(radius) || !double.IsFinite(distance) || !double.IsFinite(a) || !double.IsFinite(b) ||
            radius < 1e-9 || a < 1e-9 || b < 1e-9) return false;

        var first = First;
        var second = Second;
        if (FromLines)
        {
            var u = new CadPoint((First.X - Vertex.X) / a, (First.Y - Vertex.Y) / a);
            var v = new CadPoint((Second.X - Vertex.X) / b, (Second.Y - Vertex.Y) / b);
            static double Cross(CadPoint x, CadPoint y) => x.X * y.Y - x.Y * y.X;
            var cross = Cross(u, v);
            if (Math.Abs(cross) < MinAngle) return false;
            if (pick is { } cursor)
            {
                // Express the placement direction as a combination of the line directions.
                // Its coefficient signs identify the two rays surrounding the cursor.
                var d = new CadPoint((cursor.X - Vertex.X) / distance, (cursor.Y - Vertex.Y) / distance);
                var reverseFirst = Cross(d, v) * Math.Sign(cross) < -MinAngle;
                var reverseSecond = Cross(u, d) * Math.Sign(cross) < -MinAngle;
                if (reverseFirst) u = new(-u.X, -u.Y);
                if (reverseSecond) v = new(-v.X, -v.Y);
            }
            first = new(Vertex.X + radius * u.X, Vertex.Y + radius * u.Y);
            second = new(Vertex.X + radius * v.X, Vertex.Y + radius * v.Y);
        }

        if (!TryCreate(first, Vertex, second, radius, out dimension)) return false;
        var arc = dimension.AngleArc!.Value;
        var reverse = !FromLines && pick is { } position
            ? !arc.ContainsAngle(Math.Atan2(position.Y - Vertex.Y, position.X - Vertex.X))
            : arc.SweepAngle > Math.PI;
        if (reverse)
        {
            (first, second) = (second, first);
            if (!TryCreate(first, Vertex, second, radius, out dimension)) return false;
        }
        placed = new(first, Vertex, second);
        return true;
    }

    public static bool TryCreate(CadPoint first, CadPoint vertex, CadPoint second, double radius, out CadDimension dimension)
    {
        dimension = default;
        var a = EntityInspection.Distance(vertex, first);
        var b = EntityInspection.Distance(vertex, second);
        if (!double.IsFinite(a) || !double.IsFinite(b) || !double.IsFinite(radius) ||
            a < 1e-9 || b < 1e-9 || radius < 1e-9) return false;
        var start = Math.Atan2(first.Y - vertex.Y, first.X - vertex.X);
        var sweep = ArcGeometry.NormalizePositive(Math.Atan2(second.Y - vertex.Y, second.X - vertex.X) - start);
        if (sweep < MinAngle || Math.Tau - sweep < MinAngle || !double.IsFinite(radius * sweep)) return false;
        var arc = new CadArc(vertex, radius, start, sweep);
        if (!double.IsFinite(vertex.X + radius) || !double.IsFinite(vertex.X - radius) ||
            !double.IsFinite(vertex.Y + radius) || !double.IsFinite(vertex.Y - radius) ||
            arc.Start == arc.End || arc.Start == vertex || arc.End == vertex) return false;
        dimension = new(a > radius ? first : arc.Start, b > radius ? second : arc.End, arc.PointAt(.5),
            radius * sweep, Kind: DimensionKind.Angular, AngleArc: arc);
        return true;
    }

    public static bool TryGetArc(DrawingEntity entity, out CadArc arc)
    {
        arc = default;
        if (entity.DimensionKind != DimensionKind.Angular || !DimensionGeometry.TryCreate(entity, out var dimension) ||
            dimension.AngleArc is not { } angle) return false;
        arc = angle;
        return true;
    }
}
