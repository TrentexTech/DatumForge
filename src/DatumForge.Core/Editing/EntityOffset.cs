using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>Parallel paths with straight, mitered joins. The original geometry is never edited.</summary>
internal static class EntityOffset
{
    private const double Tolerance = EntityInspection.DefaultTolerance;

    // Positive means radially outward on curves and left of traversal on straight paths.
    public static int Side(DrawingEntity source, CadPoint pick)
    {
        if (CadEllipse.TryCreate(source, out var ellipse))
        {
            if (EntityInspection.Distance(ellipse.Nearest(pick), pick) <= Tolerance) return 0;
            return ellipse.Contains(pick) ? -1 : 1;
        }
        if (ObjectSnapper.TryGetCurve(source, out var arc))
        {
            var gap = EntityInspection.Distance(arc.Center, pick) - arc.Radius;
            return Math.Abs(gap) > Tolerance ? Math.Sign(gap) : 0;
        }

        var path = EntityInspection.Path(source);
        var nearest = double.PositiveInfinity;
        var signed = 0d;
        var inside = false;
        for (var i = 1; i < path.Count; i++)
        {
            var a = path[i - 1];
            var b = path[i];
            if (new ConstructionLine(a, b).Direction() is not { } direction) return 0;
            var gap = direction.X * (pick.Y - a.Y) - direction.Y * (pick.X - a.X);
            var distance = EntityInspection.Distance(pick, ObjectSnapper.ClosestPoint(a, b, pick));
            if (distance <= Tolerance) return 0;
            // A corner can be closest on both edges. Prefer the clearer side.
            if (distance < nearest || distance == nearest && Math.Abs(gap) > Math.Abs(signed))
            {
                nearest = distance;
                signed = gap;
            }
            if ((a.Y > pick.Y) != (b.Y > pick.Y) && (gap > 0) == (b.Y > a.Y)) inside = !inside;
        }
        if (!EntitySplitter.Closed(source)) return Math.Abs(signed) > Tolerance ? Math.Sign(signed) : 0;
        // A pick beyond a corner can lie on the extension of an edge. Use polygon containment.
        var area = EntityInspection.SignedArea(path);
        return double.IsFinite(area) ? Math.Sign(area) * (inside ? 1 : -1) : 0;
    }

    public static DrawingEntity? Create(DrawingEntity source, double signedDistance, out string error)
    {
        error = "The offset cannot be represented accurately.";
        var copy = new DrawingEntity { Kind = source.Kind, LayerId = source.LayerId };
        if (CadEllipse.TryCreate(source, out var ellipse))
        {
            var minor = Math.Min(ellipse.RadiusX, ellipse.RadiusY);
            var major = Math.Max(ellipse.RadiusX, ellipse.RadiusY);
            if (-signedDistance >= minor * (minor / major))
            {
                error = "An inward ellipse offset must be smaller than its minimum radius of curvature.";
                return null;
            }
            if (ellipse.PointAt(0, signedDistance) == ellipse.Quadrant(0)) return null;
            copy.Kind = EntityKind.Polyline;
            copy.Points = CurveSampling.Offset(ellipse, signedDistance);
        }
        else if (ObjectSnapper.TryGetCurve(source, out var arc))
        {
            var radius = arc.Radius + signedDistance;
            if (radius <= 0)
            {
                error = "Choose an inward distance smaller than the radius.";
                return null;
            }
            if (!double.IsFinite(radius) || radius == arc.Radius) return null;
            if (source.Kind == EntityKind.Circle)
            {
                copy.Radius = radius;
                copy.Points = [arc.Center];
                if (source.Points.Count == 2)
                {
                    var direction = new ConstructionLine(arc.Center, source.Points[1]).Direction() ?? new CadPoint(1, 0);
                    copy.Points.Add(new(arc.Center.X + radius * direction.X, arc.Center.Y + radius * direction.Y));
                }
            }
            else
            {
                var offset = arc with { Radius = radius };
                if (!EntitySplitter.SetArc(copy, offset, offset.Start, offset.End, offset.StartAngle, offset.SweepAngle))
                    return null;
            }
        }
        else
        {
            var path = EntityInspection.Path(source);
            var closed = EntitySplitter.Closed(source);
            if (IntersectsItself(path, closed))
            {
                error = "Choose a polyline without self-intersections.";
                return null;
            }
            if (ParallelPath(path, closed, signedDistance) is not { } result || IntersectsItself(result, closed))
            {
                error = "Offset would collapse or cross an edge. Choose a smaller distance or the other side.";
                return null;
            }
            if (source.Kind == EntityKind.Rectangle)
            {
                result.RemoveAt(result.Count - 1);
                copy.Radius = EntityInspection.Distance(result[0], result[2]);
            }
            else if (source.Kind == EntityKind.Line) copy.Radius = EntityInspection.Distance(result[0], result[1]);
            copy.Points = result;
        }

        if (!double.IsFinite(copy.Radius) || EntityInspection.Problem(copy) is not null) return null;
        error = "";
        return copy;
    }

    private static List<CadPoint>? ParallelPath(IReadOnlyList<CadPoint> path, bool closed, double distance)
    {
        var count = path.Count - 1;
        var normals = new CadPoint[count];
        for (var i = 0; i < count; i++)
        {
            if (new ConstructionLine(path[i], path[i + 1]).Direction() is not { } unit) return null;
            normals[i] = new(-unit.Y, unit.X);
        }

        var points = new List<CadPoint>(path.Count);
        for (var i = 0; i < path.Count; i++)
        {
            if (closed && i == count)
            {
                points.Add(points[0]);
                break;
            }
            var before = i == 0 ? normals[closed ? count - 1 : 0] : normals[i - 1];
            var after = i == count ? normals[^1] : normals[i];
            // The intersection lies on the angle bisector, at the same normal distance from both edges.
            var x = before.X + after.X;
            var y = before.Y + after.Y;
            var denominator = x * x + y * y;
            if (denominator < 1e-14) return null;
            var scale = distance * (2 / denominator);
            var point = new CadPoint(path[i].X + scale * x, path[i].Y + scale * y);
            if (!double.IsFinite(point.X) || !double.IsFinite(point.Y) || point == path[i]) return null;
            points.Add(point);
        }
        for (var i = 0; i < count; i++)
        {
            var dx = points[i + 1].X - points[i].X;
            var dy = points[i + 1].Y - points[i].Y;
            // Even a simple-looking inset can have passed through a zero-length edge.
            if (dx * normals[i].Y - dy * normals[i].X <= Tolerance) return null;
        }
        return points;
    }

    private static bool IntersectsItself(IReadOnlyList<CadPoint> path, bool closed)
    {
        // Sweep along the longer axis so long polylines need few exact intersection tests.
        var count = path.Count - 1;
        if (count < 3) return false;
        var bounds = CadSelectionBounds.Around(path[0], 0);
        var edges = new (int Index, CadSelectionBounds Box)[count];
        for (var i = 0; i < count; i++)
        {
            bounds = bounds.Include(path[i + 1]);
            edges[i] = (i, CadSelectionBounds.FromPoints(path[i], path[i + 1]));
        }
        var horizontal = bounds.Right - bounds.Left >= bounds.Top - bounds.Bottom;
        double Start(CadSelectionBounds box) => horizontal ? box.Left : box.Bottom;
        Array.Sort(edges, (a, b) => Start(a.Box).CompareTo(Start(b.Box)));
        for (var i = 0; i < count; i++)
        {
            var (a, box) = edges[i];
            var range = box.Inflate(Tolerance);
            var end = horizontal ? range.Right : range.Top;
            var edge = new ConstructionLine(path[a], path[a + 1], true);
            for (var j = i + 1; j < count && Start(edges[j].Box) <= end; j++)
            {
                var (b, otherBox) = edges[j];
                var gap = Math.Abs(a - b);
                if (gap == 1 || closed && gap == count - 1 || !range.Intersects(otherBox)) continue;
                var other = new ConstructionLine(path[b], path[b + 1], true);
                if (edge.IntersectsSegment(other)) return true;
            }
        }
        return false;
    }
}
