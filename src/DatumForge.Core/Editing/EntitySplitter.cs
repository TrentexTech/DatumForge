using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>Locate cuts on the stored path and build two independent pieces without editing the drawing.</summary>
internal static class EntitySplitter
{
    internal const double Tolerance = EntityInspection.DefaultTolerance;

    public static bool Closed(DrawingEntity entity) => EntityInspection.Closed(entity, 0);

    // Position is the segment index plus its fractional distance, or radians along a curve.
    internal readonly record struct Cut(CadPoint Point, double Position);

    public static Cut? Locate(DrawingEntity entity, CadPoint input, double tolerance)
    {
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
            if (Near(point, a)) best = new(a, i);
            else if (Near(point, b)) best = new(b, i + 1);
            else best = new(point, i + EntityInspection.Distance(a, point) / EntityInspection.Distance(a, b));
        }
        return best;
    }

    private static bool Near(CadPoint a, CadPoint b) => EntityInspection.Distance(a, b) <= Tolerance;

    public static (DrawingEntity First, DrawingEntity Second)? Divide(DrawingEntity source, Cut cut, CadPoint? anchor)
    {
        var first = cut;
        Cut? second = null;
        if (Closed(source))
        {
            if (anchor is not { } point || Locate(source, point, Tolerance) is not { } start ||
                Near(start.Point, cut.Point)) return null;
            first = start;
            second = cut;
        }
        var left = new DrawingEntity { Id = source.Id, Kind = source.Kind, LayerId = source.LayerId };
        var right = new DrawingEntity { Kind = source.Kind, LayerId = source.LayerId };
        if (ObjectSnapper.TryGetCurve(source, out var arc))
        {
            if (second is { } end)
            {
                var start = arc.StartAngle + first.Position;
                var sweep = ArcGeometry.NormalizePositive(end.Position - first.Position);
                if (!SetArc(left, arc, first.Point, end.Point, start, sweep) ||
                    !SetArc(right, arc, end.Point, first.Point, start + sweep, Math.Tau - sweep)) return null;
            }
            else
            {
                var start = source.Points[0];
                var finish = source.Points[^1];
                var sweep = Math.CopySign(first.Position, arc.SweepAngle);
                if (Near(first.Point, start) || Near(first.Point, finish) || first.Position >= Math.Abs(arc.SweepAngle) ||
                    !SetArc(left, arc, start, first.Point, arc.StartAngle, sweep) ||
                    !SetArc(right, arc, first.Point, finish, arc.StartAngle + sweep, arc.SweepAngle - sweep)) return null;
            }
        }
        else
        {
            var path = EntityInspection.Path(source);
            var last = path.Count - 1;
            if (second is { } end)
            {
                SetPath(left, Slice(path, first, end));
                SetPath(right, Slice(path, end, first));
            }
            else
            {
                if (Near(first.Point, path[0]) || Near(first.Point, path[last])) return null;
                SetPath(left, Slice(path, new(path[0], 0), first));
                SetPath(right, Slice(path, first, new(path[last], last)));
            }
        }
        return EntityInspection.Problem(left) is null && EntityInspection.Problem(right) is null ? (left, right) : null;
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

    private static bool SetArc(DrawingEntity piece, CadArc original, CadPoint from, CadPoint to, double start, double sweep)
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
