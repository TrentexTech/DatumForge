using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>The portion added beyond one endpoint. An arc follows the outward direction.</summary>
public sealed record ExtendPreview(bool AtStart, CadPoint From, CadPoint To, CadArc? AddedArc)
{
    public CadEllipse? AddedEllipse { get; init; }
}

internal static class EntityExtender
{
    // Use distance along the path so a folded polyline or major arc has a predictable halfway point.
    public static bool? PickStart(DrawingEntity source, CadPoint point, double tolerance)
    {
        if (CadEllipse.TryCreate(source, out var ellipse))
        {
            if (GeometryTolerance.Near(point, ellipse.Start, tolerance)) return true;
            if (GeometryTolerance.Near(point, ellipse.End, tolerance)) return false;
            if (EntitySplitter.Locate(source, point, tolerance) is not { } cut) return null;
            return ellipse.TryArc(ellipse.StartAngle, Math.CopySign(cut.Position, ellipse.SweepAngle), out var part) &&
                part.Length < ellipse.Length * (0.5 - 1e-12);
        }
        var toStart = EntityInspection.Distance(point, source.Points[0]);
        var toEnd = EntityInspection.Distance(point, source.Points[^1]);
        if (Math.Min(toStart, toEnd) <= tolerance) return toStart < toEnd;
        if (EntitySplitter.Locate(source, point, tolerance) is not { } pick) return null;
        if (ObjectSnapper.TryGetCurve(source, out var arc))
            return pick.Position < Math.Abs(arc.SweepAngle) / 2 - 1e-14;

        var path = source.Points;
        var along = 0d;
        var total = 0d;
        for (var i = 1; i < path.Count; i++)
        {
            var length = EntityInspection.Distance(path[i - 1], path[i]);
            if (i <= pick.Position) along += length;
            else if (i - 1 < pick.Position) along += EntityInspection.Distance(path[i - 1], pick.Point);
            total += length;
        }
        return along < total / 2;
    }

    public static ExtendPreview? Plan(DrawingEntity source, bool atStart, IEnumerable<DrawingEntity> boundaries, double tolerance,
        out DrawingEntity? extended, out string error)
    {
        extended = null;
        error = "No boundary ahead of this endpoint.";
        if (CadEllipse.TryCreate(source, out var oval))
        {
            var full = source.Clone();
            full.Kind = EntityKind.Ellipse;
            var endpointAngle = oval.StartAngle + (atStart ? 0 : oval.SweepAngle);
            var sign = Math.Sign(oval.SweepAngle) * (atStart ? -1 : 1);
            var from = atStart ? oval.Start : oval.End;
            var distance = Math.Tau - Math.Abs(oval.SweepAngle);
            CadEllipse? portion = null;
            foreach (var cut in EntityTrimmer.Boundaries(full, boundaries, tolerance))
            {
                if (GeometryTolerance.Near(cut.Point, oval.Start, tolerance) || GeometryTolerance.Near(cut.Point, oval.End, tolerance)) continue;
                var gap = ArcGeometry.NormalizePositive(sign * (cut.Position - endpointAngle));
                if (gap >= distance || !oval.TryArc(endpointAngle, sign * gap, out var part)) continue;
                distance = gap;
                portion = part;
            }
            if (portion is not { } additional) return null;
            var longer = source.Clone();
            if (atStart) longer.EllipseStart = ArcGeometry.NormalizePositive(endpointAngle + additional.SweepAngle);
            longer.EllipseSweep += Math.CopySign(distance, oval.SweepAngle);
            if (EntityInspection.Problem(longer) is not null) return null;
            extended = longer;
            error = "";
            return new(atStart, from, additional.End, null) { AddedEllipse = additional };
        }
        var points = source.Points;
        var endpoint = atStart ? points[0] : points[^1];
        var inner = atStart ? points[1] : points[^2];
        var line = new ConstructionLine(inner, endpoint);
        var curved = ObjectSnapper.TryGetCurve(source, out var arc);
        var direction = line.Direction();
        var angle = atStart ? arc.StartAngle : arc.StartAngle + arc.SweepAngle;
        var sense = Math.Sign(arc.SweepAngle) * (atStart ? -1 : 1);
        // Only the missing part of the circle is eligible. A complete turn cannot be a three-point arc.
        var limit = curved ? Math.Tau - Math.Abs(arc.SweepAngle) : double.PositiveInfinity;
        var circle = arc with { SweepAngle = Math.Tau };
        CadPoint? nearest = null;

        foreach (var other in boundaries)
        {
            if (other.Id == source.Id || !EntityTrimmer.CanBound(other.Kind) || EntityInspection.Problem(other) is not null)
                continue;
            if (other.Kind is EntityKind.Spline or EntityKind.Bezier)
            {
                foreach (var span in CubicPath.Spans(other))
                {
                    var hits = curved ? span.Intersections(circle) : span.Intersections(inner, endpoint, bounded: false);
                    foreach (var hit in hits) Consider(hit);
                }
                continue;
            }
            if (CadEllipse.TryCreate(other, out var ellipse))
            {
                var hits = curved ? EllipseIntersections.Between(ellipse, circle)
                    : ellipse.Intersections(inner, endpoint, bounded: false);
                foreach (var hit in hits) Consider(hit);
                continue;
            }
            if (ObjectSnapper.TryGetCurve(other, out var boundary))
            {
                var hits = curved ? CircularIntersections.Between(circle, boundary)
                    : CircularIntersections.WithSegment(boundary, inner, endpoint, bounded: false);
                foreach (var hit in hits) Consider(hit);
                continue;
            }

            var path = EntityInspection.Path(other);
            for (var i = 1; i < path.Count; i++)
            {
                var edge = new ConstructionLine(path[i - 1], path[i], true);
                if (curved)
                {
                    foreach (var hit in CircularIntersections.WithSegment(circle, edge.Start, edge.End)) Consider(hit);
                }
                else if (line.TryIntersect(edge, out var hit)) Consider(hit);
            }
        }

        if (nearest is not { } target) return null;
        error = "The extension cannot be represented accurately.";
        var result = source.Clone();
        CadArc? added = null;
        if (curved)
        {
            var extra = sense * limit;
            var start = atStart ? angle + extra : arc.StartAngle;
            var sweep = arc.SweepAngle + Math.CopySign(limit, arc.SweepAngle);
            if (!EntitySplitter.SetArc(result, arc, atStart ? target : points[0], atStart ? points[^1] : target,
                start, sweep)) return null;
            added = arc with { StartAngle = angle, SweepAngle = extra };
        }
        else
        {
            result.Points[atStart ? 0 : points.Count - 1] = target;
            if (result.Kind == EntityKind.Line) result.Radius = EntityInspection.Distance(inner, target);
        }
        if (EntityInspection.Problem(result) is not null) return null;
        extended = result;
        error = "";
        return new(atStart, endpoint, target, added);

        void Consider(CadPoint hit)
        {
            if (GeometryTolerance.Near(hit, endpoint, tolerance)) return;
            double distance;
            if (curved)
            {
                if (GeometryTolerance.Near(hit, atStart ? points[^1] : points[0], tolerance)) return;
                var heading = Math.Atan2(hit.Y - arc.Center.Y, hit.X - arc.Center.X);
                distance = ArcGeometry.NormalizePositive(sense * (heading - angle));
            }
            else if (direction is { } unit)
                distance = (hit.X - endpoint.X) * unit.X + (hit.Y - endpoint.Y) * unit.Y;
            else return;
            if (!(distance > 0 && distance < limit)) return;
            limit = distance;
            nearest = hit;
        }
    }
}
