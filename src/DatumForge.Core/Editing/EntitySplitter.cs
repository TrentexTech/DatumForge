using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>Locate cuts on the stored path and build two independent pieces without editing the drawing.</summary>
internal static class EntitySplitter
{
    internal const double Tolerance = EntityInspection.DefaultTolerance;

    public static bool Closed(DrawingEntity entity) => EntityInspection.Closed(entity);

    // Position is the segment index plus its fractional distance, or radians along a curve.
    internal readonly record struct Cut(CadPoint Point, double Position);

    public static Cut? Locate(DrawingEntity entity, CadPoint input, double tolerance, double endpointTolerance = Tolerance)
    {
        if (entity.Kind == EntityKind.Bezier)
        {
            var cut = CubicPath.Nearest(entity, input);
            return EntityInspection.Distance(input, cut.Point) <= tolerance ? cut : null;
        }
        if (CadEllipse.TryCreate(entity, out var ellipse))
        {
            var nearest = ellipse.Nearest(input);
            return EntityInspection.Distance(input, nearest) <= tolerance
                ? new(nearest, ellipse.Position(ellipse.Parameter(nearest))) : null;
        }
        if (ObjectSnapper.TryGetCurve(entity, out var arc))
        {
            var dx = input.X - arc.Center.X;
            var dy = input.Y - arc.Center.Y;
            var radius = double.Hypot(dx, dy);
            if (radius == 0 || !double.IsFinite(radius) || Math.Abs(radius - arc.Radius) > tolerance) return null;
            var angle = Math.Atan2(dy, dx);
            var position = ArcGeometry.NormalizePositive(Math.Sign(arc.SweepAngle) * (angle - arc.StartAngle));
            if (position > Math.Abs(arc.SweepAngle)) return null;
            // Radial projection keeps exact inputs (including quadrant points) intact.
            var scale = arc.Radius / radius;
            var point = scale == 1 ? input : new CadPoint(arc.Center.X + dx * scale, arc.Center.Y + dy * scale);
            return new(point, position);
        }

        var path = EntityInspection.Path(entity);
        Cut? best = null;
        for (var i = 0; i + 1 < path.Count; i++)
        {
            var a = path[i];
            var b = path[i + 1];
            var point = ObjectSnapper.ClosestPoint(a, b, input);
            var distance = EntityInspection.Distance(input, point);
            if (!double.IsFinite(distance) || distance > tolerance || best.HasValue && distance == tolerance) continue;
            tolerance = distance;
            best = SegmentCut(i, a, b, point, endpointTolerance);
        }
        return best;
    }

    internal static Cut SegmentCut(int index, CadPoint a, CadPoint b, CadPoint point, double tolerance = Tolerance)
    {
        if (Near(point, a, tolerance)) return new(a, index);
        if (Near(point, b, tolerance)) return new(b, index + 1);
        return new(point, index + EntityInspection.Distance(a, point) / EntityInspection.Distance(a, b));
    }

    internal static bool Near(CadPoint a, CadPoint b, double tolerance = Tolerance) => EntityInspection.Distance(a, b) <= tolerance;

    internal static Cut Start(DrawingEntity source) =>
        new(CadEllipse.TryCreate(source, out var ellipse) ? ellipse.Start : source.Points[0], 0);
    internal static Cut End(DrawingEntity source) => CadEllipse.TryCreate(source, out var ellipse)
        ? new(ellipse.End, Math.Abs(ellipse.SweepAngle)) : new(source.Points[^1],
        source.Kind == EntityKind.Bezier ? (source.Points.Count - 1) / 3 :
        ObjectSnapper.TryGetCurve(source, out var arc) ? Math.Abs(arc.SweepAngle) : source.Points.Count - 1);

    public static (DrawingEntity First, DrawingEntity Second)? Divide(DrawingEntity source, Cut cut, CadPoint? anchor, double tolerance)
    {
        var from = Start(source);
        var to = End(source);
        if (Closed(source))
        {
            if (anchor is not { } point || Locate(source, point, tolerance, tolerance) is not { } start) return null;
            from = to = start;
        }

        var left = Portion(source, from, cut, tolerance);
        var right = Portion(source, cut, to, tolerance);
        if (left is null || right is null) return null;
        right.Id = Guid.NewGuid();
        return (left, right);
    }

    // Follow the stored direction, wrapping across the seam only for closed paths.
    internal static DrawingEntity? Portion(DrawingEntity source, Cut from, Cut to, double tolerance = Tolerance)
    {
        if (Near(from.Point, to.Point, tolerance) || !Closed(source) && from.Position >= to.Position) return null;
        var piece = new DrawingEntity { Id = source.Id, Kind = source.Kind, LayerId = source.LayerId };
        if (source.Kind == EntityKind.Bezier)
            piece.Points = BezierGeometry.Slice(source.Points, from, to);
        else if (CadEllipse.TryCreate(source, out var ellipse))
        {
            var sweep = ArcGeometry.NormalizePositive(to.Position - from.Position);
            if (sweep == 0) return null;
            piece.Kind = EntityKind.EllipticalArc;
            piece.Points = [.. source.Points];
            piece.Radius = source.Radius;
            piece.EllipseStart = ArcGeometry.NormalizePositive(ellipse.StartAngle + Math.CopySign(from.Position, ellipse.SweepAngle));
            piece.EllipseSweep = Math.CopySign(sweep, ellipse.SweepAngle);
        }
        else if (ObjectSnapper.TryGetCurve(source, out var arc))
        {
            var start = arc.StartAngle + Math.CopySign(from.Position, arc.SweepAngle);
            var extent = to.Position - from.Position;
            if (extent < 0) extent += Math.Tau;
            if (!SetArc(piece, arc, from.Point, to.Point, start, Math.CopySign(extent, arc.SweepAngle))) return null;
        }
        else SetPath(piece, Slice(EntityInspection.Path(source), from, to));
        return EntityInspection.Problem(piece) is null ? piece : null;
    }

    // Traverse the closing seam once when the second cut precedes the first.
    private static List<CadPoint> Slice(IReadOnlyList<CadPoint> path, Cut from, Cut to)
    {
        var segments = path.Count - 1;
        var end = to.Position < from.Position ? to.Position + segments : to.Position;
        var points = new List<CadPoint> { from.Point };
        for (var i = (int)from.Position + 1; i < end; i++) points.Add(path[i % segments]);
        points.Add(to.Point);
        return points;
    }

    private static void SetPath(DrawingEntity piece, List<CadPoint> points)
    {
        if (piece.Kind == EntityKind.Rectangle) piece.Kind = EntityKind.Polyline;
        piece.Points = points;
        piece.Radius = piece.Kind == EntityKind.Line ? EntityInspection.Distance(points[0], points[^1]) : 0;
    }

    internal static bool SetArc(DrawingEntity piece, CadArc original, CadPoint from, CadPoint to, double start, double sweep)
    {
        var part = original with { StartAngle = start, SweepAngle = sweep };
        var mid = part.PointAt(0.5);
        // Reject cuts too short to represent reliably with DatumForge's three-point arcs.
        if (!ArcGeometry.TryCreate(from, mid, to, out var actual) ||
            Math.Abs(actual.SweepAngle - sweep) > 1e-7 ||
            Math.Abs(actual.Radius - original.Radius) > original.Radius * 1e-7) return false;
        piece.Kind = EntityKind.Arc;
        piece.Points = [from, mid, to];
        piece.Radius = actual.Radius;
        return true;
    }
}
